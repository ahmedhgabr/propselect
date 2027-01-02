using System.Globalization;
using System.IO.Compression;
using ClosedXML.Excel;
using PropSelect.Application.Common;
using PropSelect.Application.Imports;

namespace PropSelect.Infrastructure.Spreadsheets;

internal sealed class ExcelSpreadsheets : ISpreadsheets
{
    private const long MaxUnpackedBytes = 40_000_000;
    private const int MaxParts = 500, MaxColumns = 100;

    public IReadOnlyList<IReadOnlyList<SheetRow>> Read(Stream file, int maxRows)
    {
        using var copy = new MemoryStream();
        file.CopyTo(copy);
        RefuseUnsafeArchive(copy);
        try
        {
            copy.Position = 0;
            using var book = new XLWorkbook(copy);
            return [.. book.Worksheets.Where(s => s.Visibility == XLWorksheetVisibility.Visible).Select(s => ReadSheet(s, maxRows))];
        }
        catch (Exception e) when (e is not (InvalidInputException or OutOfMemoryException))
        {
            // The library reports damaged files with many exception types.
            throw new InvalidInputException("file", "notExcel");
        }
    }

    /// <summary>An .xlsx is a zip. A tiny one can unpack to gigabytes, so the real size is measured before parsing.</summary>
    private static void RefuseUnsafeArchive(MemoryStream file)
    {
        try
        {
            file.Position = 0;
            using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > MaxParts) throw new InvalidInputException("file", "tooLarge");
            if (zip.GetEntry("xl/workbook.xml") is null) throw new InvalidInputException("file", "notExcel");
            var buffer = new byte[81920];
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                using var part = entry.Open();
                int read;
                while ((read = part.Read(buffer)) > 0)
                    if ((total += read) > MaxUnpackedBytes) throw new InvalidInputException("file", "tooLarge");
            }
        }
        catch (InvalidDataException)
        {
            throw new InvalidInputException("file", "notExcel");
        }
    }

    private static List<SheetRow> ReadSheet(IXLWorksheet sheet, int maxRows)
    {
        var rows = new List<SheetRow>();
        foreach (var row in sheet.RowsUsed(XLCellsUsedOptions.Contents))
        {
            if (rows.Count > maxRows) throw new InvalidInputException("file", "tooManyRows");
            var last = Math.Min(row.LastCellUsed(XLCellsUsedOptions.Contents)?.Address.ColumnNumber ?? 0, MaxColumns);
            // Merged cells keep their value in the first cell only, such as one building name beside many units.
            var lastMerged = sheet.MergedRanges.Count == 0 ? 0 : MaxColumns;
            var cells = new List<SheetCell>();
            for (var c = 1; c <= Math.Max(last, lastMerged); c++)
            {
                var cell = row.Cell(c);
                if (lastMerged > 0 && cell.IsMerged()) cell = cell.MergedRange().FirstCell();
                cells.Add(Read(cell));
            }
            rows.Add(new(row.RowNumber(), cells));
        }
        return rows;
    }

    private static SheetCell Read(IXLCell cell)
    {
        // The saved result, never recalculated here: that is what the person saw in Excel.
        var value = cell.CachedValue;
        if (value.IsError || (cell.HasFormula && value.IsBlank)) return new(cell.HasFormula ? "=" + cell.FormulaA1 : value.ToString(CultureInfo.InvariantCulture), null, true);
        if (value.IsBlank) return new("", null, false);
        if (!value.IsNumber) return new(value.ToString(CultureInfo.InvariantCulture).Trim(), null, false);
        var number = value.GetNumber();
        if (Math.Abs(number) > 1e15) return new(number.ToString(CultureInfo.InvariantCulture), null, true);
        // The displayed text matters for unit numbers: 1 formatted as 000 is unit 001.
        var text = cell.HasFormula ? ((decimal)number).ToString("0.##########", CultureInfo.InvariantCulture) : cell.GetFormattedString(CultureInfo.InvariantCulture).Trim();
        return new(text, (decimal)number, false);
    }

    public byte[] Write(IReadOnlyList<SheetContent> sheets, bool rightToLeft)
    {
        using var book = new XLWorkbook();
        foreach (var content in sheets)
        {
            var sheet = book.AddWorksheet(content.Name);
            sheet.RightToLeft = rightToLeft;
            for (var r = 0; r < content.Rows.Count; r++)
                for (var c = 0; c < content.Rows[r].Count; c++)
                    // Text is always stored as text, so a name starting with "=" cannot become a formula.
                    sheet.Cell(r + 1, c + 1).Value = content.Rows[r][c] switch
                    {
                        null => Blank.Value,
                        int i => i,
                        decimal d => d,
                        var other => other.ToString(),
                    };
            sheet.Row(1).Style.Font.Bold = true;
            sheet.SheetView.FreezeRows(1);
            sheet.Columns(1, content.Rows[0].Count).Width = 18;
            for (var c = 0; c < (content.Widths?.Count ?? 0); c++)
            {
                sheet.Column(c + 1).Width = content.Widths![c];
                sheet.Column(c + 1).Style.Alignment.WrapText = true;
                sheet.Column(c + 1).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            }
        }
        using var file = new MemoryStream();
        book.SaveAs(file);
        return file.ToArray();
    }
}
