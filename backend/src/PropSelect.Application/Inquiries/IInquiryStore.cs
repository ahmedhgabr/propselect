using PropSelect.Domain.Inquiries;

namespace PropSelect.Application.Inquiries;

public sealed record InquiryTarget(Guid TenantId, Guid ProjectId, Guid? BuildingId, Guid? UnitId);

/// <param name="BrokerSeesBuyers">It belongs to a broker who may see the buyers it brings.</param>
public sealed record LinkTarget(Guid Id, bool BrokerSeesBuyers);

public sealed record UnitRef(string BuildingCode, string Number);

public interface IInquiryStore
{
    /// <summary>Finds what the buyer asked about, or null if any part of it is not public.</summary>
    Task<InquiryTarget?> FindTargetAsync(string slug, string? buildingCode, string? unitNumber, CancellationToken ct);

    /// <summary>The units that buyers can see, out of those asked for.</summary>
    Task<List<Guid>> FindUnitsAsync(Guid projectId, IReadOnlyCollection<UnitRef> units, CancellationToken ct);

    /// <summary>The named link with this code, or null if there is none or it is switched off.</summary>
    Task<LinkTarget?> FindLinkAsync(Guid projectId, string? code, CancellationToken ct);

    /// <summary>Saves the inquiry. Returns false and does nothing if its submission ID was already stored.</summary>
    Task<bool> AddOnceAsync(Inquiry inquiry, CancellationToken ct);
}

/// <summary>Tells the sales team about a new inquiry. Never fails the buyer's request.</summary>
public interface IInquiryAlerts
{
    Task SendAsync(Inquiry inquiry, CancellationToken ct);
}
