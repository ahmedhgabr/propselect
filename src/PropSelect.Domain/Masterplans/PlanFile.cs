using PropSelect.Domain.Common;

namespace PropSelect.Domain.Masterplans;

/// <summary>A cleaned drawing or photo. Files never change, so several versions can share one.</summary>
public sealed class PlanFile : ITenantOwned
{
    public const string Svg = "image/svg+xml", WebP = "image/webp", Jpeg = "image/jpeg";

    private PlanFile() { }

    public PlanFile(Guid tenantId, string contentType, byte[] content)
    {
        if (contentType is not (Svg or WebP or Jpeg)) throw new DomainException("Unsupported drawing type.");
        if (content.Length == 0) throw new DomainException("The drawing is empty.");
        TenantId = tenantId;
        ContentType = contentType;
        Content = content;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string ContentType { get; private set; } = null!;
    public byte[] Content { get; private set; } = null!;
}
