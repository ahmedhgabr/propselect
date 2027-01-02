using PropSelect.Domain.Common;

namespace PropSelect.Domain.Inquiries;

/// <summary>Availability: tell me when this unit can be bought.</summary>
public enum InquiryType { Information, Callback, SiteVisit, Availability }
public enum DayPart { Morning, Afternoon, Evening }
public enum InquiryStatus { New, Contacted, Closed }

/// <summary>A buyer's request. Several inquiries may share a phone number.</summary>
public sealed class Inquiry : IAudited
{
    public const int MaxNote = 1000;
    private static readonly HashSet<string> Hidden = [nameof(Note)]; // May say things about the buyer.
    private readonly List<InquiryUnit> _units = [];

    private Inquiry() { }

    public Inquiry(Guid tenantId, Guid projectId, Guid? buildingId, Guid? unitId, Guid submissionId,
        InquiryType type, string fullName, string normalizedPhone, string? message, string language, DateTime createdAtUtc)
    {
        if (unitId is not null && buildingId is null) throw new DomainException("A unit inquiry needs its building.");
        if (type == InquiryType.Availability && unitId is null) throw new DomainException("Waiting for a unit needs the unit.");
        if (submissionId == Guid.Empty) throw new DomainException("Submission ID is required.");
        TenantId = tenantId;
        ProjectId = projectId;
        BuildingId = buildingId;
        UnitId = unitId;
        SubmissionId = submissionId;
        Type = type;
        FullName = Guard.Text(fullName, "Name", 150);
        Phone = Guard.Text(normalizedPhone, "Phone", 16);
        Message = string.IsNullOrWhiteSpace(message) ? null : Guard.Text(message, "Message", 1000);
        Language = Guard.Text(language, "Language", 2);
        CreatedAt = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? BuildingId { get; private set; }
    public Guid? UnitId { get; private set; }
    /// <summary>Created by the buyer's page, so a repeated submission is stored once.</summary>
    public Guid SubmissionId { get; private set; }
    public InquiryType Type { get; private set; }
    public InquiryStatus Status { get; private set; } = InquiryStatus.New;
    public string FullName { get; private set; } = null!;
    public string Phone { get; private set; } = null!;
    public string? Message { get; private set; }
    public string Language { get; private set; } = null!;
    /// <summary>When the buyer would like to visit. A wish, not a booking.</summary>
    public DateOnly? VisitDay { get; private set; }
    public DayPart? VisitTime { get; private set; }
    public DateTime CreatedAt { get; private set; }
    /// <summary>The named link the buyer came through, if any.</summary>
    public Guid? SourceLinkId { get; private set; }
    /// <summary>The buyer's own list, if they sent it.</summary>
    public IReadOnlyList<InquiryUnit> Units => _units;

    /// <summary>Left empty so buyers' details never enter the change history.</summary>
    public string AuditLabel => "";
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    /// <summary>The member of the team who answers this buyer.</summary>
    public Guid? OwnerId { get; private set; }
    /// <summary>The team's own words. Neither buyers nor brokers see them.</summary>
    public string? Note { get; private set; }
    public DateOnly? FollowUpOn { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void FollowUp(Guid? ownerId, string? note, DateOnly? on)
    {
        OwnerId = ownerId;
        Note = string.IsNullOrWhiteSpace(note) ? null : Guard.Text(note, "Note", MaxNote);
        FollowUpOn = on;
    }

    public void PreferVisit(DateOnly? day, DayPart? time)
    {
        if (Type != InquiryType.SiteVisit) throw new DomainException("Only a visit has a preferred day.");
        (VisitDay, VisitTime) = (day, time);
    }

    public void AddUnits(IEnumerable<Guid> unitIds)
    {
        _units.AddRange(unitIds.Distinct().Select(id => new InquiryUnit(this, id)));
        if (_units.Count > InquiryUnit.Most) throw new DomainException("Too many units.");
    }

    /// <summary>The page told the buyer that the broker whose link it is sees their details too. Without that the broker never does.</summary>
    public bool SharedWithBroker { get; private set; }

    public void CameThrough(Guid? sourceLinkId, bool sharedWithBroker) => (SourceLinkId, SharedWithBroker) = (sourceLinkId, sharedWithBroker && sourceLinkId is not null);

    public void ChangeStatus(InquiryStatus status) => Status = status;
}
