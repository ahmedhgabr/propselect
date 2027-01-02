using System.Security.Cryptography;
using System.Text;
using PropSelect.Domain.Brokers;
using PropSelect.Domain.Common;

namespace PropSelect.Domain.Identity;

/// <summary>A single-use link into a workspace. Only a hash of its secret is stored.</summary>
public sealed class Invitation : IAudited
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private static readonly IReadOnlySet<string> Hidden = new HashSet<string> { nameof(Grants) };

    private Invitation() { }

    public Invitation(Guid tenantId, string email, MemberRole role, string token, DateTime nowUtc, IReadOnlyList<BrokerGrant>? grants = null)
    {
        TenantId = tenantId;
        Email = Guard.Text(email, "Email", 256).ToLowerInvariant();
        Role = role;
        TokenHash = Hash(token);
        ExpiresAt = nowUtc + Lifetime;
        if (grants is { Count: > 0 } && role != MemberRole.Broker) throw new DomainException("Only brokers are invited to single projects.");
        Grants = grants ?? [];
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Email { get; private set; } = null!;
    public MemberRole Role { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTime ExpiresAt { get; private set; }

    /// <summary>The projects that open to a broker who accepts.</summary>
    public IReadOnlyList<BrokerGrant> Grants { get; private set; } = [];

    public string AuditLabel => Email;
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    public static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
