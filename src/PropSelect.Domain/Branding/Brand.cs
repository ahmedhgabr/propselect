using System.Text.RegularExpressions;
using PropSelect.Domain.Common;

namespace PropSelect.Domain.Branding;

/// <summary>How a developer's public pages look. Without a record they keep the standard look.</summary>
public sealed partial class Brand : IAudited
{
    private Brand() { }

    public Brand(Guid tenantId) => TenantId = tenantId;

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? LogoFileId { get; private set; }
    /// <summary>Such as #0b5fa5. It ends up in the page's styles, so nothing else is accepted.</summary>
    public string? Color { get; private set; }

    public string AuditLabel => "";

    public static bool IsColor(string value) => ColorPattern().IsMatch(value);

    public void SetColor(string? color)
    {
        if (color is not null && !IsColor(color)) throw new DomainException("Invalid colour.");
        Color = color?.ToLowerInvariant();
    }

    /// <summary>Null removes the logo.</summary>
    public void SetLogo(Guid? fileId) => LogoFileId = fileId;

    [GeneratedRegex(@"\A#[0-9A-Fa-f]{6}\z")]
    private static partial Regex ColorPattern();
}
