using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using PropSelect.Api;
using PropSelect.Api.Endpoints;
using PropSelect.Application.Branding;
using PropSelect.Application.Brokers;
using PropSelect.Application.Crm;
using PropSelect.Application.Inquiries;
using PropSelect.Application.Imports;
using PropSelect.Application.Inventory;
using PropSelect.Application.Links;
using PropSelect.Application.Masterplans;
using PropSelect.Application.Privacy;
using PropSelect.Application.Projects;
using PropSelect.Application.Team;
using PropSelect.Infrastructure;
using PropSelect.Infrastructure.Identity;
using PropSelect.Infrastructure.Operations;
using PropSelect.Infrastructure.Persistence;
using PropSelect.Infrastructure.Persistence.Seed;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("PropSelect");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Set the connection string in the ConnectionStrings__PropSelect environment variable.");

if (args is ["migrate"])
{
    await Production.MigrateAsync(builder.Configuration);
    return;
}
if (!builder.Environment.IsDevelopment())
{
    Production.Demand(builder.Configuration);
    builder.Logging.ClearProviders().AddJsonConsole(o => o.UseUtcTimestamp = true);
}

builder.Services.AddInfrastructure(connectionString, builder.Configuration);
builder.Services.AddTrustedProxy(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SubmitInquiry>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<WebsiteService>();
builder.Services.AddScoped<ProjectPhotoService>();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddScoped<ReservationService>();
builder.Services.AddScoped<OverviewService>();
builder.Services.AddScoped<LinkService>();
builder.Services.AddScoped<BrokerAdminService>();
builder.Services.AddScoped<BrokerService>();
builder.Services.AddScoped<ZoneService>();
builder.Services.AddScoped<FloorPlanService>();
builder.Services.AddScoped<UnitImportService>();
builder.Services.AddScoped<MasterplanService>();
builder.Services.AddScoped<FloorLayoutService>();
builder.Services.AddScoped<BuildingCopyService>();
builder.Services.AddScoped<InquiryInbox>();
builder.Services.AddScoped<TeamService>();
builder.Services.AddScoped<CrmService>();
builder.Services.AddScoped<UnitFeedService>();
builder.Services.AddScoped<PriceChangeService>();
builder.Services.AddScoped<PrivacyService>();
builder.Services.AddScoped<BrandService>();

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
// Vector drawings and the list of all units are text and shrink a lot, which matters on phones. Other responses may hold private data and are left alone.
builder.Services.AddResponseCompression(o => (o.EnableForHttps, o.MimeTypes) = (true, ["image/svg+xml", PublicProjectEndpoints.UnitList]));
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    void Limit(string policy, string setting, int perMinute) => o.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Visitor(),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue($"RateLimits:{setting}", perMinute),
            Window = TimeSpan.FromMinutes(1),
        }));
    Limit(PublicProjectEndpoints.InquiryRateLimit, "InquiriesPerMinute", 10);
    Limit(AccountEndpoints.AccountRateLimit, "AccountRequestsPerMinute", 20);
    // Generous: many phones share one address on Egyptian mobile networks.
    Limit(PublicProjectEndpoints.ReadRateLimit, "PublicReadsPerMinute", 1200);
    // Reading a workbook or a large drawing uses a lot of memory, so only a few run at once and the rest wait.
    o.AddConcurrencyLimiter(WorkspaceEndpoints.ImportLimit, x => (x.PermitLimit, x.QueueLimit) = (2, 20));
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseResponseCompression();
app.UseOwnAddresses();
app.UseExceptionHandler();
app.UseStatusCodePages();
// The names of these files change with their content, so browsers may keep them.
app.UseStaticFiles(new StaticFileOptions
{
    // Fonts and character maps of the PDF reader. Other unknown types are still refused.
    ContentTypeProvider = new FileExtensionContentTypeProvider { Mappings = { [".bcmap"] = "application/octet-stream", [".pfb"] = "application/octet-stream" } },
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = c.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
});
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapPublicProjects();
app.MapAccounts();
app.MapWorkspaces();
app.MapUnitSource();
app.MapHealth();
app.MapAddressCheck();
app.MapWebApp();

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
