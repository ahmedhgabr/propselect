using System.Globalization;
using System.Text;
using PropSelect.Application.Common;
using PropSelect.Domain.Common;
using PropSelect.Domain.Inventory;

namespace PropSelect.Application.Imports;

public enum UnitField { Building, Number, Floor, Type, Area, Bedrooms, Bathrooms, Price, Status, Zone }

/// <summary>The words and number formats people use in unit lists, in English and Arabic.</summary>
internal static class UnitSheet
{
    /// <summary>The first name of each pair is written to exported files.</summary>
    private static readonly Dictionary<UnitField, (string[] En, string[] Ar)> Headers = new()
    {
        [UnitField.Building] = (["Building", "Building code", "Building no", "Building number", "Block"], ["المبنى", "مبنى", "كود المبنى", "رقم المبنى", "العمارة", "عمارة", "رقم العمارة"]),
        [UnitField.Number] = (["Unit", "Unit number", "Unit no", "Unit code", "Number"], ["الوحدة", "وحدة", "رقم الوحدة", "كود الوحدة", "الرقم"]),
        [UnitField.Floor] = (["Floor", "Floor no", "Floor number", "Level"], ["الدور", "دور", "رقم الدور", "الطابق"]),
        [UnitField.Type] = (["Type", "Unit type"], ["النوع", "نوع الوحدة"]),
        [UnitField.Area] = (["Area", "Unit area", "BUA", "Size", "Area m2", "Area sqm"], ["المساحة", "مساحة الوحدة", "المساحة م2"]),
        [UnitField.Bedrooms] = (["Bedrooms", "Beds", "No of bedrooms", "Number of bedrooms"], ["غرف النوم", "عدد غرف النوم"]),
        [UnitField.Bathrooms] = (["Bathrooms", "Baths", "No of bathrooms", "Number of bathrooms"], ["الحمامات", "عدد الحمامات"]),
        [UnitField.Price] = (["Price", "Unit price", "Total price"], ["السعر", "سعر الوحدة", "السعر الإجمالي", "إجمالي السعر"]),
        [UnitField.Zone] = (["Zone", "Zone no", "Zone number", "Group", "Phase", "Cluster"], ["المنطقة", "منطقة", "رقم المنطقة", "المجموعة", "مجموعة", "المرحلة", "مرحلة"]),
        [UnitField.Status] = (["Status", "Availability", "Unit status"], ["الحالة", "حالة الوحدة"]),
    };

    private static readonly Dictionary<UnitStatus, (string[] En, string[] Ar)> Statuses = new()
    {
        [UnitStatus.Available] = (["Available"], ["متاح", "متاحة"]),
        [UnitStatus.Reserved] = (["Reserved"], ["محجوز", "محجوزة"]),
        [UnitStatus.Sold] = (["Sold"], ["مباع", "مباعة", "تم البيع"]),
        [UnitStatus.NotForSale] = (["Not for sale"], ["غير معروض للبيع", "غير معروضة للبيع"]),
    };

    private static readonly Dictionary<string, UnitField> HeaderLookup = Lookup(Headers);
    private static readonly Dictionary<string, UnitStatus> StatusLookup = Lookup(Statuses);

    private static readonly Dictionary<string, int> FloorNames = new[]
    {
        ("Ground", 0), ("Ground floor", 0), ("G", 0), ("الأرضي", 0), ("أرضي", 0), ("الدور الأرضي", 0),
        ("Basement", -1), ("البدروم", -1), ("بدروم", -1),
    }.ToDictionary(x => Normalize(x.Item1), x => x.Item2);

    private static Dictionary<string, T> Lookup<T>(Dictionary<T, (string[] En, string[] Ar)> names) where T : notnull =>
        names.SelectMany(x => x.Value.En.Concat(x.Value.Ar).Select(n => (Name: Normalize(n), x.Key))).DistinctBy(x => x.Name).ToDictionary(x => x.Name, x => x.Key);

    public static string Header(UnitField field, bool arabic) => arabic ? Headers[field].Ar[0] : Headers[field].En[0];
    public static string Status(UnitStatus status, bool arabic) => arabic ? Statuses[status].Ar[0] : Statuses[status].En[0];

    /// <param name="zoneWords">What the project calls its zones. It counts even if it is another name for a building, such as Block.</param>
    public static UnitField? FindHeader(string text, IEnumerable<string> zoneWords)
    {
        var start = text.IndexOf('(');
        var name = Normalize(start > 0 ? text[..start] : text); // "Price (EGP)" is a price.
        UnitField? known = HeaderLookup.TryGetValue(name, out var field) ? field : null;
        return known is null or UnitField.Building && zoneWords.Any(w => Normalize(w) == name) ? UnitField.Zone : known;
    }

    /// <summary>Ignores case, spacing, punctuation and the Arabic spelling variants people mix freely.</summary>
    public static string Normalize(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormKC))
        {
            var letter = c switch { 'أ' or 'إ' or 'آ' => 'ا', 'ة' => 'ه', 'ى' => 'ي', _ => char.ToLowerInvariant(c) };
            if (char.IsDigit(letter)) result.Append((char)('0' + CharUnicodeInfo.GetDecimalDigitValue(letter)));
            else if (char.IsLetter(letter)) { if (letter != 'ـ') result.Append(letter); }
            else if (CharUnicodeInfo.GetUnicodeCategory(letter) is not UnicodeCategory.NonSpacingMark and not UnicodeCategory.Format && result.Length > 0 && result[^1] != ' ') result.Append(' ');
        }
        return result.ToString().TrimEnd();
    }

    public static string WesternDigits(string text) =>
        string.Concat(text.Select(c => char.IsDigit(c) ? (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)) : c));

    public static (UnitStatus? Value, string? Error) ParseStatus(SheetCell cell) =>
        cell.IsBlank ? (null, "required") : StatusLookup.TryGetValue(Normalize(cell.Text), out var status) ? (status, null) : (null, "status");

    public static (int? Value, string? Error) ParseFloor(SheetCell cell) =>
        cell.IsBlank ? (null, null) : FloorNames.TryGetValue(Normalize(cell.Text), out var named) ? (named, null) : ParseWhole(cell);

    public static (int? Value, string? Error) ParseWhole(SheetCell cell)
    {
        if (cell.IsBlank) return (null, "required");
        if (ParseNumber(cell) is not { } number) return (null, "number");
        return number == decimal.Truncate(number) && Math.Abs(number) <= 1000 ? ((int)number, null) : (null, "invalid");
    }

    /// <summary>Rounded to the two decimals the database keeps, so formula noise is not reported as a change.</summary>
    public static (decimal? Value, string? Error) ParseAmount(SheetCell cell) =>
        cell.IsBlank ? (null, "required") : ParseNumber(cell) is { } number ? (Math.Round(number, 2, MidpointRounding.AwayFromZero), null) : (null, "number");

    private static decimal? ParseNumber(SheetCell cell)
    {
        if (cell.IsBroken) return null;
        if (cell.Number is { } value) return value;
        var text = new StringBuilder();
        foreach (var c in cell.Text)
        {
            if (char.IsDigit(c)) text.Append((char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)));
            else if (c is '٬' or '،') text.Append(',');
            else if (c == '٫') text.Append('.');
            else if (c == '\u2212') text.Append('-');
            else if (!char.IsWhiteSpace(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format) text.Append(c);
        }
        var plain = text.ToString();
        // A comma is accepted only between groups of three. "120,5" could mean 120.5 or 1205, so it is refused.
        if (plain.Contains(','))
        {
            var groups = plain.TrimStart('-').Split('.')[0].Split(',');
            if (groups[0].Length is 0 or > 3 || groups.Skip(1).Any(g => g.Length != 3) || plain.LastIndexOf(',') > (plain.IndexOf('.') is >= 0 and var dot ? dot : int.MaxValue)) return null;
            plain = plain.Replace(",", "");
        }
        return decimal.TryParse(plain, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    /// <summary>Finds the header row near the top of the first sheet that has building and unit columns.</summary>
    public static (IReadOnlyDictionary<UnitField, int> Columns, IReadOnlyList<string> Ignored, IReadOnlyList<SheetRow> Rows) FindTable(IReadOnlyList<IReadOnlyList<SheetRow>> sheets, IReadOnlyList<string> zoneWords)
    {
        foreach (var sheet in sheets)
        {
            for (var i = 0; i < Math.Min(sheet.Count, 20); i++)
            {
                var found = sheet[i].Cells.Select((c, column) => (Field: FindHeader(c.Text, zoneWords), Column: column, c.Text)).Where(x => x.Text.Length > 0).ToList();
                if (found.All(x => x.Field != UnitField.Building) || found.All(x => x.Field != UnitField.Number)) continue;
                var known = found.Where(x => x.Field is not null).ToList();
                if (known.DistinctBy(x => x.Field).Count() != known.Count) throw new InvalidInputException("file", "duplicateColumn");
                var columns = known.ToDictionary(x => x.Field!.Value, x => x.Column);
                var rows = sheet.Skip(i + 1).Where(r => columns.Values.Any(c => c < r.Cells.Count && !r.Cells[c].IsBlank)).ToList();
                return (columns, [.. found.Where(x => x.Field is null).Select(x => Shorten(x.Text))], rows);
            }
        }
        throw new InvalidInputException("file", "noColumns");
    }

    public static string Shorten(string text) => text.Length <= 60 ? text : text[..59] + "…";

    public static ILookup<string, T> ByName<T>(IEnumerable<T> items, Func<T, LocalizedText> name, Func<T, string?> code) =>
        items.SelectMany(x => new[] { code(x), name(x).En, name(x).Ar }.OfType<string>().Select(Normalize).Distinct().Select(n => (Name: n, Item: x)))
            .ToLookup(x => x.Name, x => x.Item);
}
