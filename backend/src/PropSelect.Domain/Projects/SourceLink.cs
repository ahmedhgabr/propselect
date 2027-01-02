using System.Security.Cryptography;
using PropSelect.Domain.Common;
using PropSelect.Domain.Inquiries;

namespace PropSelect.Domain.Projects;

/// <summary>A project's address for one ad, channel or broker, so the team knows where a request came from. It says nothing about who opened it.</summary>
public sealed class SourceLink : IAudited
{
    public const int CodeLength = 6, MaxName = 100;
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789"; // Without those that look alike.

    private static readonly IReadOnlySet<string> Hidden = new HashSet<string> { nameof(Presses) };

    private SourceLink() { }

    public SourceLink(Guid tenantId, Guid projectId, string name, string? whatsApp, DateTime createdAtUtc, Guid? brokerId = null)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        Code = RandomNumberGenerator.GetString(Letters, CodeLength);
        CreatedAt = createdAtUtc;
        BrokerId = brokerId;
        Change(name, whatsApp, isActive: true);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    /// <summary>The part of the address after "via". Never changes, because the link is already out there.</summary>
    public string Code { get; private set; } = null!;
    /// <summary>For the team only. Buyers never see it.</summary>
    public string Name { get; private set; } = null!;
    /// <summary>Who answers buyers that came through this link. Empty means the project's sales team.</summary>
    public string? WhatsApp { get; private set; }
    /// <summary>When off, the address still opens the project, as if it had no source.</summary>
    public bool IsActive { get; private set; }
    /// <summary>How often buyers pressed WhatsApp after coming through this link. Only a number: nothing about who or when.</summary>
    public int Presses { get; private set; }
    public DateTime CreatedAt { get; private set; }
    /// <summary>Whose own link this is. Their access switches it on and off.</summary>
    public Guid? BrokerId { get; private set; }

    public string AuditLabel => Name;
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    public void Change(string name, string? whatsApp, bool isActive)
    {
        Name = Guard.Text(name, "Name", MaxName);
        WhatsApp = string.IsNullOrWhiteSpace(whatsApp) ? null : PhoneNumber.TryNormalize(whatsApp, out var number) ? number : throw new DomainException("Invalid WhatsApp number.");
        IsActive = isActive;
    }
}
