namespace PropSelect.Domain.Common;

/// <summary>A record that belongs to exactly one workspace.</summary>
public interface ITenantOwned
{
    Guid Id { get; }
    Guid TenantId { get; }
}

/// <summary>A record whose changes by signed-in users are kept in the change history.</summary>
public interface IAudited : ITenantOwned
{
    /// <summary>A short name for the record. Must not contain buyers' personal details.</summary>
    string AuditLabel { get; }

    /// <summary>Properties that must stay out of the change history, such as secrets, or that would only add noise.</summary>
    IReadOnlySet<string> HiddenFromHistory => System.Collections.Frozen.FrozenSet<string>.Empty;
}
