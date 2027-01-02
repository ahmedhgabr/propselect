using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Projects;

/// <param name="Domain">The developer's own address, whether or not it leads here yet.</param>
/// <param name="SiteHost">Where that address has to lead.</param>
public sealed record WebsiteView(IReadOnlyList<string> AllowedSites, string? Domain, bool DomainWorks, string SiteHost, string? PreviewKey, string Version);
public sealed record WebsiteInput(IReadOnlyList<string>? AllowedSites, string? Domain, string? Version);

/// <summary>Our own address on the internet, and where others lead.</summary>
public interface IWebAddresses
{
    string SiteHost { get; }
    Task<bool> LeadsHereAsync(string host, CancellationToken ct);
    /// <summary>The project shown at a developer's own address. Remembered for a minute.</summary>
    Task<string?> ProjectAtAsync(string host, CancellationToken ct);
    void Forget(string host);
}

/// <summary>How a project appears on the developer's own website, and the private preview.</summary>
public sealed partial class WebsiteService(IAppDb db, ITenantContext context, IWebAddresses addresses, TimeProvider clock)
{
    public async Task<WebsiteView> GetAsync(Guid projectId, CancellationToken ct)
    {
        var p = await FindAsync(projectId, ct);
        return new(p.AllowedSites, p.Domain, p.DomainCheckedAt is not null, addresses.SiteHost, p.PreviewKey, Convert.ToBase64String(p.RowVersion));
    }

    public async Task SaveAsync(Guid projectId, WebsiteInput input, CancellationToken ct)
    {
        var p = await FindAsync(projectId, ct);
        var sites = (input.AllowedSites ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Select(SiteOf).Distinct().ToList();
        var domain = string.IsNullOrWhiteSpace(input.Domain) ? null : SiteOf(input.Domain)?["https://".Length..];
        new Check()
            .That("allowedSites", sites.Count <= Project.MaxSites && !sites.Contains(null))
            .That("domain", string.IsNullOrWhiteSpace(input.Domain) || domain is not null && !domain.Contains(':') && domain != addresses.SiteHost && !domain.EndsWith("." + addresses.SiteHost))
            .Throw();
        db.ExpectVersion(p, input.Version);
        if (p.Domain is { } old && old != domain) addresses.Forget(old);
        p.AllowSites(sites!);
        p.SetDomain(domain);
        await db.SaveAsync(ct);
    }

    /// <summary>The address starts to work once it leads to our server. Asking again later also notices when it stopped.</summary>
    public async Task CheckDomainAsync(Guid projectId, CancellationToken ct)
    {
        var p = await FindAsync(projectId, ct);
        if (p.Domain is not { } domain) throw new NotFoundException();
        var leadsHere = await addresses.LeadsHereAsync(domain, ct);
        p.ConfirmDomain(leadsHere ? clock.GetUtcNow().UtcDateTime : null);
        await db.SaveAsync(ct);
        addresses.Forget(domain);
        if (!leadsHere) throw new ConflictException("addressElsewhere");
    }

    public async Task OpenPreviewAsync(Guid projectId, bool open, CancellationToken ct)
    {
        var p = await FindAsync(projectId, ct);
        p.OpenPreview(open ? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)) : null, clock.GetUtcNow().UtcDateTime);
        await db.SaveAsync(ct);
    }

    private async Task<Project> FindAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        return await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException();
    }

    /// <summary>"company.com/homes" becomes "https://company.com". These end up in a security header, so nothing unusual passes.</summary>
    private static string? SiteOf(string text)
    {
        text = text.Trim();
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length > 0) return null;
        var host = uri.IdnHost.ToLowerInvariant();
        return host.Length <= Project.MaxDomain && HostName().IsMatch(host) ? $"https://{host}{(uri.IsDefaultPort ? "" : $":{uri.Port}")}" : null;
    }

    [GeneratedRegex(@"^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]([a-z0-9-]{0,61}[a-z0-9])$")]
    private static partial Regex HostName();
}
