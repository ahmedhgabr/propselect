using System.Net;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PropSelect.Application.Projects;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Projects;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Operations;

public sealed class WebAddresses(IConfiguration configuration, IMemoryCache cache, IServiceScopeFactory scopes) : IWebAddresses
{
    public string SiteHost { get; } = new Uri(configuration["App:PublicUrl"] ?? "http://localhost:5173").Host;

    /// <summary>Compares the addresses behind both names, which also works for names that point to ours through another name.</summary>
    public async Task<bool> LeadsHereAsync(string host, CancellationToken ct)
    {
        try
        {
            var ours = await Dns.GetHostAddressesAsync(SiteHost, ct);
            return (await Dns.GetHostAddressesAsync(host, ct)).Intersect(ours).Any();
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public async Task<string?> ProjectAtAsync(string host, CancellationToken ct)
    {
        // Health checks and our own tools come by "localhost" or a number, and must work without the database.
        if (host.Length > Project.MaxDomain || !host.Contains('.') || IPAddress.TryParse(host.Trim('[', ']'), out _) || host.Equals(SiteHost, StringComparison.OrdinalIgnoreCase)) return null;
        // Anyone can invent host names, so those without a project are not remembered.
        if (cache.TryGetValue(Key(host), out string? known)) return known;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PropSelectDbContext>();
        var slug = await db.AcrossTenants<Project>().Where(p => p.Domain == host && p.DomainCheckedAt != null && db.Tenants.Any(t => t.Id == p.TenantId && t.IsActive))
            .Select(p => p.Slug).SingleOrDefaultAsync(ct);
        return slug is null ? null : cache.Set(Key(host), slug, TimeSpan.FromMinutes(1));
    }

    public void Forget(string host) => cache.Remove(Key(host));

    private static string Key(string host) => "domain " + host.ToLowerInvariant();
}
