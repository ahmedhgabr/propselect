using PropSelect.Domain.Common;

namespace PropSelect.Domain.Brokers;

public enum AskAnswer { Waiting, Approved, Declined }

/// <summary>A broker asking the sales team to reserve a unit. Nothing is held until someone in the team approves.</summary>
public sealed class ReservationAsk : ITenantOwned
{
    public const int MaxNote = 300;

    private ReservationAsk() { }

    public ReservationAsk(Guid tenantId, Guid projectId, Guid unitId, Guid brokerId, string? note, DateTime createdAtUtc)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        UnitId = unitId;
        BrokerId = brokerId;
        Note = string.IsNullOrWhiteSpace(note) ? null : Guard.Text(note, "Note", MaxNote);
        CreatedAt = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid UnitId { get; private set; }
    public Guid BrokerId { get; private set; }
    public string? Note { get; private set; }
    public AskAnswer Answer { get; private set; }
    public DateTime CreatedAt { get; private set; }

    /// <summary>The note may name a buyer, so it goes as soon as it has served.</summary>
    public void Decide(bool approved)
    {
        if (Answer != AskAnswer.Waiting) throw new DomainException("This was answered already.");
        Answer = approved ? AskAnswer.Approved : AskAnswer.Declined;
        Note = null;
    }
}
