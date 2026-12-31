namespace PropSelect.Domain.Identity;

public enum MemberRole { Owner, Administrator, ProjectManager, SalesManager, Viewer }

public enum Permission { View, ManageProjects, ChangeOffers, HandleInquiries, ManageTeam, ManageIntegrations, ManagePrivacy, ManageBrand }

/// <summary>What a member may change by importing a file. Set per person, apart from the role.</summary>
public enum ImportAccess
{
    None,
    /// <summary>Prices and statuses of units that already exist.</summary>
    Offers,
    Everything,
}

public static class Permissions
{
    /// <summary>Owners and administrators manage import access themselves, so they always have all of it.</summary>
    public static bool AlwaysImports(this MemberRole role) => role is MemberRole.Owner or MemberRole.Administrator;

    public static ImportAccess StartingImportAccess(this MemberRole role) =>
        role is MemberRole.ProjectManager ? ImportAccess.Everything : ImportAccess.None;

    public static bool Allows(this MemberRole role, Permission permission) => permission switch
    {
        Permission.View => true,
        Permission.ManageProjects => role is MemberRole.Owner or MemberRole.Administrator or MemberRole.ProjectManager,
        Permission.ChangeOffers => role is not MemberRole.Viewer,
        // Inquiries hold buyers' personal details, so only those who answer them see them.
        Permission.HandleInquiries => role is MemberRole.Owner or MemberRole.Administrator or MemberRole.SalesManager,
        Permission.ManageTeam or Permission.ManageIntegrations or Permission.ManagePrivacy or Permission.ManageBrand => role is MemberRole.Owner or MemberRole.Administrator,
        _ => false,
    };
}
