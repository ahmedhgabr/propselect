using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Common;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Identity;

namespace PropSelect.Application.Crm;

public sealed record CrmConnectInput(string? Url, string? Database, string? Login, string? ApiKey, string? Language)
{
    public override string ToString() => nameof(CrmConnectInput); // A record would print its key.
}

public sealed record CrmSettingsInput(int? TeamId, string? Language);

/// <summary>The key itself is never returned.</summary>
public sealed record CrmConnectionView(
    string Url, string? Database, string? Login, string ServerVersion, bool OldProtocol, int? TeamId, string? TeamName, string Language,
    CrmConnectionState State, string? Problem, DateTime? NextAttemptAt, DateTime? LastSentAt, DateTime KeySavedAt);

public sealed record CrmOverview(CrmConnectionView? Connection, int Waiting, int Failed, int Sent);

public sealed record CrmDeliveryItem(
    Guid Id, CrmDeliveryStatus Status, string BuyerName, LocalizedText ProjectName, string? BuildingCode, string? UnitNumber,
    DateTime CreatedAt, DateTime? LastAttemptAt, DateTime? NextAttemptAt, int Attempts, string? Problem, string? ProblemDetail, DateTime? SentAt, string? LeadUrl);

public sealed record CrmDeliveryPage(IReadOnlyList<CrmDeliveryItem> Items, int Total, int Page, int PageSize);

public sealed class CrmService(IAppDb db, ITenantContext context, ICrm crm, ISecretStore secrets, TimeProvider clock)
{
    private const int PageSize = 25;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<CrmOverview> GetAsync(CancellationToken ct)
    {
        context.Demand(Permission.ManageIntegrations);
        var c = await db.CrmConnections.AsNoTracking().SingleOrDefaultAsync(ct);
        var counts = await db.CrmDeliveries.GroupBy(d => d.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return new(
            c is null ? null : new(c.Url, c.Database, c.Login, c.ServerVersion, c.Protocol == OdooProtocol.Rpc, c.TeamId, c.TeamName, c.Language, c.State, c.Problem, c.NextAttemptAt, c.LastSentAt, c.KeySavedAt),
            counts.GetValueOrDefault(CrmDeliveryStatus.Waiting), counts.GetValueOrDefault(CrmDeliveryStatus.Failed), counts.GetValueOrDefault(CrmDeliveryStatus.Sent));
    }

    /// <summary>Connects, or changes the connection. Nothing is saved unless the server accepts the details.</summary>
    public async Task ConnectAsync(CrmConnectInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        var url = crm.ReadAddress(input.Url);
        var (database, login, newKey) = (Clean(input.Database), Clean(input.Login), Clean(input.ApiKey));
        var saved = await db.CrmConnections.AsNoTracking().SingleOrDefaultAsync(ct);
        // The saved key goes only to the server and person it was entered for. Otherwise an administrator
        // could have it sent to a server of their own.
        var key = newKey ?? (saved is not null && (saved.Url, saved.Database, saved.Login) == (url, database, login) ? secrets.Unprotect(tenantId, saved.ProtectedKey) : null);
        new Check()
            .That("url", !string.IsNullOrWhiteSpace(input.Url), "required").That("url", url is { Length: <= 300 })
            .That("database", database is not { Length: > 100 }, "tooLong").That("login", login is not { Length: > 256 }, "tooLong")
            .That("apiKey", key is not null, "required").That("apiKey", key is not { Length: > 300 }, "tooLong")
            .That("language", input.Language is "en" or "ar").Throw();

        CrmServer server;
        try
        {
            server = await crm.FindServerAsync(url!, ct);
            if (server.Protocol == OdooProtocol.Rpc)
                new Check().That("database", database is not null, "required").That("login", login is not null, "required").Throw();
            await crm.CheckAsync(new(url!, database, login, key!, server.Protocol), ct);
        }
        catch (CrmException e)
        {
            throw new InvalidInputException(e.Code switch { "database" => "database", "keyRefused" or "noAccess" => "apiKey", _ => "url" }, e.Code);
        }

        // Read again: checking takes a while, and the background sender may have updated the record meanwhile.
        var connection = await db.CrmConnections.SingleOrDefaultAsync(ct);
        if (connection is null) db.CrmConnections.Add(connection = new CrmConnection(tenantId));
        connection.Connect(url!, database, login, server.Protocol, server.Version);
        if (newKey is not null) connection.SaveKey(secrets.Protect(tenantId, newKey), Now);
        connection.WriteIn(input.Language!);
        await db.SaveAsync(ct);
    }

    /// <summary>Checks the saved details again and, if they work, lets waiting inquiries go at once.</summary>
    public async Task CheckAsync(CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        var saved = await FindAsync(ct);
        try
        {
            var key = secrets.Unprotect(tenantId, saved.ProtectedKey) ?? throw new CrmException(CrmFailure.Access, "keyUnreadable");
            var server = await crm.FindServerAsync(saved.Url, ct); // The server may have been upgraded since.
            await crm.CheckAsync(new(saved.Url, saved.Database, saved.Login, key, server.Protocol), ct);
            var connection = await FindAsync(ct);
            connection.Connect(connection.Url, connection.Database, connection.Login, server.Protocol, server.Version);
        }
        catch (CrmException e)
        {
            var connection = await FindAsync(ct);
            if (e.Failure == CrmFailure.Unavailable) connection.Unreachable(e.Code, Now);
            else connection.Block(e.Code);
        }
        await db.SaveAsync(ct);
    }

    public async Task<IReadOnlyList<CrmTeam>> ListTeamsAsync(CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        return await TeamsAsync(tenantId, await FindAsync(ct), ct);
    }

    public async Task ChangeSettingsAsync(CrmSettingsInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        new Check().That("language", input.Language is "en" or "ar").Throw();
        CrmTeam? team = null;
        if (input.TeamId is { } id)
            team = (await TeamsAsync(tenantId, await FindAsync(ct), ct)).SingleOrDefault(t => t.Id == id) ?? throw new InvalidInputException("teamId", "invalid");
        var connection = await FindAsync(ct);
        connection.SendTo(team?.Id, team?.Name);
        connection.WriteIn(input.Language!);
        await db.SaveAsync(ct);
    }

    /// <summary>Deletes the connection and its key. Waiting inquiries stay, and go out if a connection is made again.</summary>
    public async Task DisconnectAsync(CancellationToken ct)
    {
        context.Demand(Permission.ManageIntegrations);
        db.CrmConnections.Remove(await FindAsync(ct));
        db.UnitFeeds.RemoveRange(await db.UnitFeeds.Where(f => f.Kind == FeedKind.Odoo).ToListAsync(ct)); // Otherwise prices would stay locked with nobody to change them.
        await db.SaveAsync(ct);
    }

    public async Task<CrmDeliveryPage> ListDeliveriesAsync(CrmDeliveryStatus? status, int page, CancellationToken ct)
    {
        context.Demand(Permission.ManageIntegrations);
        page = Math.Clamp(page, 1, 100_000);
        var query = db.CrmDeliveries.AsNoTracking().Where(d => status == null || d.Status == status);
        var total = await query.CountAsync(ct);
        var items = await (
            from d in query
            join i in db.Inquiries on d.InquiryId equals i.Id
            orderby d.CreatedAt descending, d.Id
            select new CrmDeliveryItem(d.Id, d.Status, i.FullName, db.Projects.Single(p => p.Id == i.ProjectId).Name,
                db.Buildings.Where(b => b.Id == i.BuildingId).Select(b => b.Code).SingleOrDefault(),
                db.Units.Where(u => u.Id == i.UnitId).Select(u => u.Number).SingleOrDefault(),
                d.CreatedAt, d.LastAttemptAt, d.Status == CrmDeliveryStatus.Waiting ? d.NextAttemptAt : null, d.Attempts, d.Problem, d.ProblemDetail, d.SentAt, d.LeadUrl))
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(items, total, page, PageSize);
    }

    /// <summary>Puts one refused inquiry, or all of them, back in the queue.</summary>
    public async Task RetryAsync(Guid? id, CancellationToken ct)
    {
        context.Demand(Permission.ManageIntegrations);
        var deliveries = await db.CrmDeliveries.Where(d => id == null ? d.Status == CrmDeliveryStatus.Failed : d.Id == id).ToListAsync(ct);
        if (id is not null && deliveries.Count == 0) throw new NotFoundException();
        foreach (var delivery in deliveries) delivery.Retry(Now);
        await db.SaveAsync(ct);
    }

    private async Task<CrmConnection> FindAsync(CancellationToken ct) => await db.CrmConnections.SingleOrDefaultAsync(ct) ?? throw new NotFoundException();

    private async Task<IReadOnlyList<CrmTeam>> TeamsAsync(Guid tenantId, CrmConnection c, CancellationToken ct)
    {
        try
        {
            var key = secrets.Unprotect(tenantId, c.ProtectedKey) ?? throw new CrmException(CrmFailure.Access, "keyUnreadable");
            return await crm.ListTeamsAsync(new(c.Url, c.Database, c.Login, key, c.Protocol), ct);
        }
        catch (CrmException e)
        {
            throw new ConflictException(e.Code);
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
