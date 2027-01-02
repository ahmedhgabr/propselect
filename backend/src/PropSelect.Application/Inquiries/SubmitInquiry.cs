using PropSelect.Domain.Inquiries;

namespace PropSelect.Application.Inquiries;

public sealed record SubmitInquiryRequest(
    Guid SubmissionId, InquiryType? Type, string? FullName, string? Phone, string? Message,
    string? Language, string? BuildingCode, string? UnitNumber,
    string? Website, // Hidden field: people leave it empty, simple bots fill it in.
    List<UnitRef>? Units = null); // The buyer's own list. Units no longer offered are left out.

public enum SubmitInquiryOutcome { Accepted, Invalid, NotFound }

/// <summary>Errors map a field name to a code that the page translates.</summary>
public sealed record SubmitInquiryResult(SubmitInquiryOutcome Outcome, IDictionary<string, string[]>? Errors = null);

public sealed class SubmitInquiry(IInquiryStore store, IInquiryAlerts alerts, TimeProvider clock)
{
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
        if (request.Units is { } list && (list.Count > InquiryUnit.Most || list.Any(u => u?.BuildingCode is null || u.Number is null))) errors["units"] = ["invalid"];
        if (errors.Count > 0) return new(SubmitInquiryOutcome.Invalid, errors);

        var target = await store.FindTargetAsync(slug, request.BuildingCode, request.UnitNumber, ct);
        if (target is null) return new(SubmitInquiryOutcome.NotFound);

        PhoneNumber.TryNormalize(request.Phone, out var phone);
        var inquiry = new Inquiry(
            target.TenantId, target.ProjectId, target.BuildingId, target.UnitId, request.SubmissionId,
            request.Type!.Value, name, phone, request.Message, request.Language!, clock.GetUtcNow().UtcDateTime);
        if (request.Units is { Count: > 0 }) inquiry.AddUnits(await store.FindUnitsAsync(target.ProjectId, request.Units, ct));
        if (await store.AddOnceAsync(inquiry, ct)) await alerts.SendAsync(inquiry, ct);
        return new(SubmitInquiryOutcome.Accepted);
    }
}
