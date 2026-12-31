using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Projects;
using PropSelect.Infrastructure.Identity;

namespace PropSelect.Infrastructure.Persistence.Seed;

/// <summary>Development only: lets one account open the sample workspace. The password comes from the environment.</summary>
public static class DemoOwner
{
    public static async Task EnsureAsync(PropSelectDbContext db, UserManager<AppUser> users, string email, string password, DateTime nowUtc)
    {
        if (await users.FindByEmailAsync(email) is not null) return;
        var user = new AppUser { FullName = "Demo Owner", Email = email, UserName = email, EmailConfirmed = true };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded) throw new InvalidOperationException("Demo account: " + string.Join(" ", result.Errors.Select(e => e.Description)));
        var tenantId = await db.AcrossTenants<Project>().Where(p => p.Slug == SampleProject.Slug).Select(p => p.TenantId).SingleAsync();
        db.Add(new Membership(tenantId, user.Id, MemberRole.Owner, nowUtc));
        await db.SaveChangesAsync();
    }
}
