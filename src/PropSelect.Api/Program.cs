using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PropSelect.Api;
using PropSelect.Api.Endpoints;
using PropSelect.Application.Crm;
using PropSelect.Application.Inquiries;
using PropSelect.Application.Imports;
using PropSelect.Application.Inventory;
using PropSelect.Application.Masterplans;
using PropSelect.Application.Projects;
using PropSelect.Application.Team;
using PropSelect.Infrastructure;
using PropSelect.Infrastructure.Identity;
using PropSelect.Infrastructure.Persistence;
using PropSelect.Infrastructure.Persistence.Seed;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("PropSelect");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Set the connection string in the ConnectionStrings__PropSelect environment variable.");

builder.Services.AddInfrastructure(connectionString);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SubmitInquiry>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddScoped<UnitImportService>();
builder.Services.AddScoped<MasterplanService>();
builder.Services.AddScoped<InquiryInbox>();
builder.Services.AddScoped<TeamService>();
builder.Services.AddScoped<CrmService>();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "propselect";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromHours(12);
    o.SlidingExpiration = true;
    // This is an API: answer with a status code instead of redirecting to a sign-in page.
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddExceptionHandler<ErrorHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
// Vector drawings are text and shrink a lot, which matters on phones. Other responses may hold private data and are left alone.
builder.Services.AddResponseCompression(o => (o.EnableForHttps, o.MimeTypes) = (true, ["image/svg+xml"]));
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Counted per network address. Behind a proxy, forwarded headers must be configured first (Milestone 6).
    void Limit(string policy, string setting, int perMinute) => o.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue($"RateLimits:{setting}", perMinute),
            Window = TimeSpan.FromMinutes(1),
        }));
    Limit(PublicProjectEndpoints.InquiryRateLimit, "InquiriesPerMinute", 10);
    Limit(AccountEndpoints.AccountRateLimit, "AccountRequestsPerMinute", 20);
    // Reading a workbook or a large drawing uses a lot of memory, so only a few run at once and the rest wait.
    o.AddConcurrencyLimiter(WorkspaceEndpoints.ImportLimit, x => (x.PermitLimit, x.QueueLimit) = (2, 20));
});

var app = builder.Build();

app.UseResponseCompression();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapPublicProjects();
app.MapAccounts();
app.MapWorkspaces();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PropSelectDbContext>();
    await db.Database.MigrateAsync();
    await SampleProject.EnsureAsync(db, DateTime.UtcNow);
    if (app.Configuration["DemoOwner:Email"] is { Length: > 0 } email && app.Configuration["DemoOwner:Password"] is { Length: > 0 } password)
        await DemoOwner.EnsureAsync(db, scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(), email, password, DateTime.UtcNow);
}

app.Run();

public partial class Program;
