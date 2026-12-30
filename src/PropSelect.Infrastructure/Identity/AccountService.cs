using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Identity;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Identity;

public sealed record RegisterInput(string? FullName, string? Email, string? Password, string? WorkspaceName);
public sealed record LoginInput(string? Email, string? Password);
public sealed record AcceptInvitationInput(string? Token, string? FullName, string? Password);
public sealed record InvitationPreview(string WorkspaceName, string Email, MemberRole Role, bool HasAccount);
public sealed record WorkspaceItem(string Slug, string Name, MemberRole Role, IReadOnlyList<Permission> Permissions, ImportAccess ImportAccess);
public sealed record AccountView(string FullName, string Email, IReadOnlyList<WorkspaceItem> Workspaces);

/// <summary>Accounts, sign-in and joining workspaces. Runs before any workspace has been entered.</summary>
public sealed partial class AccountService(PropSelectDbContext db, UserManager<AppUser> users, SignInManager<AppUser> signIn, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task RegisterAsync(RegisterInput input, CancellationToken ct)
    {
        var errors = NameErrors(input.FullName);
        if (string.IsNullOrWhiteSpace(input.WorkspaceName)) errors["workspaceName"] = ["required"];
        else if (input.WorkspaceName.Trim().Length > 200) errors["workspaceName"] = ["tooLong"];

        var user = await InTransactionAsync(async () =>
        {
            var created = await CreateUserAsync(input.FullName, input.Email, input.Password, errors);
            var tenant = new Tenant(input.WorkspaceName!, await FreeSlugAsync(input.WorkspaceName!, ct));
            db.Add(tenant);
            db.Add(new Membership(tenant.Id, created.Id, MemberRole.Owner, Now));
            await db.SaveChangesAsync(ct);
            return created;
        }, ct);
        await signIn.SignInAsync(user, isPersistent: false);
    }

    public async Task LoginAsync(LoginInput input)
    {
        var user = await users.FindByEmailAsync(input.Email?.Trim() ?? "");
        var result = user is null ? SignInResult.Failed : await signIn.CheckPasswordSignInAsync(user, input.Password ?? "", lockoutOnFailure: true);
        if (!result.Succeeded) throw new InvalidInputException("password", result.IsLockedOut ? "locked" : "wrong");
        await signIn.SignInAsync(user!, isPersistent: false);
    }

    public Task LogoutAsync() => signIn.SignOutAsync();

    public async Task<AccountView?> GetAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return null;
        var workspaces = await (
            from m in db.AcrossTenants<Membership>()
            join t in db.Tenants on m.TenantId equals t.Id
            where m.UserId == userId && t.IsActive
            orderby t.Name
            select new { t.Slug, t.Name, Member = m }).AsNoTracking().ToListAsync(ct);
        return new(user.FullName, user.Email!,
            [.. workspaces.Select(w => new WorkspaceItem(w.Slug, w.Name, w.Member.Role, [.. Enum.GetValues<Permission>().Where(p => w.Member.Role.Allows(p))], w.Member.EffectiveImportAccess))]);
    }

    /// <summary>Fills in the request's workspace if the user belongs to it.</summary>
    public async Task<bool> EnterWorkspaceAsync(TenantContext context, string slug, Guid userId, CancellationToken ct)
    {
        var membership = await (
            from m in db.AcrossTenants<Membership>().AsNoTracking()
            join t in db.Tenants on m.TenantId equals t.Id
            where t.Slug == slug && t.IsActive && m.UserId == userId
            select m).SingleOrDefaultAsync(ct);
        if (membership is null) return false;
        context.Enter(membership);
        return true;
    }

    public async Task<InvitationPreview> PreviewInvitationAsync(string? token, CancellationToken ct)
    {
        var invitation = await FindInvitationAsync(token, ct);
        var tenant = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == invitation.TenantId, ct);
        return new(tenant.Name, invitation.Email, invitation.Role, await users.FindByEmailAsync(invitation.Email) is not null);
    }

    /// <summary>Joins with a new account, or with the existing account after checking its password.</summary>
    public async Task AcceptInvitationAsync(AcceptInvitationInput input, CancellationToken ct)
    {
        var email = (await FindInvitationAsync(input.Token, ct)).Email;
        var existing = await users.FindByEmailAsync(email);
        if (existing is not null)
        {
            var result = await signIn.CheckPasswordSignInAsync(existing, input.Password ?? "", lockoutOnFailure: true);
            if (!result.Succeeded) throw new InvalidInputException("password", result.IsLockedOut ? "locked" : "wrong");
        }

        var user = await InTransactionAsync(async () =>
        {
            var invitation = await FindInvitationAsync(input.Token, ct);
            var joining = existing ?? await CreateUserAsync(input.FullName, email, input.Password, NameErrors(input.FullName));
            if (!await db.AcrossTenants<Membership>().AnyAsync(m => m.TenantId == invitation.TenantId && m.UserId == joining.Id, ct))
                db.Add(new Membership(invitation.TenantId, joining.Id, invitation.Role, Now));
            db.Remove(invitation); // Two people using the link at once: the second delete finds no row and fails.
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new NotFoundException();
            }
            return joining;
        }, ct);
        await signIn.SignInAsync(user, isPersistent: false);
    }

    private async Task<Invitation> FindInvitationAsync(string? token, CancellationToken ct)
    {
        var (hash, now) = (Invitation.Hash(token ?? ""), Now);
        return await db.AcrossTenants<Invitation>().SingleOrDefaultAsync(i => i.TokenHash == hash && i.ExpiresAt > now
            && db.Tenants.Any(t => t.Id == i.TenantId && t.IsActive), ct) ?? throw new NotFoundException();
    }

    private async Task<AppUser> CreateUserAsync(string? fullName, string? email, string? password, Dictionary<string, string[]> errors)
    {
        email = email?.Trim().ToLowerInvariant() ?? "";
        if (!System.Net.Mail.MailAddress.TryCreate(email, out var parsed) || parsed.Address != email || email.Length > 256) errors["email"] = ["invalid"];
        else if (await users.FindByEmailAsync(email) is not null) errors["email"] = ["taken"];
        if ((password?.Length ?? 0) < MinimumPasswordLength) errors["password"] = ["short"];
        else if (password!.Length > 200) errors["password"] = ["tooLong"];
        if (errors.Count > 0) throw new InvalidInputException(errors);

        var user = new AppUser { FullName = fullName!.Trim(), Email = email, UserName = email };
        var result = await users.CreateAsync(user, password!);
        if (!result.Succeeded)
        {
            var taken = result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName");
            throw new InvalidInputException(taken ? "email" : "password", taken ? "taken" : "invalid");
        }
        return user;
    }

    public const int MinimumPasswordLength = 10;

    private static Dictionary<string, string[]> NameErrors(string? fullName) =>
        string.IsNullOrWhiteSpace(fullName) ? new() { ["fullName"] = ["required"] }
        : fullName.Trim().Length > 150 ? new() { ["fullName"] = ["tooLong"] } : [];

    private async Task<string> FreeSlugAsync(string name, CancellationToken ct)
    {
        var slug = NotSlugCharacters().Replace(name.ToLowerInvariant(), "-").Trim('-');
        slug = slug.Length > 30 ? slug[..30].Trim('-') : slug;
        // Arabic names leave nothing usable, so they get a neutral prefix.
        if (slug.Length >= 3 && !await db.Tenants.AnyAsync(t => t.Slug == slug, ct)) return slug;
        return $"{(slug.Length == 0 ? "workspace" : slug)}-{Invitation.NewToken()[..6]}";
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlugCharacters();

    private Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear(); // Start clean if the connection dropped and this is a retry.
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var result = await work();
            await transaction.CommitAsync(ct);
            return result;
        });
}

internal sealed class UserDirectory(PropSelectDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserInfo>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => new UserInfo(u.FullName, u.Email!), ct);
}
