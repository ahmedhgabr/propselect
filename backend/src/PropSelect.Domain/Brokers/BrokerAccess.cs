using System.Collections.Frozen;
using PropSelect.Domain.Common;

namespace PropSelect.Domain.Brokers;

/// <summary>What a broker may do in one project. Each switch stands alone, so any combination is possible.</summary>
/// <param name="SeePlan">The masterplan and which units are available.</param>
/// <param name="SeePrices">Prices and payment plans, also where buyers don't see them.</param>
/// <param name="ShareLink">Their own link to the project, where WhatsApp opens a chat with them.</param>
/// <param name="AskReservations">Asking the sales team to reserve a unit. The team decides.</param>
/// <param name="SeeBuyers">Names and numbers of buyers who sent a request through their own link. Buyers are told.</param>
public sealed record BrokerSwitches(bool SeePlan, bool SeePrices, bool ShareLink, bool AskReservations, bool SeeBuyers)
{
    public static readonly BrokerSwitches Usual = new(true, true, true, false, false);
}

/// <summary>Chosen with an invitation, and applied when it is accepted.</summary>
public sealed record BrokerGrant(Guid ProjectId, BrokerSwitches Switches);

/// <summary>Opens one project to one broker. Without it they don't know that the project is here.</summary>
public sealed class BrokerAccess : IAudited
{
    private static readonly FrozenSet<string> Hidden = new[] { nameof(AuditLabel) }.ToFrozenSet();

    private BrokerAccess() { }

    public BrokerAccess(Guid tenantId, Guid projectId, Guid brokerId, BrokerSwitches switches)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        BrokerId = brokerId;
        Change(switches);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    /// <summary>The broker's account.</summary>
    public Guid BrokerId { get; private set; }
    public bool SeePlan { get; private set; }
    public bool SeePrices { get; private set; }
    public bool ShareLink { get; private set; }
    public bool AskReservations { get; private set; }
    public bool SeeBuyers { get; private set; }

    public BrokerSwitches Switches => new(SeePlan, SeePrices, ShareLink, AskReservations, SeeBuyers);

    /// <summary>Not stored: the broker and the project, set by whoever changes the record.</summary>
    public string AuditLabel { get; set; } = "";
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    public void Change(BrokerSwitches s) => (SeePlan, SeePrices, ShareLink, AskReservations, SeeBuyers) = (s.SeePlan, s.SeePrices, s.ShareLink, s.AskReservations, s.SeeBuyers);
}
