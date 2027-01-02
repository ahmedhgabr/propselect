using System.Collections.Frozen;
using PropSelect.Domain.Common;

namespace PropSelect.Domain.Inventory;

/// <summary>Who holds a reserved unit, and until when. It ends only when a person releases, sells or hides the unit.</summary>
public sealed class Reservation : IAudited
{
    public const int MaxNote = 300;

    // A note may name the buyer.
    private static readonly FrozenSet<string> Hidden = new[] { nameof(AuditLabel), nameof(Note), nameof(RemindedFor) }.ToFrozenSet();

    private Reservation() { }

    public Reservation(Unit unit, Guid holderId, DateOnly endsOn, string? note, DateTime createdAtUtc)
    {
        if (unit.Status != UnitStatus.Reserved) throw new DomainException("Only a reserved unit has someone who holds it.");
        TenantId = unit.TenantId;
        ProjectId = unit.ProjectId;
        UnitId = unit.Id;
        AuditLabel = unit.Number;
        CreatedAt = createdAtUtc;
        Change(holderId, endsOn, note);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid UnitId { get; private set; }
    /// <summary>The account of the salesperson. Kept when they leave the team, until someone else takes over.</summary>
    public Guid HolderId { get; private set; }
    /// <summary>The broker who asked for it, if any.</summary>
    public Guid? BrokerId { get; private set; }
    public DateOnly EndsOn { get; private set; }
    public string? Note { get; private set; }
    public DateTime CreatedAt { get; private set; }
    /// <summary>The end date that the salesperson was reminded of, so a later date brings a new reminder.</summary>
    public DateOnly? RemindedFor { get; private set; }

    /// <summary>Not stored: the unit's number, set by whoever changes the record.</summary>
    public string AuditLabel { get; set; } = "";
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    public void HoldFor(Guid? brokerId) => BrokerId = brokerId;

    public void Change(Guid holderId, DateOnly endsOn, string? note)
    {
        HolderId = holderId;
        EndsOn = endsOn;
        Note = string.IsNullOrWhiteSpace(note) ? null : Guard.Text(note, "Note", MaxNote);
    }
}
