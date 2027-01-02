using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Auditing;
using PropSelect.Domain.Brokers;
using PropSelect.Domain.Identity;

namespace PropSelect.Application.Team;

public sealed record MemberItem(Guid Id, string FullName, string Email, MemberRole Role, ImportAccess ImportAccess, bool InquiryAlerts, DateTime JoinedAt, bool IsYou);
public sealed record InvitationItem(Guid Id, string Email, MemberRole Role, DateTime ExpiresAt);
public sealed record TeamView(IReadOnlyList<MemberItem> Members, IReadOnlyList<InvitationItem> Invitations, bool EmailEnabled);
public sealed record InvitationInput(string? Email, MemberRole? Role, string? Language = null);

public interface IInvitationMail
{
    bool Enabled { get; }
    void Invite(string email, string workspaceName, string token, string? language);
}

public sealed record ActivityItem(Guid Id, DateTime At, string? UserName, AuditAction Action, string EntityType, string Label, string? Changes);

public sealed record ActivityPage(IReadOnlyList<ActivityItem> Items, bool HasMore);

public sealed class TeamService(IAppDb db, ITenantContext context, IUserDirectory users, IInvitationMail mail, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<TeamView> GetAsync(CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        var now = Now;
        var members = await db.Memberships.AsNoTracking().Where(m => m.Role != MemberRole.Broker).OrderBy(m => m.JoinedAt).ToListAsync(ct);
        var names = await users.FindAsync([.. members.Select(m => m.UserId)], ct);
        var invitations = await db.Invitations.AsNoTracking().Where(i => i.ExpiresAt > now && i.Role != MemberRole.Broker).OrderBy(i => i.Email)
            .Select(i => new InvitationItem(i.Id, i.Email, i.Role, i.ExpiresAt)).ToListAsync(ct);
        return new([.. members.Select(m => new MemberItem(m.Id, names[m.UserId].FullName, names[m.UserId].Email, m.Role, m.EffectiveImportAccess, m.InquiryAlerts, m.JoinedAt, m.UserId == context.UserId))],
            invitations, mail.Enabled);
    }

    /// <summary>
    /// Emails the link and returns nothing: following it proves who owns the address, so the inviter must not have it.
    /// Without a mail server it returns the link's secret, to be passed on by hand. It cannot be read again later.
    /// </summary>
    public Task<string?> InviteAsync(InvitationInput input, CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        new Check().That("role", input.Role is not MemberRole.Broker).Throw(); // Brokers are invited to projects.
        return InviteAsync(input.Email, input.Role, input.Language, null, ct);
    }

    internal async Task<string?> InviteAsync(string? address, MemberRole? role, string? language, IReadOnlyList<BrokerGrant>? grants, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageTeam);
        var email = address?.Trim().ToLowerInvariant() ?? "";
        new Check()
            .Text("email", email, 256)
            .That("email", System.Net.Mail.MailAddress.TryCreate(email, out var parsed) && parsed.Address == email)
            .That("role", role is not null, "required")
            .Throw();
        DemandAuthorityOver(role!.Value);

        var memberIds = await db.Memberships.Select(m => m.UserId).ToListAsync(ct);
        if ((await users.FindAsync(memberIds, ct)).Values.Any(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidInputException("email", "alreadyMember");

        // A new link replaces any earlier one for the same person.
        db.Invitations.RemoveRange(await db.Invitations.Where(i => i.Email == email).ToListAsync(ct));
        var token = Invitation.NewToken();
        db.Invitations.Add(new Invitation(tenantId, email, role.Value, token, Now, grants));
        await db.SaveAsync(ct);
        if (!mail.Enabled) return token;
        mail.Invite(email, await users.WorkspaceNameAsync(tenantId, ct), token, language);
        return null;
    }

    public async Task RevokeInvitationAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        db.Invitations.Remove(await db.Invitations.SingleOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException());
        await db.SaveAsync(ct);
    }

    public async Task ChangeAccessAsync(Guid memberId, MemberRole role, ImportAccess? importAccess, bool? inquiryAlerts, CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        var member = await db.Memberships.SingleOrDefaultAsync(m => m.Id == memberId && m.Role != MemberRole.Broker, ct) ?? throw new NotFoundException();
        DemandAuthorityOver(member.Role);
        new Check().That("role", role != MemberRole.Broker).Throw();
        DemandAuthorityOver(role);
        if (role != MemberRole.Owner) await KeepAnOwnerAsync(member, ct);
        member.ChangeAccess(role, importAccess, inquiryAlerts ?? (member.Role == role ? member.InquiryAlerts : null));
        await db.SaveAsync(ct);
    }

    public async Task RemoveAsync(Guid memberId, CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        var member = await db.Memberships.SingleOrDefaultAsync(m => m.Id == memberId && m.Role != MemberRole.Broker, ct) ?? throw new NotFoundException();
        DemandAuthorityOver(member.Role);
        await KeepAnOwnerAsync(member, ct);
        db.Memberships.Remove(member);
        await db.SaveAsync(ct);
    }

    public async Task<ActivityPage> GetActivityAsync(int page, CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        const int size = 100;
        var entries = await db.AuditEntries.AsNoTracking().OrderByDescending(a => a.At).ThenBy(a => a.Id)
            .Skip((Math.Clamp(page, 1, 100_000) - 1) * size).Take(size + 1).ToListAsync(ct);
        var names = await users.FindAsync([.. entries.Select(e => e.UserId).OfType<Guid>().Distinct()], ct);
        return new([.. entries.Take(size).Select(e => new ActivityItem(e.Id, e.At, e.UserId is { } who ? names[who].FullName : null, e.Action, e.EntityType, e.Label, e.Changes))], entries.Count > size);
    }

    /// <summary>Administrators manage the team but cannot create, change or remove owners.</summary>
    private void DemandAuthorityOver(MemberRole role)
    {
        if (role == MemberRole.Owner && context.Role != MemberRole.Owner) throw new ForbiddenException();
    }

    private async Task KeepAnOwnerAsync(Membership member, CancellationToken ct)
    {
        if (member.Role == MemberRole.Owner && !await db.Memberships.AnyAsync(m => m.Role == MemberRole.Owner && m.Id != member.Id, ct))
            throw new ConflictException("lastOwner");
    }
}
