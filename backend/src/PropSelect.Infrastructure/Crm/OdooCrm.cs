using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using PropSelect.Application.Crm;
using PropSelect.Domain.Crm;

namespace PropSelect.Infrastructure.Crm;

/// <summary>
/// Speaks both of Odoo's official external APIs: JSON-2 for version 19 and later, and RPC for 14 to 18.
/// The address comes from a customer, so answers are limited in size, redirects are refused, and
/// <see cref="PublicNetworkOnly"/> keeps requests away from our own network.
/// </summary>
internal sealed partial class OdooCrm : ICrm, IUnitRecords, IDisposable
{
    private const int OldestVersion = 14, FirstJson2Version = 19;

    private readonly HttpClient _http;
    private readonly bool _allowPrivate;

    public OdooCrm(IConfiguration configuration)
    {
        // For development and tests, where Odoo runs on the same machine.
        _allowPrivate = configuration.GetValue("Crm:AllowPrivateAddresses", false);
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false, // A proxy would do the connecting, and the address check below would not see it.
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        if (!_allowPrivate) handler.ConnectCallback = PublicNetworkOnly.ConnectAsync;
        _http = new(handler) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 2_000_000 };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PropSelect");
    }

    public void Dispose() => _http.Dispose();

    public string? ReadAddress(string? input)
    {
        var text = input?.Trim() ?? "";
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.UserInfo.Length > 0 || uri.Host.Length == 0) return null;
        return uri.Scheme == "https" || (_allowPrivate && uri.Scheme == "http") ? uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant() : null;
    }

    public string LinkTo(string url, int leadId) => $"{url}/web#id={leadId}&model=crm.lead&view_type=form";

    public async Task<CrmServer> FindServerAsync(string url, CancellationToken ct)
    {
        // Every version up to 21 answers the first, and 19 and later the second.
        var (_, answer) = await SendAsync(HttpMethod.Post, $"{url}/jsonrpc", Rpc("common", "version"), null, ct);
        var version = Text(Get(answer, "result"), "server_version");
        if (version is null)
        {
            (_, answer) = await SendAsync(HttpMethod.Get, $"{url}/json/version", null, null, ct);
            version = Text(answer, "version");
        }
        // Looks like 17.0-20260908, or saas~19.1+e for Odoo Online.
        if (version is null || !int.TryParse(FirstNumber().Match(version).Value, out var major)) throw new CrmException(CrmFailure.Unavailable, "notOdoo");
        if (major < OldestVersion) throw new CrmException(CrmFailure.Access, "oldVersion");
        return new(major >= FirstJson2Version ? OdooProtocol.Json2 : OdooProtocol.Rpc, version.Length > 60 ? version[..60] : version);
    }

    public async Task CheckAsync(CrmAccess access, CancellationToken ct)
    {
        var allowed = access.Protocol == OdooProtocol.Json2
            ? await CallAsync(access, "crm.lead", "has_access", [], new() { ["operation"] = "create" }, ct)
            : await CallAsync(access, "crm.lead", "check_access_rights", ["create", false], [], ct);
        if (allowed.ValueKind != JsonValueKind.True) throw new CrmException(CrmFailure.Access, "noAccess");
    }

    public async Task<IReadOnlyList<CrmTeam>> ListTeamsAsync(CrmAccess access, CancellationToken ct)
    {
        var teams = await CallAsync(access, "crm.team", "search_read", [], new() { ["domain"] = Array.Empty<object>(), ["fields"] = new[] { "name" }, ["limit"] = 200 }, ct);
        return teams.ValueKind != JsonValueKind.Array ? throw new CrmException(CrmFailure.Unavailable, "unexpected")
            : [.. teams.EnumerateArray().Select(t => new CrmTeam(t.GetProperty("id").GetInt32(), Text(t, "name") ?? "")).OrderBy(t => t.Name)];
    }

    public async Task<int> SendAsync(CrmAccess access, CrmLead lead, CancellationToken ct)
    {
        // "load" is what Odoo's own import screen uses. It stores our reference in the same transaction as the lead.
        // With this context, a reference that already exists is found and its lead is left as the sales team edited it.
        var fields = new[] { "id", "name", "contact_name", "phone", "description", "user_id/.id", "team_id/.id" };
        // No salesperson: otherwise every lead would belong to the user whose key this is.
        var data = new[] { new[] { lead.Reference, lead.Title, lead.ContactName, lead.Phone, lead.NotesHtml, "", lead.TeamId?.ToString() ?? "" } };
        var context = new { mode = "update", noupdate = true };
        var result = access.Protocol == OdooProtocol.Json2
            ? await CallAsync(access, "crm.lead", "load", [], new() { ["fields"] = fields, ["data"] = data, ["context"] = context }, ct)
            : await CallAsync(access, "crm.lead", "load", [fields, data], new() { ["context"] = context }, ct);
        if (Get(result, "ids") is { ValueKind: JsonValueKind.Array } ids && ids.GetArrayLength() == 1 && ids[0].TryGetInt32(out var id)) return id;
        var reason = Get(result, "messages") is { ValueKind: JsonValueKind.Array } messages && messages.GetArrayLength() > 0 ? Text(messages[0], "message") : null;
        throw new CrmException(CrmFailure.Rejected, "rejected", reason);
    }

    public async Task<IReadOnlyList<SourceModel>> ListModelsAsync(CrmAccess access, CancellationToken ct)
    {
        var models = await RecordsAsync(access, "ir.model", new() { ["domain"] = new object[] { new object[] { "transient", "=", false } }, ["fields"] = new[] { "model", "name" }, ["order"] = "model" }, ct);
        return [.. models.EnumerateArray().Select(m => new SourceModel(Text(m, "model") ?? "", Text(m, "name") ?? "")).Where(m => m.Name.Length > 0)];
    }

    public async Task<IReadOnlyList<SourceField>> ListFieldsAsync(CrmAccess access, string model, CancellationToken ct)
    {
        var fields = await ModelAsync(() => CallAsync(access, model, "fields_get", [], new() { ["attributes"] = new[] { "string", "type", "selection" } }, ct));
        if (fields.ValueKind != JsonValueKind.Object) throw new CrmException(CrmFailure.Unavailable, "unexpected");
        return [.. fields.EnumerateObject().Select(f => new SourceField(f.Name, Text(f.Value, "string") ?? f.Name, Text(f.Value, "type") ?? "",
                Get(f.Value, "selection") is { ValueKind: JsonValueKind.Array } choices ? [.. choices.EnumerateArray().Select(c => new SourceValue(Plain(c[0]), Plain(c[1])))] : []))
            .Where(f => ReadableTypes.Contains(f.Type)).OrderBy(f => f.Label, StringComparer.OrdinalIgnoreCase)];
    }

    public async Task<IReadOnlyList<IReadOnlyDictionary<string, RecordValue>>> ReadAsync(CrmAccess access, string model, IReadOnlyCollection<SourceField> fields, (SourceField Field, string Value)? filter, int max, CancellationToken ct)
    {
        object[] domain = filter is not { } f ? [] : [new object[] { f.Field.Name, "=", f.Field.Type switch
        {
            "many2one" or "integer" when long.TryParse(f.Value, out var id) => id,
            "boolean" => f.Value == "true",
            _ => f.Value,
        } }];
        var types = fields.ToDictionary(x => x.Name);
        var rows = new List<IReadOnlyDictionary<string, RecordValue>>();
        while (true)
        {
            var page = await RecordsAsync(access, model, new() { ["domain"] = domain, ["fields"] = types.Keys.ToArray(), ["limit"] = PageSize, ["offset"] = rows.Count, ["order"] = "id" }, ct);
            foreach (var record in page.EnumerateArray())
                rows.Add(types.Values.Select(t => (t.Name, Value: Read(t, Get(record, t.Name)))).Where(x => x.Value is not null).ToDictionary(x => x.Name, x => x.Value!));
            if (rows.Count > max) throw new CrmException(CrmFailure.Rejected, "tooManyRecords");
            if (page.GetArrayLength() < PageSize || rows.Count >= MostRecords) return rows;
        }
    }

    private const int PageSize = 500, MostRecords = 20_000;

    /// <summary>Pictures, and lists of other records, say nothing about one unit.</summary>
    private static readonly HashSet<string> ReadableTypes = ["char", "text", "selection", "many2one", "integer", "float", "monetary", "boolean"];

    /// <summary>Odoo writes false for anything empty, and [7, "Block A"] for a linked record.</summary>
    private static RecordValue? Read(SourceField field, JsonElement? value) => value switch
    {
        { ValueKind: JsonValueKind.Number } n => new(Plain(n), Plain(n), n.TryGetDecimal(out var number) ? number : null),
        { ValueKind: JsonValueKind.String } s when s.GetString()!.Trim() is { Length: > 0 } text => new(text, field.Options.FirstOrDefault(o => o.Value == text)?.Label ?? text, null),
        { ValueKind: JsonValueKind.Array } link when link.GetArrayLength() == 2 => new(Plain(link[0]), Plain(link[1]), null),
        { ValueKind: JsonValueKind.True } => new("true", "true", null),
        { ValueKind: JsonValueKind.False } when field.Type == "boolean" => new("false", "false", null),
        _ => null,
    };

    private static string Plain(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    private async Task<JsonElement> RecordsAsync(CrmAccess access, string model, Dictionary<string, object> named, CancellationToken ct)
    {
        var records = await ModelAsync(() => CallAsync(access, model, "search_read", [], named, ct));
        return records.ValueKind == JsonValueKind.Array ? records : throw new CrmException(CrmFailure.Unavailable, "unexpected");
    }

    private static async Task<JsonElement> ModelAsync(Func<Task<JsonElement>> call)
    {
        try
        {
            return await call();
        }
        catch (CrmException e) when (e.Code is "noCrm" or "noAccess")
        {
            throw new CrmException(CrmFailure.Access, e.Code == "noCrm" ? "noModel" : "noModelAccess");
        }
    }

    private Task<JsonElement> CallAsync(CrmAccess access, string model, string method, object[] args, Dictionary<string, object> named, CancellationToken ct) =>
        access.Protocol == OdooProtocol.Json2 ? Json2Async(access, model, method, named, ct) : RpcAsync(access, model, method, args, named, ct);

    private async Task<JsonElement> Json2Async(CrmAccess access, string model, string method, Dictionary<string, object> body, CancellationToken ct)
    {
        var (status, answer) = await SendAsync(HttpMethod.Post, $"{access.Url}/json/2/{model}/{method}", body, access, ct);
        if (status == HttpStatusCode.OK) return answer ?? throw new CrmException(CrmFailure.Unavailable, "unexpected");
        if (status == HttpStatusCode.Unauthorized) throw new CrmException(CrmFailure.Access, "keyRefused");
        // Without a matching database Odoo answers with a plain page instead of JSON.
        if (status == HttpStatusCode.NotFound && answer is null) throw new CrmException(CrmFailure.Access, "database");
        if (status == HttpStatusCode.NotFound) throw new CrmException(CrmFailure.Access, "noCrm");
        if (answer is null) throw new CrmException(CrmFailure.Unavailable, "unreachable");
        throw Explain(Text(answer, "name"), Text(answer, "message"));
    }

    private async Task<JsonElement> RpcAsync(CrmAccess access, string model, string method, object[] args, Dictionary<string, object> named, CancellationToken ct)
    {
        var user = await RpcAsync(access.Url, "common", "authenticate", [access.Database!, access.Login!, access.Key, new { }], ct);
        if (!user.TryGetInt32OrNull(out var userId)) throw new CrmException(CrmFailure.Access, "keyRefused");
        return await RpcAsync(access.Url, "object", "execute_kw", [access.Database!, userId, access.Key, model, method, args, named], ct);
    }

    private async Task<JsonElement> RpcAsync(string url, string service, string method, object[] args, CancellationToken ct)
    {
        var (_, answer) = await SendAsync(HttpMethod.Post, $"{url}/jsonrpc", Rpc(service, method, args), null, ct);
        if (Get(answer, "error") is { } error)
        {
            var (name, message) = (Text(Get(error, "data"), "name"), Text(Get(error, "data"), "message"));
            if (service == "common" && name?.Contains("OperationalError") == true) throw new CrmException(CrmFailure.Access, "database");
            if (message?.Contains($"Object {args.ElementAtOrDefault(3)} doesn't exist") == true) throw new CrmException(CrmFailure.Access, "noCrm");
            throw Explain(name, message);
        }
        return Get(answer, "result") ?? throw new CrmException(CrmFailure.Unavailable, "unreachable");
    }

    private static CrmException Explain(string? name, string? message)
    {
        name ??= "";
        if (name.EndsWith("AccessDenied")) return new(CrmFailure.Access, "keyRefused");
        if (name.EndsWith("AccessError") || name.EndsWith("Forbidden")) return new(CrmFailure.Access, "noAccess");
        // Database restarts and locks pass by themselves.
        return name.StartsWith("psycopg2") ? new(CrmFailure.Unavailable, "unreachable") : new(CrmFailure.Rejected, "rejected", message);
    }

    /// <summary>
    /// Odoo 17 sometimes closes a connection without answering when requests arrive together, about 1 to 10% of them in our tests.
    /// Every call made here can safely be repeated, so it is, before anyone is told that Odoo is down.
    /// </summary>
    private async Task<(HttpStatusCode Status, JsonElement? Json)> SendAsync(HttpMethod method, string url, object? body, CrmAccess? access, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SendOnceAsync(method, url, body, access, ct);
            }
            catch (HttpRequestException e) when (e.InnerException is IOException && attempt < 4) // Closed or reset, not refused.
            {
                await Task.Delay(attempt * 150, ct);
            }
            catch (HttpRequestException e)
            {
                throw new CrmException(CrmFailure.Unavailable, e.InnerException is PrivateAddressException ? "privateAddress" : e.HttpRequestError switch
                {
                    HttpRequestError.NameResolutionError => "addressNotFound",
                    HttpRequestError.SecureConnectionError => "certificate",
                    _ => "unreachable",
                });
            }
        }
    }

    /// <summary>Returns no JSON when the answer is something else. Failures never carry the server's text, only a code.</summary>
    private async Task<(HttpStatusCode Status, JsonElement? Json)> SendOnceAsync(HttpMethod method, string url, object? body, CrmAccess? access, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
            await request.Content.LoadIntoBufferAsync(ct); // Sends a length instead of chunks, which some proxies in front of Odoo refuse.
        }
        if (access is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access.Key);
            if (access.Database is not null) request.Headers.TryAddWithoutValidation("X-Odoo-Database", access.Database);
        }
        try
        {
            using var response = await _http.SendAsync(request, ct);
            if ((int)response.StatusCode is >= 300 and < 400) throw new CrmException(CrmFailure.Unavailable, "redirected");
            if ((int)response.StatusCode is 429 or 502 or 503 or 504) throw new CrmException(CrmFailure.Unavailable, "unreachable");
            var content = await response.Content.ReadAsByteArrayAsync(ct);
            try
            {
                using var document = JsonDocument.Parse(content);
                return (response.StatusCode, document.RootElement.Clone());
            }
            catch (JsonException)
            {
                return (response.StatusCode, null);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new CrmException(CrmFailure.Unavailable, "timeout");
        }
    }

    private static object Rpc(string service, string method, params object[] args) =>
        new { jsonrpc = "2.0", method = "call", @params = new { service, method, args } };

    private static JsonElement? Get(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var value) ? value : null;

    private static string? Text(JsonElement? parent, string name) => Get(parent, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    [GeneratedRegex("[0-9]+")]
    private static partial Regex FirstNumber();
}

file static class JsonExtensions
{
    /// <summary>Odoo answers false instead of a number when the login fails.</summary>
    public static bool TryGetInt32OrNull(this JsonElement e, out int value)
    {
        value = 0;
        return e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out value);
    }
}
