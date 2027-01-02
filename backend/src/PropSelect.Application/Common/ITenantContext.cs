using PropSelect.Domain.Identity;

namespace PropSelect.Application.Common;

/// <summary>Who is acting, and in which workspace. Everything is empty for anonymous requests.</summary>
public interface ITenantContext
{
    Guid? TenantId { get; }
    Guid? UserId { get; }
    MemberRole? Role { get; }
    ImportAccess ImportAccess { get; }
}

public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }
    public Guid? UserId { get; private set; }
    public MemberRole? Role { get; private set; }
    public ImportAccess ImportAccess { get; private set; }

    /// <summary>Call only after the membership has been read from the database.</summary>
    public void Enter(Membership membership) =>
        (TenantId, UserId, Role, ImportAccess) = (membership.TenantId, membership.UserId, membership.Role, membership.EffectiveImportAccess);

    /// <summary>For background work on one workspace. It may change prices and statuses, like a sales manager, and nothing else.</summary>
    /// <param name="userId">Who set it up, if the change history should name them.</param>
    public void EnterInBackground(Guid tenantId, Guid? userId) =>
        (TenantId, UserId, Role, ImportAccess) = (tenantId, userId, MemberRole.SalesManager, ImportAccess.Offers);
}

public static class TenantContextExtensions
{
    /// <summary>Every signed-in use case starts here. Returns the workspace it may work in.</summary>
    public static Guid Demand(this ITenantContext context, Permission permission)
    {
        if (context.TenantId is not { } tenantId || context.Role is not { } role || !role.Allows(permission)) throw new ForbiddenException();
        return tenantId;
    }

    /// <summary>Starts every import, of any kind. The caller must keep to the returned level.</summary>
    public static (Guid TenantId, ImportAccess Access) DemandImport(this ITenantContext context)
    {
        var tenantId = context.Demand(Permission.View);
        return context.ImportAccess == ImportAccess.None ? throw new ForbiddenException() : (tenantId, context.ImportAccess);
    }
}
