using PropSelect.Domain.Common;
using PropSelect.Domain.Inventory;

namespace PropSelect.Domain.Crm;

public enum FeedKind { Odoo, Sheet, System }

/// <param name="Field">Name of the unit's field in UnitScene.</param>
/// <param name="Source">Technical name of the field in Odoo.</param>
/// <param name="PlanId">Whose price it is, for a payment plan's price.</param>
public sealed record FeedMatch(string Field, string Source, Guid? PlanId);

/// <param name="Value">As Odoo stores it, such as "sold" or the number of a linked record.</param>
public sealed record FeedStatus(string Value, UnitStatus Status);

/// <summary>What the last reading found. The units themselves are never deleted.</summary>
/// <param name="Missing">Up to <see cref="Shown"/> units that the source doesn't have.</param>
public sealed record FeedReport(int Changed, int Problems, int NewUnits, int MissingCount, IReadOnlyList<string> Missing)
{
    public const int Shown = 50;
}

/// <summary>The last list another system sent, as it was sent. Kept apart because it is large and seldom needed.</summary>
public sealed class UnitDelivery : ITenantOwned
{
    private UnitDelivery() { }

    public UnitDelivery(Guid tenantId, Guid feedId, string content, DateTime nowUtc) => (TenantId, Id, Content, ReceivedAt) = (tenantId, feedId, content, nowUtc);

    /// <summary>The same as its feed.</summary>
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Content { get; private set; } = null!;
    public DateTime ReceivedAt { get; private set; }

    public void Replace(string content, DateTime nowUtc) => (Content, ReceivedAt) = (content, nowUtc);
}

/// <summary>Where a project's units come from: the workspace's Odoo, an online sheet, or a system that sends them. Also whether that source is in charge of their prices and statuses.</summary>
public sealed class UnitFeed : IAudited
{
    public const int MaxName = 120, MaxUrl = 1000;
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
    public FeedKind Kind { get; private set; }
    /// <summary>The address of an online sheet.</summary>
    public string? Url { get; private set; }
    /// <summary>A fingerprint of the key that another system sends its units with. The key itself is shown once and not kept.</summary>
    public string? KeyHash { get; private set; }
    /// <summary>Technical name in Odoo, such as product.template. Otherwise what people call the source.</summary>
    public string Model { get; private set; } = null!;
    /// <summary>Which records belong to this project. Empty takes all of them.</summary>
    public string? FilterField { get; private set; }
    public string? FilterValue { get; private set; }
    public string? FilterLabel { get; private set; }
    /// <summary>For other sources than Odoo, only the prices and statuses that the source had when a person confirmed it.</summary>
    public IReadOnlyList<FeedMatch> Matches { get; private set; } = [];
    public IReadOnlyList<FeedStatus> Statuses { get; private set; } = [];
    /// <summary>When a person last checked what this matching brings and imported it. Nothing runs by itself before that.</summary>
    public DateTime? ConfirmedAt { get; private set; }
    /// <summary>Matched prices and statuses come only from the source. Nobody can edit them here, so the two can't disagree unnoticed.</summary>
    public bool InCharge { get; private set; }
    /// <summary>Empty reads only when someone asks. For a system that sends its units, the longest it may stay silent.</summary>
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
        [nameof(Kind), nameof(Url), nameof(KeyHash), nameof(FilterValue), nameof(Matches), nameof(Statuses), nameof(ConfirmedAt), nameof(NextReadAt), nameof(LastReadAt), nameof(Problem), nameof(Failures), nameof(Report)];

    /// <summary>Another matching can bring other values, so a person has to look at them again first.</summary>
    public void Match(string model, string? filterField, string? filterValue, string? filterLabel, IReadOnlyList<FeedMatch> matches, IReadOnlyList<FeedStatus> statuses)
    {
        Model = Guard.Text(model, "Model", MaxName);
        (FilterField, FilterValue, FilterLabel) = filterField is null ? (null, null, null) : (filterField, filterValue, filterLabel);
        Matches = [.. matches];
        Statuses = [.. statuses];
        StartOver();
    }

    public void ReadFrom(string url, string name)
    {
        (Kind, Url, Model) = (FeedKind.Sheet, url, Guard.Text(name, "Name", MaxName));
        StartOver();
    }

    public void ReceiveFrom(string name, string keyHash) => (Kind, Model, KeyHash) = (FeedKind.System, Guard.Text(name, "Name", MaxName), keyHash);

    private void StartOver()
    {
        (ConfirmedAt, Problem, Failures, Report) = (null, null, 0, null);
        Run(inCharge: false, null, default);
    }

    public void Run(bool inCharge, int? everyHours, DateTime nowUtc)
    {
        if (inCharge && ConfirmedAt is null) throw new DomainException("Units must be imported once before their source is put in charge.");
        InCharge = inCharge;
        EveryHours = inCharge ? everyHours : null;
        NextReadAt = EveryHours is { } hours ? nowUtc.AddHours(hours) : null;
    }

    /// <summary>A person has seen what the source brings. From now on it may change these fields by itself.</summary>
    public void Confirm(DateTime nowUtc, IReadOnlyList<FeedMatch>? offers = null)
    {
        ConfirmedAt = nowUtc;
        if (offers is not null) Matches = [.. offers];
    }

    public void Read(FeedReport report, DateTime nowUtc)
    {
        (LastReadAt, Problem, Failures, Report) = (nowUtc, null, 0, report);
        if (EveryHours is { } hours) NextReadAt = nowUtc.AddHours(hours);
    }

    /// <summary>A list arrived that a person still has to check.</summary>
    public void Received(DateTime nowUtc) => LastReadAt = nowUtc;

    /// <summary>The units stay as they are. Returns whether the team should hear about it: once, and not for a short break.</summary>
    public bool Fail(string problem, DateTime nowUtc)
    {
        Problem = problem;
        if (EveryHours is { } hours) NextReadAt = nowUtc + (Failures < 4 ? RetryAfter : TimeSpan.FromHours(hours));
        return ++Failures == 2;
    }
}
