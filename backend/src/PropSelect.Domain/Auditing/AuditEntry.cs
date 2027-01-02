using PropSelect.Domain.Common;

namespace PropSelect.Domain.Auditing;

public enum AuditAction { Created, Updated, Deleted }

/// <summary>One change, saved together with the change itself.</summary>
public sealed class AuditEntry : ITenantOwned
{
    private AuditEntry() { }

    public AuditEntry(Guid tenantId, Guid? userId, AuditAction action, string entityType, Guid entityId, string label, string? changes, DateTime atUtc)
    {
        TenantId = tenantId;
        UserId = userId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Label = label;
        Changes = changes;
        At = atUtc;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    /// <summary>Empty when prices or statuses came from the team's own Odoo by themselves.</summary>
    public Guid? UserId { get; private set; }
    public AuditAction Action { get; private set; }
    public string EntityType { get; private set; } = null!;
    public Guid EntityId { get; private set; }
    public string Label { get; private set; } = null!;
    /// <summary>JSON of the form {"Price": ["100", "120"]}, for updates only.</summary>
    public string? Changes { get; private set; }
    public DateTime At { get; private set; }
}
