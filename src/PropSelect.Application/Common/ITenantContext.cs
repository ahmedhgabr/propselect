using PropSelect.Domain.Identity;

namespace PropSelect.Application.Common;

/// <summary>Who is acting, and in which workspace. Everything is empty for anonymous requests.</summary>
public interface ITenantContext
{
    Guid? TenantId { get; }
    Guid? UserId { get; }
    MemberRole? Role { get; }
}

public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }
    public Guid? UserId { get; private set; }
    public MemberRole? Role { get; private set; }

    /// <summary>Call only after the membership has been read from the database.</summary>
    public void Enter(Guid tenantId, Guid userId, MemberRole role) => (TenantId, UserId, Role) = (tenantId, userId, role);
}

public static class TenantContextExtensions
{
    /// <summary>Every signed-in use case starts here. Returns the workspace it may work in.</summary>
    public static Guid Demand(this ITenantContext context, Permission permission)
    {
        if (context.TenantId is not { } tenantId || context.Role is not { } role || !role.Allows(permission)) throw new ForbiddenException();
        return tenantId;
    }
}
