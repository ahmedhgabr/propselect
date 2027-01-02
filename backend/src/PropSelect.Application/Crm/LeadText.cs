using System.Globalization;
using System.Net;
using System.Text;
using PropSelect.Application.Common;
using PropSelect.Application.Inquiries;
using PropSelect.Domain.Common;
using PropSelect.Domain.Inquiries;

namespace PropSelect.Application.Crm;

public sealed record LeadSource(
    Guid InquiryId, InquiryType Type, string FullName, string Phone, string? Message, string BuyerLanguage, DateTime CreatedAt,
    LocalizedText ProjectName, string? BuildingCode, LocalizedText? BuildingName, LocalizedText? Zone,
    string? UnitNumber, LocalizedText? UnitType, decimal? Area, int? Bedrooms, decimal? Price, string Currency, IReadOnlyList<UnitRef> Units,
    DateOnly? VisitDay = null, DayPart? VisitTime = null, string? Source = null, bool ByBroker = false);

/// <summary>Writes an inquiry as a CRM lead, in the language the sales team chose.</summary>
public static class LeadText
{
    public static CrmLead Write(LeadSource s, string language, int? teamId)
    {
        var ar = language == "ar";
        string Say(string en, string arabic) => ar ? arabic : en;
        string Name(LocalizedText text) => ar ? text.Ar : text.En;
        string Number(decimal value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);

        var type = s.Type switch
        {
            InquiryType.Callback => Say("Call requested", "طلب مكالمة"),
            InquiryType.Availability => Say("Waiting for this unit", "ينتظر توفر الوحدة"),
            InquiryType.SiteVisit => Say("Site visit requested", "طلب زيارة الموقع"),
            _ => Say("Information requested", "طلب معلومات"),
        };
        var unit = s.UnitNumber is null ? null : $"{Say("Unit", "وحدة")} {s.UnitNumber}";
        var notes = new StringBuilder($"<p><b>{WebUtility.HtmlEncode(type)}</b></p><ul>");
        void Line(string label, string? value)
        {
            if (!string.IsNullOrEmpty(value)) notes.Append($"<li>{WebUtility.HtmlEncode(label)}: {WebUtility.HtmlEncode(value)}</li>");
        }
        Line(Say("Project", "المشروع"), Name(s.ProjectName));
        Line(Say("Building", "المبنى"), s.BuildingCode is null ? null : $"{s.BuildingCode} ({Name(s.BuildingName!)}){(s.Zone is null ? "" : $" · {Name(s.Zone)}")}");
        Line(Say("Unit", "الوحدة"), s.UnitNumber);
        Line(Say("Type", "النوع"), s.UnitType is null ? null : Name(s.UnitType));
        Line(Say("Area", "المساحة"), s.Area is { } area ? $"{Number(area)} {Say("m²", "م²")}" : null);
        Line(Say("Bedrooms", "غرف النوم"), s.Bedrooms?.ToString(CultureInfo.InvariantCulture));
        Line(Say("Price when sent", "السعر وقت الإرسال"), s.Price is { } price ? $"{Number(price)} {s.Currency}" : null);
        Line(Say("Units on the buyer's list", "وحدات في قائمة المشتري"), string.Join(Say(", ", "، "), s.Units.Select(u => $"{u.BuildingCode} · {u.Number}")));
        var part = s.VisitTime switch { DayPart.Morning => Say("morning", "صباحًا"), DayPart.Afternoon => Say("afternoon", "بعد الظهر"), DayPart.Evening => Say("evening", "مساءً"), _ => null };
        Line(Say("Would like to visit", "يفضّل الزيارة"), string.Join(Say(", ", "، "), new[] { s.VisitDay?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), part }.Where(x => x is not null)));
        Line(s.ByBroker ? Say("Broker", "الوسيط") : Say("Came through", "جاء عبر"), s.Source);
        Line(Say("Prefers", "يفضّل"), s.BuyerLanguage == "ar" ? Say("Arabic", "العربية") : Say("English", "الإنجليزية"));
        Line(Say("Requested", "وقت الطلب"), CairoTime.Of(s.CreatedAt).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            + (CairoTime.Zone == TimeZoneInfo.Utc ? " UTC" : Say(" (Cairo)", " (القاهرة)")));
        notes.Append("</ul>");
        if (s.Message is not null) notes.Append($"<p>{WebUtility.HtmlEncode(s.Message).ReplaceLineEndings("<br>")}</p>");

        var title = string.Join(" · ", new[] { Name(s.ProjectName), s.BuildingCode, unit, type }.Where(x => x is not null));
        return new($"propselect.inquiry_{s.InquiryId:N}", title, s.FullName, s.Phone, notes.ToString(), teamId);
    }
}
