using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using PropSelect.Application.Crm;

namespace PropSelect.Infrastructure.Crm;

/// <summary>Uses ASP.NET Core data protection, whose keys live outside the database. A stolen database backup reveals no CRM key.</summary>
internal sealed class SecretStore(IDataProtectionProvider provider) : ISecretStore
{
    public string Protect(Guid tenantId, string secret) => For(tenantId).Protect(secret);

    public string? Unprotect(Guid tenantId, string protectedSecret)
    {
        try
        {
            return For(tenantId).Unprotect(protectedSecret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private IDataProtector For(Guid tenantId) => provider.CreateProtector("CrmKey", tenantId.ToString("N"));
}
