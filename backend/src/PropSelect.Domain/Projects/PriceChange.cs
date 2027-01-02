using PropSelect.Domain.Common;

namespace PropSelect.Domain.Projects;

/// <summary>Empty lists mean all of them.</summary>
public sealed record PriceScope(IReadOnlyList<Guid> Buildings, IReadOnlyList<Guid> Types, IReadOnlyList<int> Floors, bool MainPrice, IReadOnlyList<Guid> Plans);

/// <summary>Raises or lowers many prices on a chosen day. New prices are worked out then, from the prices of that day.</summary>
public sealed class PriceChange : IAudited
{
    private PriceChange() { }

    public PriceChange(Guid tenantId, Guid projectId, PriceScope scope, decimal? percent, decimal? amount, DateOnly startsOn, Guid createdBy, DateTime nowUtc)
    {
        if (percent is null == amount is null) throw new DomainException("Give a percentage or an amount.");
        (TenantId, ProjectId, Scope, Percent, Amount, StartsOn, CreatedBy, CreatedAt) = (tenantId, projectId, scope, percent, amount, startsOn, createdBy, nowUtc);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public PriceScope Scope { get; private set; } = null!;
    public decimal? Percent { get; private set; }
    public decimal? Amount { get; private set; }
    public DateOnly StartsOn { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? DoneAt { get; private set; }
    /// <summary>How many prices changed.</summary>
    public int? Changed { get; private set; }
    /// <summary>Why nothing changed, as a code the page translates.</summary>
    public string? Problem { get; private set; }

    public string AuditLabel { get; set; } = "";
    public IReadOnlySet<string> HiddenFromHistory => Hidden;
    private static readonly HashSet<string> Hidden = [nameof(Scope), nameof(DoneAt), nameof(Changed), nameof(Problem)];

    public void Finish(int changed, string? problem, DateTime nowUtc) => (DoneAt, Changed, Problem) = (nowUtc, changed, problem);
}
