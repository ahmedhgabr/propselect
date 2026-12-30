using PropSelect.Domain.Inquiries;

namespace PropSelect.Application.Inquiries;

public sealed record InquiryTarget(Guid TenantId, Guid ProjectId, Guid? BuildingId, Guid? UnitId);

public interface IInquiryStore
{
    /// <summary>Finds what the buyer asked about, or null if any part of it is not public.</summary>
    Task<InquiryTarget?> FindTargetAsync(string slug, string? buildingCode, string? unitNumber, CancellationToken ct);

    /// <summary>Saves the inquiry. Does nothing if its submission ID was already stored.</summary>
    Task AddOnceAsync(Inquiry inquiry, CancellationToken ct);
}
