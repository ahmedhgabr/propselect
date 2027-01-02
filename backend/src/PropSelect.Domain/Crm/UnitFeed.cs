using PropSelect.Domain.Common;
using PropSelect.Domain.Inventory;

namespace PropSelect.Domain.Crm;

/// <param name="Field">Name of the unit's field in UnitScene.</param>
/// <param name="Source">Technical name of the field in Odoo.</param>
/// <param name="PlanId">Whose price it is, for a payment plan's price.</param>
public sealed record FeedMatch(string Field, string Source, Guid? PlanId);

/// <param name="Value">As Odoo stores it, such as "sold" or the number of a linked record.</param>
public sealed record FeedStatus(string Value, UnitStatus Status);

/// <summary>What the last reading found. The units themselves are never deleted.</summary>
/// <param name="Missing">Up to <see cref="Shown"/> units that Odoo doesn't have.</param>
public sealed record FeedReport(int Changed, int Problems, int NewUnits, int MissingCount, IReadOnlyList<string> Missing)
{
    public const int Shown = 50;
}

/// <summary>Where a project's units are in the workspace's Odoo, and whether Odoo is in charge of their prices and statuses.</summary>
public sealed class UnitFeed : IAudited
{
    public const int MaxName = 120;
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);

    private UnitFeed() { }

    public UnitFeed(Guid tenantId, Guid projectId)
    {
        TenantId = tenantId;
        ProjectId = projectId;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    /// <summary>Technical name, such as product.template.</summary>
    public string Model { get; private set; } = null!;
    /// <summary>Which records belong to this project. Empty takes all of them.</summary>
    public string? FilterField { get; private set; }
    public string? FilterValue { get; private set; }
    public string? FilterLabel { get; private set; }
    public IReadOnlyList<FeedMatch> Matches { get; private set; } = [];
    public IReadOnlyList<FeedStatus> Statuses { get; private set; } = [];
    /// <summary>When a person last checked what this matching brings and imported it. Nothing runs by itself before that.</summary>
    public DateTime? ConfirmedAt { get; private set; }
    /// <summary>Matched prices and statuses come only from Odoo. Nobody can edit them here, so the two can't disagree unnoticed.</summary>
    public bool InCharge { get; private set; }
    /// <summary>Empty reads only when someone asks.</summary>
    public int? EveryHours { get; private set; }
    public DateTime? NextReadAt { get; private set; }
    public DateTime? LastReadAt { get; private set; }
    public string? Problem { get; private set; }
    public int Failures { get; private set; }
    public FeedReport? Report { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public string AuditLabel => Model;
    public IReadOnlySet<string> HiddenFromHistory => Hidden;
    private static readonly HashSet<string> Hidden =
        [nameof(FilterValue), nameof(Matches), nameof(Statuses), nameof(ConfirmedAt), nameof(NextReadAt), nameof(LastReadAt), nameof(Problem), nameof(Failures), nameof(Report)];

    /// <summary>Another matching can bring other values, so a person has to look at them again first.</summary>
    public void Match(string model, string? filterField, string? filterValue, string? filterLabel, IReadOnlyList<FeedMatch> matches, IReadOnlyList<FeedStatus> statuses)
    {
        Model = Guard.Text(model, "Model", MaxName);
        (FilterField, FilterValue, FilterLabel) = filterField is null ? (null, null, null) : (filterField, filterValue, filterLabel);
        Matches = [.. matches];
        Statuses = [.. statuses];
        (ConfirmedAt, Problem, Failures, Report) = (null, null, 0, null);
        Run(inCharge: false, null, default);
    }

    public void Run(bool inCharge, int? everyHours, DateTime nowUtc)
    {
        if (inCharge && ConfirmedAt is null) throw new DomainException("Units must be imported once before Odoo is put in charge.");
        InCharge = inCharge;
        EveryHours = inCharge ? everyHours : null;
        NextReadAt = EveryHours is { } hours ? nowUtc.AddHours(hours) : null;
    }

    public void Read(FeedReport report, bool confirmed, DateTime nowUtc)
    {
        if (confirmed) ConfirmedAt = nowUtc;
        (LastReadAt, Problem, Failures, Report) = (nowUtc, null, 0, report);
        if (EveryHours is { } hours) NextReadAt = nowUtc.AddHours(hours);
    }

    /// <summary>The units stay as they are. Returns whether the team should hear about it: once, and not for a short break.</summary>
    public bool Fail(string problem, DateTime nowUtc)
    {
        Problem = problem;
        if (EveryHours is { } hours) NextReadAt = nowUtc + (Failures < 4 ? RetryAfter : TimeSpan.FromHours(hours));
        return ++Failures == 2;
    }
}
