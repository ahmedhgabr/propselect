using PropSelect.Domain.Common;

namespace PropSelect.Domain.Crm;

/// <summary>Active sends inquiries. Blocked waits for an administrator, because trying again cannot help.</summary>
public enum CrmConnectionState { Active, Blocked }

/// <summary>How to talk to the server. Odoo 19 introduced the second and will drop the first in version 22.</summary>
public enum OdooProtocol { Rpc, Json2 }

/// <summary>A workspace's own Odoo database. At most one per workspace.</summary>
public sealed class CrmConnection : IAudited
{
    private CrmConnection() { }

    public CrmConnection(Guid tenantId) => TenantId = tenantId;

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    /// <summary>Scheme, host and port only.</summary>
    public string Url { get; private set; } = null!;
    public string? Database { get; private set; }
    public string? Login { get; private set; }
    public string ProtectedKey { get; private set; } = null!;
    /// <summary>Odoo 19 keys last three months at most, so people need to know how old this one is.</summary>
    public DateTime KeySavedAt { get; private set; }
    public OdooProtocol Protocol { get; private set; }
    public string ServerVersion { get; private set; } = null!;
    public int? TeamId { get; private set; }
    public string? TeamName { get; private set; }
    /// <summary>Language of the text written into leads.</summary>
    public string Language { get; private set; } = "en";
    public CrmConnectionState State { get; private set; }
    /// <summary>Why the last attempt failed, as a code the page translates.</summary>
    public string? Problem { get; private set; }
    public int Failures { get; private set; }
    public DateTime? NextAttemptAt { get; private set; }
    public DateTime? LastSentAt { get; private set; }
    public byte[] RowVersion { get; private set; } = null!;

    public string AuditLabel => Url;
    public IReadOnlySet<string> HiddenFromHistory => Hidden;
    private static readonly HashSet<string> Hidden =
        [nameof(ProtectedKey), nameof(State), nameof(Problem), nameof(Failures), nameof(NextAttemptAt), nameof(LastSentAt), nameof(TeamId), nameof(Protocol)];

    /// <summary>Call only with details that have just been checked against the server.</summary>
    public void Connect(string url, string? database, string? login, OdooProtocol protocol, string serverVersion)
    {
        url = Guard.Text(url, "Address", 300);
        if (Url is not null && (Url != url || Database != database)) SendTo(null, null); // Team numbers belong to one database.
        Url = url;
        Database = database;
        Login = login;
        Protocol = protocol;
        ServerVersion = Guard.Text(serverVersion, "Version", 60);
        Recover();
    }

    public void SaveKey(string protectedKey, DateTime nowUtc) => (ProtectedKey, KeySavedAt) = (Guard.Text(protectedKey, "Key", 2000), nowUtc);

    public void SendTo(int? teamId, string? teamName) => (TeamId, TeamName) = (teamId, teamName);

    public void WriteIn(string language) => Language = language is "en" or "ar" ? language : throw new DomainException("Unknown language.");

    public void Sent(DateTime nowUtc)
    {
        Recover();
        LastSentAt = nowUtc;
    }

    /// <summary>The server did not answer. Everything waits, and nothing counts as lost.</summary>
    public void Unreachable(string problem, DateTime nowUtc)
    {
        Problem = problem;
        NextAttemptAt = nowUtc + CrmDelivery.Delay(++Failures);
    }

    public void Block(string problem) => (State, Problem, NextAttemptAt) = (CrmConnectionState.Blocked, problem, null);

    private void Recover() => (State, Problem, Failures, NextAttemptAt) = (CrmConnectionState.Active, null, 0, null);
}
