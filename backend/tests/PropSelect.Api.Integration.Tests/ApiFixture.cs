using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropSelect.Application.Common;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Api.Integration.Tests;

[CollectionDefinition(nameof(ApiCollection))]
public class ApiCollection : ICollectionFixture<ApiFixture>;

/// <summary>Runs the API against a new database on a real SQL Server, removed afterwards.</summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly string _connectionString;

    public ApiFixture()
    {
        var server = Environment.GetEnvironmentVariable("PROPSELECT_TEST_SQL")
            ?? throw new InvalidOperationException("Set PROPSELECT_TEST_SQL to a SQL Server connection string without a database. See README.md.");
        _connectionString = new SqlConnectionStringBuilder(server) { InitialCatalog = $"PropSelectTests_{Guid.NewGuid():N}" }.ConnectionString;
        Factory = CreateFactory(1000);
    }

    public string ConnectionString => _connectionString;
    public WebApplicationFactory<Program> Factory { get; }

    /// <summary>Development mode applies the migration and adds the sample project.</summary>
    public WebApplicationFactory<Program> CreateFactory(int inquiriesPerMinute, int accountRequestsPerMinute = 100_000, bool allowPrivateCrm = true, Action<IWebHostBuilder>? change = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("ConnectionStrings:PropSelect", _connectionString);
            b.UseSetting("Crm:PollSeconds", "0.2");
            b.UseSetting("Crm:AllowPrivateAddresses", allowPrivateCrm.ToString());
            b.UseSetting("RateLimits:InquiriesPerMinute", inquiriesPerMinute.ToString());
            b.UseSetting("RateLimits:AccountRequestsPerMinute", accountRequestsPerMinute.ToString());
            b.UseSetting("RateLimits:PublicReadsPerMinute", "100000");
            change?.Invoke(b);
        });

    /// <summary>Without a workspace, tenant-owned sets are empty unless a test ignores the filter.</summary>
    public PropSelectDbContext CreateDb(TenantContext? tenant = null) =>
        new(new DbContextOptionsBuilder<PropSelectDbContext>().UseSqlServer(_connectionString).Options, tenant ?? new TenantContext());

    public Task InitializeAsync()
    {
        _ = Factory.Services;
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await using var db = CreateDb();
        await db.Database.EnsureDeletedAsync();
    }
}
