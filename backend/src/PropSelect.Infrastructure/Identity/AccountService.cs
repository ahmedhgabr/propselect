using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PropSelect.Application.Common;
using PropSelect.Domain.Brokers;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Projects;
using PropSelect.Infrastructure.Mail;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Identity;

public sealed record RegisterInput(string? FullName, string? Email, string? Password, string? WorkspaceName, string? Code = null, string? Language = null);
public sealed record LoginInput(string? Email, string? Password, string? Language = null);
public sealed record ForgotInput(string? Email, string? Language = null);
public sealed record EmailLinkInput(string? Token, string? Password);
/// <param name="ConfirmEmail">The person has to open an emailed link before signing in.</param>
public sealed record RegisterResult(bool ConfirmEmail);
public sealed record AccountOptions(bool CodeNeeded);
public sealed record AcceptInvitationInput(string? Token, string? FullName, string? Password);
public sealed record InvitationPreview(string WorkspaceName, string Email, MemberRole Role, bool HasAccount);
public sealed record WorkspaceItem(string Slug, string Name, MemberRole Role, IReadOnlyList<Permission> Permissions, ImportAccess ImportAccess);
public sealed record AccountView(string FullName, string Email, IReadOnlyList<WorkspaceItem> Workspaces);

/// <summary>Accounts, sign-in and joining workspaces. Runs before any workspace has been entered.</summary>
public sealed partial class AccountService(PropSelectDbContext db, UserManager<AppUser> users, SignInManager<AppUser> signIn, AccountMail mail, IConfiguration configuration, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private string? Code => configuration["Accounts:RegistrationCode"] is { Length: > 0 } code ? code : null;

    public AccountOptions Options => new(Code is not null);

    public async Task<RegisterResult> RegisterAsync(RegisterInput input, CancellationToken ct)
    {
        // During the pilot only invited companies may create workspaces: each one can publish pages on our domain.
        if (Code is { } code && !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(code)), SHA256.HashData(Encoding.UTF8.GetBytes(input.Code ?? ""))))
            throw new InvalidInputException("code", "registrationClosed");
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
        if (!user.EmailConfirmed)
        {
            await SendConfirmationAsync(user, input.Language);
            return new(true);
        }
        await signIn.SignInAsync(user, isPersistent: false);
        return new(false);
    }

    public async Task LoginAsync(LoginInput input)
    {
        var user = await users.FindByEmailAsync(input.Email?.Trim() ?? "");
        var result = user is null ? SignInResult.Failed : await signIn.CheckPasswordSignInAsync(user, input.Password ?? "", lockoutOnFailure: true);
        if (!result.Succeeded) throw new InvalidInputException("password", result.IsLockedOut ? "locked" : "wrong");
        if (!user!.EmailConfirmed)
        {
            await SendConfirmationAsync(user, input.Language);
            throw new InvalidInputException("email", "unconfirmed");
        }
        await signIn.SignInAsync(user, isPersistent: false);
    }

    /// <summary>Answers the same whether or not the account exists.</summary>
    public async Task ForgotPasswordAsync(ForgotInput input)
    {
        if (await users.FindByEmailAsync(input.Email?.Trim() ?? "") is { } user)
            mail.Reset(user.Email!, Pack(user, await users.GeneratePasswordResetTokenAsync(user)), input.Language);
    }

    /// <summary>The link proves the address, so this also confirms it. Every other session ends, and a lock is lifted.</summary>
    public async Task ResetPasswordAsync(EmailLinkInput input)
    {
        var (user, token) = await UnpackAsync(input.Token);
        if (PasswordProblem(input.Password) is { } problem) throw new InvalidInputException("password", problem);
        if (!(await users.ResetPasswordAsync(user, token, input.Password!)).Succeeded) throw new NotFoundException();
        user.EmailConfirmed = true;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        await users.UpdateAsync(user);
        await signIn.SignInAsync(user, isPersistent: false);
    }

    /// <summary>
    /// Also asks for the password. Otherwise someone could register another person's address, wait for them
    /// to open the link, and share the account from then on.
    /// </summary>
    public async Task ConfirmEmailAsync(EmailLinkInput input)
    {
        var (user, token) = await UnpackAsync(input.Token);
        await CheckPasswordAsync(user, input.Password);
        if (!(await users.ConfirmEmailAsync(user, token)).Succeeded) throw new NotFoundException();
        await signIn.SignInAsync(user, isPersistent: false);
    }

    private async Task SendConfirmationAsync(AppUser user, string? language) =>
        mail.Confirm(user.Email!, Pack(user, await users.GenerateEmailConfirmationTokenAsync(user)), language);

    private static string Pack(AppUser user, string token) => $"{user.Id:N}.{WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))}";

    private async Task<(AppUser User, string Token)> UnpackAsync(string? packed)
    {
        try
        {
            if (packed?.Split('.') is [var id, var token] && Guid.TryParseExact(id, "N", out _) && await users.FindByIdAsync(id) is { } user)
                return (user, Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)));
        }
        catch (FormatException)
        {
            // Not one of our links.
        }
        throw new NotFoundException();
    }

    private async Task CheckPasswordAsync(AppUser user, string? password)
    {
        var result = await signIn.CheckPasswordSignInAsync(user, password ?? "", lockoutOnFailure: true);
        if (!result.Succeeded) throw new InvalidInputException("password", result.IsLockedOut ? "locked" : "wrong");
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
        if (existing is not null) await CheckPasswordAsync(existing, input.Password);

        var user = await InTransactionAsync(async () =>
        {
            var invitation = await FindInvitationAsync(input.Token, ct);
            var joining = await users.FindByEmailAsync(email) ?? await CreateUserAsync(input.FullName, email, input.Password, NameErrors(input.FullName));
            if (!await db.AcrossTenants<Membership>().AnyAsync(m => m.TenantId == invitation.TenantId && m.UserId == joining.Id, ct))
            {
                db.Add(new Membership(invitation.TenantId, joining.Id, invitation.Role, Now));
                // Their links wait until they enter a WhatsApp number.
                var projects = await db.AcrossTenants<Project>().Where(p => p.TenantId == invitation.TenantId).Select(p => p.Id).ToListAsync(ct);
                db.AddRange(invitation.Grants.Where(g => projects.Contains(g.ProjectId)).Select(g => new BrokerAccess(invitation.TenantId, g.ProjectId, joining.Id, g.Switches)));
            }
            joining.EmailConfirmed = true; // The link was emailed there, or there is no mail server to check with.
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
        if (PasswordProblem(password) is { } problem) errors["password"] = [problem];
        if (errors.Count > 0) throw new InvalidInputException(errors);

        var user = new AppUser { FullName = fullName!.Trim(), Email = email, UserName = email, EmailConfirmed = !mail.Enabled };
        var result = await users.CreateAsync(user, password!);
        if (!result.Succeeded)
        {
            var taken = result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName");
            throw new InvalidInputException(taken ? "email" : "password", taken ? "taken" : "invalid");
        }
        return user;
    }

    public const int MinimumPasswordLength = 10;

    private static string? PasswordProblem(string? password) =>
        (password?.Length ?? 0) < MinimumPasswordLength ? "short" : password!.Length > 200 ? "tooLong" : null;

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
            for (var attempt = 1; ; attempt++)
            {
                db.ChangeTracker.Clear(); // Start clean if this is a retry.
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                try
                {
                    var result = await work();
                    await transaction.CommitAsync(ct);
                    return result;
                }
                catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 } && attempt < 4)
                {
                    // Someone else took the same address or email in the same instant. Now it is visible, so look again.
                }
            }
        });
}

internal sealed class UserDirectory(PropSelectDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserInfo>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => new UserInfo(u.FullName, u.Email!), ct);

    public Task<string> WorkspaceNameAsync(Guid tenantId, CancellationToken ct) => db.Tenants.Where(t => t.Id == tenantId).Select(t => t.Name).SingleAsync(ct);
}
