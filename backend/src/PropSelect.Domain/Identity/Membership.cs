using PropSelect.Domain.Common;
using PropSelect.Domain.Inquiries;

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
    /// <summary>A broker's number. Buyers who come through the broker's links chat with it, so the links wait for it.</summary>
    public string? WhatsApp { get; private set; }

    public ImportAccess EffectiveImportAccess => Role.AlwaysImports() ? ImportAccess.Everything : ImportAccess;

    public string AuditLabel => Role.ToString();

    public void SetWhatsApp(string? number) =>
        WhatsApp = string.IsNullOrWhiteSpace(number) ? null : PhoneNumber.TryNormalize(number, out var normalized) ? normalized : throw new DomainException("Invalid WhatsApp number.");

    /// <summary>Without a level, the role's starting level is used. Without a choice about alerts, only owners start with them.</summary>
    public void ChangeAccess(MemberRole role, ImportAccess? importAccess, bool? inquiryAlerts = null)
    {
        Role = role;
        InquiryAlerts = role.Allows(Permission.HandleInquiries) && (inquiryAlerts ?? role == MemberRole.Owner);
        // Nothing is stored for roles that always import, so a later demotion cannot leave access behind.
        ImportAccess = role.AlwaysImports() ? ImportAccess.None : importAccess ?? role.StartingImportAccess();
    }
}
