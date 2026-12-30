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
        Role = role;
        JoinedAt = joinedAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public MemberRole Role { get; private set; }
    public DateTime JoinedAt { get; private set; }

    public string AuditLabel => Role.ToString();

    public void ChangeRole(MemberRole role) => Role = role;
}
