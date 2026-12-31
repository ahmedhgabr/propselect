using PropSelect.Domain.Crm;

namespace PropSelect.Application.Crm;

/// <summary>Everything needed to reach one database. <paramref name="Key"/> is readable here: never log or return this record.</summary>
public sealed record CrmAccess(string Url, string? Database, string? Login, string Key, OdooProtocol Protocol)
{
    public override string ToString() => Url;
}

public sealed record CrmServer(OdooProtocol Protocol, string Version);

public sealed record CrmTeam(int Id, string Name);

/// <param name="Reference">Identifies the inquiry in the CRM, so sending it twice creates one lead.</param>
/// <param name="NotesHtml">Safe HTML: every value in it is already encoded.</param>
public sealed record CrmLead(string Reference, string Title, string ContactName, string Phone, string NotesHtml, int? TeamId);

public enum CrmFailure
{
    /// <summary>No useful answer. Try later.</summary>
    Unavailable,
    /// <summary>The key, database or permissions are wrong. A person has to fix it.</summary>
    Access,
    /// <summary>The CRM answered and refused this lead.</summary>
    Rejected,
}

public sealed class CrmException(CrmFailure failure, string code, string? detail = null) : Exception(code)
{
    public CrmFailure Failure { get; } = failure;
    public string Code { get; } = code;
    public string? Detail { get; } = detail;
}

/// <summary>The one CRM supported today. Another one would get its own implementation of this interface.</summary>
public interface ICrm
{
    /// <summary>Accepts what people paste, such as a link to an Odoo page, and returns the server's address or null.</summary>
    string? ReadAddress(string? input);

    /// <summary>Finds out which protocol the server speaks.</summary>
    Task<CrmServer> FindServerAsync(string url, CancellationToken ct);

    /// <summary>Signs in and checks that leads can be created.</summary>
    Task CheckAsync(CrmAccess access, CancellationToken ct);

    Task<IReadOnlyList<CrmTeam>> ListTeamsAsync(CrmAccess access, CancellationToken ct);

    /// <summary>Creates the lead, or finds the one created earlier for the same reference and leaves it unchanged.</summary>
    Task<int> SendAsync(CrmAccess access, CrmLead lead, CancellationToken ct);

    string LinkTo(string url, int leadId);
}

/// <summary>Encrypts CRM keys. Each workspace's keys can only be read as that workspace's.</summary>
public interface ISecretStore
{
    string Protect(Guid tenantId, string secret);
    /// <summary>Null when the encryption key is gone, for example after moving servers without it.</summary>
    string? Unprotect(Guid tenantId, string protectedSecret);
}
