using PropSelect.Domain.Inquiries;

namespace PropSelect.Application.Inquiries;

public sealed record SubmitInquiryRequest(
    Guid SubmissionId, InquiryType? Type, string? FullName, string? Phone, string? Message,
    string? Language, string? BuildingCode, string? UnitNumber,
    string? Website, // Hidden field: people leave it empty, simple bots fill it in.
    List<UnitRef>? Units = null, DateOnly? VisitDay = null, DayPart? VisitTime = null, // The buyer's own list. Units no longer offered are left out.
    string? Via = null, // The code of a named link. An unknown one is ignored.
    bool BrokerNamed = false); // The page said that the broker sees the details too. If it was opened before that was so, they don't.

public enum SubmitInquiryOutcome { Accepted, Invalid, NotFound }

/// <summary>Errors map a field name to a code that the page translates.</summary>
public sealed record SubmitInquiryResult(SubmitInquiryOutcome Outcome, IDictionary<string, string[]>? Errors = null);

public sealed class SubmitInquiry(IInquiryStore store, IInquiryAlerts alerts, TimeProvider clock)
{
    private const int MostDaysAhead = 90;

    public async Task<SubmitInquiryResult> ExecuteAsync(string slug, SubmitInquiryRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(request.Website)) return new(SubmitInquiryOutcome.Accepted);

        var errors = new Dictionary<string, string[]>();
        var name = request.FullName?.Trim() ?? "";
        if (request.SubmissionId == Guid.Empty) errors["submissionId"] = ["required"];
        if (request.Type is null) errors["type"] = ["required"];
        if (name.Length == 0) errors["fullName"] = ["required"];
        else if (name.Length > 150) errors["fullName"] = ["tooLong"];
        if (string.IsNullOrWhiteSpace(request.Phone)) errors["phone"] = ["required"];
        else if (!PhoneNumber.TryNormalize(request.Phone, out _)) errors["phone"] = ["invalid"];
        if (request.Message?.Trim().Length > 1000) errors["message"] = ["tooLong"];
        if (request.Language is not ("en" or "ar")) errors["language"] = ["invalid"];
        if (request.UnitNumber is not null && request.BuildingCode is null) errors["buildingCode"] = ["required"];
        if (request.Type == InquiryType.Availability && request.UnitNumber is null) errors["type"] = ["invalid"];
        // A day of leeway, because it may already be tomorrow where the buyer is.
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (request.VisitDay is { } day && (day < today.AddDays(-1) || day > today.AddDays(MostDaysAhead + 1))) errors["visitDay"] = ["invalid"];
        if (request.Units is { } list && (list.Count > InquiryUnit.Most || list.Any(u => u?.BuildingCode is null || u.Number is null))) errors["units"] = ["invalid"];
        if (errors.Count > 0) return new(SubmitInquiryOutcome.Invalid, errors);

        var target = await store.FindTargetAsync(slug, request.BuildingCode, request.UnitNumber, ct);
        if (target is null) return new(SubmitInquiryOutcome.NotFound);

        PhoneNumber.TryNormalize(request.Phone, out var phone);
        var inquiry = new Inquiry(
            target.TenantId, target.ProjectId, target.BuildingId, target.UnitId, request.SubmissionId,
            request.Type!.Value, name, phone, request.Message, request.Language!, clock.GetUtcNow().UtcDateTime);
        if (inquiry.Type == InquiryType.SiteVisit) inquiry.PreferVisit(request.VisitDay, request.VisitTime);
        if (request.Units is { Count: > 0 }) inquiry.AddUnits(await store.FindUnitsAsync(target.ProjectId, request.Units, ct));
        var link = await store.FindLinkAsync(target.ProjectId, request.Via, ct);
        inquiry.CameThrough(link?.Id, request.BrokerNamed && link?.BrokerSeesBuyers == true);
        if (await store.AddOnceAsync(inquiry, ct)) await alerts.SendAsync(inquiry, ct);
        return new(SubmitInquiryOutcome.Accepted);
    }
}
