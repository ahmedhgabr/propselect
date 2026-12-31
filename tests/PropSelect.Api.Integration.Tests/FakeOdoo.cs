using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace PropSelect.Api.Integration.Tests;

/// <summary>Answers like Odoo 17 or Odoo 19. The answers were copied from real servers.</summary>
public sealed class FakeOdoo : IAsyncDisposable
{
    public const string Database = "sales", Login = "propselect@example.test";

    private readonly WebApplication _app;
    private readonly bool _json2;

    public string Key { get; set; } = "good-key-" + Guid.NewGuid().ToString("N");
    public bool MayCreateLeads { get; set; } = true;
    public bool Down { get; set; }
    /// <summary>Saves the lead but breaks the connection before answering, the hardest case to recover from.</summary>
    public bool LoseAnswers { get; set; }
    /// <summary>Closes this many connections without answering, as a busy Odoo 17 does.</summary>
    public int Drops;
    public string? Refusal { get; set; }
    public int Loads;
    public ConcurrentDictionary<string, string[]> Leads { get; } = [];
    public string Url { get; }

    private FakeOdoo(bool json2)
    {
        _json2 = json2;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();
        _app.Run(AnswerAsync);
        _app.StartAsync().GetAwaiter().GetResult();
        Url = _app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
    }

    public static FakeOdoo Start(bool json2 = true) => new(json2);

    public object Form(string? key = null, string? url = null, string? login = Login, string? database = Database, string language = "en") =>
        new { url = url ?? Url, database, login, apiKey = key ?? Key, language };

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private async Task AnswerAsync(HttpContext http)
    {
        if (Down)
        {
            http.Response.StatusCode = 503;
            return;
        }
        if (Interlocked.Decrement(ref Drops) >= 0)
        {
            http.Abort();
            return;
        }
        var body = http.Request.Method == "POST" ? (await JsonDocument.ParseAsync(http.Request.Body)).RootElement : default;
        var path = http.Request.Path.Value!;
        if (path == "/jsonrpc")
        {
            var p = body.GetProperty("params");
            var args = p.GetProperty("args").EnumerateArray().ToArray();
            object? result = (p.GetProperty("service").GetString(), p.GetProperty("method").GetString()) switch
            {
                ("common", "version") => new { server_version = _json2 ? "19.0-20261223" : "17.0-20260908", server_serie = _json2 ? "19.0" : "17.0" },
                ("common", "authenticate") when args[0].GetString() != Database => null,
                ("common", "authenticate") => args[1].GetString() == Login && args[2].GetString() == Key ? 6 : false,
                _ => Call(args[3].GetString()!, args[4].GetString()!, args[5].EnumerateArray().ToArray(), args[6], http),
            };
            await http.Response.WriteAsJsonAsync(result is null
                ? new { jsonrpc = "2.0", error = new { code = 200, data = new { name = "psycopg2.OperationalError", message = "database \"x\" does not exist" } } }
                : (object)new { jsonrpc = "2.0", result });
        }
        else if (_json2 && path.StartsWith("/json/2/"))
        {
            if (http.Request.Headers["X-Odoo-Database"] is [{ } db] && db != Database)
            {
                http.Response.StatusCode = 404;
                await http.Response.WriteAsync("<!DOCTYPE html><title>404 Not Found</title>");
                return;
            }
            if (http.Request.Headers.Authorization != $"Bearer {Key}")
            {
                http.Response.StatusCode = 401;
                await http.Response.WriteAsJsonAsync(new { name = "werkzeug.exceptions.Unauthorized", message = "Invalid apikey" });
                return;
            }
            var parts = path.Split('/');
            var positional = parts[4] == "load" ? new[] { body.GetProperty("fields"), body.GetProperty("data") } : [];
            await http.Response.WriteAsJsonAsync(Call(parts[3], parts[4], positional, body, http));
        }
        else
        {
            http.Response.StatusCode = 404;
            await http.Response.WriteAsync("<!DOCTYPE html>");
        }
    }

    private object Call(string model, string method, JsonElement[] args, JsonElement named, HttpContext http)
    {
        if (method is "has_access" or "check_access_rights") return MayCreateLeads;
        if (model == "crm.team") return new[] { new { id = 1, name = "Sales" }, new { id = 4, name = "New projects" } };
        Assert.Equal(("crm.lead", "load"), (model, method));
        Assert.Equal(("update", true), (named.GetProperty("context").GetProperty("mode").GetString(), named.GetProperty("context").GetProperty("noupdate").GetBoolean()));
        Interlocked.Increment(ref Loads);
        if (Refusal is not null) return new { ids = false, messages = new[] { new { type = "error", message = Refusal } } };
        var row = args[1][0].EnumerateArray().Select(v => v.GetString()!).ToArray();
        Leads.TryAdd(row[0], row);
        if (LoseAnswers) http.Abort();
        return new { ids = new[] { Leads.Keys.Order().ToList().IndexOf(row[0]) + 1 }, messages = Array.Empty<object>(), nextrow = 0 };
    }
}
