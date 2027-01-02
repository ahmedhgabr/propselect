using PropSelect.Domain.Common;

namespace PropSelect.Domain.Identity;

/// <summary>Gives a user a role in one workspace.</summary>
public sealed class Membership : IAudited
{
    private Membership() { }

    public Membership(Guid tenantId, Guid userId, MemberRole role, DateTime joinedAtUtc)
    {
        TenantId = tenantId;
        UserId = userId;
        ChangeAccess(role, null);
        JoinedAt = joinedAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public MemberRole Role { get; private set; }
    /// <summary>The level chosen for this person. Read <see cref="EffectiveImportAccess"/> to decide what they may do.</summary>
    public ImportAccess ImportAccess { get; private set; }
    /// <summary>Whether this person is emailed about new inquiries. Only ever set for roles that may read them.</summary>
    public bool InquiryAlerts { get; private set; }
    public DateTime JoinedAt { get; private set; }

    public ImportAccess EffectiveImportAccess => Role.AlwaysImports() ? ImportAccess.Everything : ImportAccess;

    public string AuditLabel => Role.ToString();

    /// <summary>Without a level, the role's starting level is used. Without a choice about alerts, only owners start with them.</summary>
    public void ChangeAccess(MemberRole role, ImportAccess? importAccess, bool? inquiryAlerts = null)
    {
        Role = role;
        InquiryAlerts = role.Allows(Permission.HandleInquiries) && (inquiryAlerts ?? role == MemberRole.Owner);
        // Nothing is stored for roles that always import, so a later demotion cannot leave access behind.
        ImportAccess = role.AlwaysImports() ? ImportAccess.None : importAccess ?? role.StartingImportAccess();
    }
}
