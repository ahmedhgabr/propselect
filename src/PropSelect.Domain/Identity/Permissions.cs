namespace PropSelect.Domain.Identity;

public enum MemberRole { Owner, Administrator, ProjectManager, SalesManager, Viewer }

public enum Permission { View, ManageProjects, ChangeOffers, HandleInquiries, ManageTeam }

public static class Permissions
{
    public static bool Allows(this MemberRole role, Permission permission) => permission switch
    {
        Permission.View => true,
        Permission.ManageProjects => role is MemberRole.Owner or MemberRole.Administrator or MemberRole.ProjectManager,
        Permission.ChangeOffers => role is not MemberRole.Viewer,
        // Inquiries hold buyers' personal details, so only those who answer them see them.
        Permission.HandleInquiries => role is MemberRole.Owner or MemberRole.Administrator or MemberRole.SalesManager,
        Permission.ManageTeam => role is MemberRole.Owner or MemberRole.Administrator,
        _ => false,
    };
}
