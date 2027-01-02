using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using PropSelect.Application.Branding;
using PropSelect.Application.Brokers;
using PropSelect.Application.Common;
using PropSelect.Application.Crm;
using PropSelect.Application.Imports;
using PropSelect.Application.Inquiries;
using PropSelect.Application.Inventory;
using PropSelect.Application.Links;
using PropSelect.Application.Masterplans;
using PropSelect.Application.Privacy;
using PropSelect.Application.Projects;
using PropSelect.Application.Team;
using PropSelect.Domain.Brokers;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Infrastructure.Identity;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace PropSelect.Api.Endpoints;

public sealed record StatusInput(InquiryStatus Status);
public sealed record TokenInput(string? Token);
public sealed record AccessInput(MemberRole Role, ImportAccess? ImportAccess, bool? InquiryAlerts);
public sealed record DraftInput(int Version);
public sealed record FloorShapesInput(string? RowVersion, IReadOnlyList<FloorShape>? Shapes);
public sealed record FloorVisibleInput(string? RowVersion, bool Visible);
public sealed record BuildingCopyInput(IReadOnlyList<BuildingCopy>? Buildings, bool Visible);
public sealed record FloorCopyInput(string? RowVersion, IReadOnlyList<FloorCopy>? Floors, bool Visible);
public sealed record RoomsInput(IReadOnlyList<RoomInput>? Rooms);
public sealed record ShapesInput(string? RowVersion, IReadOnlyList<PlanShape>? Shapes, IReadOnlyList<PlanBorder>? Borders);
public sealed record DraftVersion(string? RowVersion);
public sealed record PhotoOrder(IReadOnlyList<Guid>? Ids);
public sealed record CreatedId(Guid Id);
public sealed record CountView(int Count);
public sealed record InvitationToken(string? Token);

/// <summary>Signed-in API. Permissions are checked in the use cases, not here.</summary>
public static class WorkspaceEndpoints
{
    public const string ImportLimit = "imports";
    private const int MaxImportBytes = 5_000_000, MaxDrawingBytes = 20_000_000;

    public static void MapWorkspaces(this IEndpointRouteBuilder app)
    {
        var w = app.MapGroup("/api/v1/workspaces/{workspace}").WithTags("Workspace")
            .RequireAuthorization().AddEndpointFilter<BrowserRequestFilter>().AddEndpointFilter<WorkspaceFilter>();

        w.MapGet("/projects", (ProjectService s, CancellationToken ct) => s.ListAsync(ct));
        w.MapPost("/projects", async (ProjectInput input, ProjectService s, CancellationToken ct) => new CreatedId(await s.CreateAsync(input, ct)));
        w.MapGet("/projects/{id:guid}", (Guid id, ProjectService s, CancellationToken ct) => s.GetAsync(id, ct));
        w.MapPut("/projects/{id:guid}", (Guid id, ProjectInput input, ProjectService s, CancellationToken ct) => s.UpdateAsync(id, input, ct));
        w.MapPost("/projects/{id:guid}/publish", (Guid id, ProjectService s, CancellationToken ct) => s.SetPublishedAsync(id, true, ct));
        w.MapGet("/projects/{id:guid}/website", (Guid id, WebsiteService s, CancellationToken ct) => s.GetAsync(id, ct));
        w.MapPut("/projects/{id:guid}/website", (Guid id, WebsiteInput input, WebsiteService s, CancellationToken ct) => s.SaveAsync(id, input, ct));
        w.MapPost("/projects/{id:guid}/website/check", (Guid id, WebsiteService s, CancellationToken ct) => s.CheckDomainAsync(id, ct)).RequireRateLimiting(AccountEndpoints.AccountRateLimit);
        w.MapPost("/projects/{id:guid}/preview-link", (Guid id, WebsiteService s, CancellationToken ct) => s.OpenPreviewAsync(id, true, ct));
        w.MapDelete("/projects/{id:guid}/preview-link", (Guid id, WebsiteService s, CancellationToken ct) => s.OpenPreviewAsync(id, false, ct));
        w.MapPost("/projects/{id:guid}/unpublish", (Guid id, ProjectService s, CancellationToken ct) => s.SetPublishedAsync(id, false, ct));
        w.MapPost("/projects/{id:guid}/payment-plans", (Guid id, PaymentPlanInput input, ProjectService s, CancellationToken ct) => s.AddPaymentPlanAsync(id, input, ct));
        w.MapDelete("/payment-plans/{id:guid}", (Guid id, ProjectService s, CancellationToken ct) => s.DeletePaymentPlanAsync(id, ct));

        w.MapPost("/projects/{id:guid}/buildings", async (Guid id, BuildingInput input, InventoryService s, CancellationToken ct) => new CreatedId(await s.CreateBuildingAsync(id, input, ct)));
        w.MapPut("/projects/{id:guid}/location", (Guid id, LocationInput input, ProjectService s, CancellationToken ct) => s.LocateAsync(id, input, ct));
        w.MapPut("/projects/{id:guid}/zones", (Guid id, ZoneBuildings input, ZoneService s, CancellationToken ct) => s.AssignAsync(id, input, ct));
        w.MapPost("/projects/{id:guid}/zones/rename", (Guid id, ZoneRename input, ZoneService s, CancellationToken ct) => s.RenameAsync(id, input, ct));
        w.MapGet("/buildings/{id:guid}", (Guid id, InventoryService s, CancellationToken ct) => s.GetBuildingAsync(id, ct));
        w.MapPut("/buildings/{id:guid}", (Guid id, BuildingInput input, InventoryService s, CancellationToken ct) => s.UpdateBuildingAsync(id, input, ct));
        w.MapDelete("/buildings/{id:guid}", (Guid id, InventoryService s, CancellationToken ct) => s.DeleteBuildingAsync(id, ct));

        w.MapGet("/projects/{id:guid}/units-template.xlsx", async (Guid id, string? lang, UnitImportService s, CancellationToken ct) =>
        {
            var file = await s.TemplateAsync(id, lang == "ar", ct);
            return Results.File(file.Content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.FileName);
        });
        w.MapGet("/projects/{id:guid}/units.xlsx", async (Guid id, string? lang, UnitImportService s, CancellationToken ct) =>
        {
            var file = await s.ExportAsync(id, lang == "ar", ct);
            return Results.File(file.Content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.FileName);
        });
        // BrowserRequestFilter already blocks forged requests, so the form needs no antiforgery token.
        var import = w.MapGroup("/projects/{id:guid}/import").DisableAntiforgery().RequireRateLimiting(ImportLimit)
            .WithMetadata(new RequestSizeLimitAttribute(MaxImportBytes + 100_000));
        import.MapPost("/preview", async (Guid id, IFormFile file, UnitImportService s, CancellationToken ct) =>
        {
            await using var stream = Open(file, MaxImportBytes);
            return await s.PreviewAsync(id, stream, ct);
        });
        import.MapPost("/", async (Guid id, IFormFile file, [FromForm] string? token, UnitImportService s, CancellationToken ct) =>
        {
            await using var stream = Open(file, MaxImportBytes);
            return await s.ImportAsync(id, stream, file.FileName, token, ct);
        });
        import.MapPost("/headings", async (Guid id, IFormFile file, UnitImportService s, CancellationToken ct) =>
        {
            await using var stream = Open(file, MaxImportBytes);
            return await s.ReadHeadingsAsync(id, stream, ct);
        });
        import.MapPut("/headings", (Guid id, HeadingsInput input, UnitImportService s, CancellationToken ct) => s.MatchHeadingsAsync(id, input, ct));
        import.MapPost("/missing", (Guid id, CreateMissingInput input, UnitImportService s, CancellationToken ct) => s.CreateMissingAsync(id, input, ct));

        var plan = w.MapGroup("/projects/{id:guid}/masterplan");
        plan.MapGet("/", (Guid id, MasterplanService s, CancellationToken ct) => s.GetAsync(id, ct));
        plan.MapGet("/files/{fileId:guid}", async (Guid id, Guid fileId, MasterplanService s, CancellationToken ct) => new DrawingResult(await s.GetFileAsync(id, fileId, ct), isPublic: false));
        plan.MapGet("/files/{fileId:guid}/small", async (Guid id, Guid fileId, MasterplanService s, CancellationToken ct) => new DrawingResult(await s.GetThumbnailAsync(id, fileId, ct), isPublic: false));
        plan.MapPost("/upload", async (Guid id, IFormFile file, [FromForm] string? rowVersion, MasterplanService s, CancellationToken ct) =>
            await s.UploadAsync(id, await ReadDrawingAsync(file, ct), rowVersion, ct)).DisableAntiforgery().RequireRateLimiting(ImportLimit).WithMetadata(new RequestSizeLimitAttribute(MaxDrawingBytes + 100_000));
        plan.MapPost("/draft", (Guid id, DraftInput input, MasterplanService s, CancellationToken ct) => s.StartDraftAsync(id, input.Version, ct));
        plan.MapPut("/draft", (Guid id, ShapesInput input, MasterplanService s, CancellationToken ct) => s.SaveShapesAsync(id, input.RowVersion, input.Shapes, input.Borders, ct));
        plan.MapPost("/draft/publish", (Guid id, DraftVersion input, MasterplanService s, CancellationToken ct) => s.PublishAsync(id, input.RowVersion, ct));
        plan.MapPost("/draft/discard", (Guid id, DraftVersion input, MasterplanService s, CancellationToken ct) => s.DiscardAsync(id, input.RowVersion, ct));

        var photos = w.MapGroup("/projects/{id:guid}/photos");
        photos.MapGet("/{fileId:guid}", async (Guid id, Guid fileId, ProjectPhotoService s, CancellationToken ct) => new DrawingResult(await s.GetFileAsync(id, fileId, ct), isPublic: false));
        photos.MapPost("/", async (Guid id, IFormFile file, [FromForm] string details, ProjectPhotoService s, IOptions<JsonOptions> json, CancellationToken ct) =>
                await s.AddAsync(id, await ReadDrawingAsync(file, ct), Details(details, json.Value), ct))
            .DisableAntiforgery().RequireRateLimiting(ImportLimit).WithMetadata(new RequestSizeLimitAttribute(MaxDrawingBytes + 100_000));
        photos.MapPut("/order", (Guid id, PhotoOrder input, ProjectPhotoService s, CancellationToken ct) => s.ReorderAsync(id, input.Ids, ct));
        photos.MapPut("/{photoId:guid}", (Guid id, Guid photoId, PhotoInput input, ProjectPhotoService s, CancellationToken ct) => s.DescribeAsync(id, photoId, input, ct));
        w.MapPost("/projects/{id:guid}/spots", async (Guid id, SpotInput input, ProjectPhotoService s, CancellationToken ct) => new CreatedId(await s.AddSpotAsync(id, input, ct)));
        w.MapPut("/spots/{id:guid}", (Guid id, SpotInput input, ProjectPhotoService s, CancellationToken ct) => s.ChangeSpotAsync(id, input, ct));
        w.MapDelete("/spots/{id:guid}", (Guid id, ProjectPhotoService s, CancellationToken ct) => s.DeleteSpotAsync(id, ct));
        photos.MapDelete("/{photoId:guid}", (Guid id, Guid photoId, ProjectPhotoService s, CancellationToken ct) => s.DeleteAsync(id, photoId, ct));

        var floors = w.MapGroup("/buildings/{id:guid}/floor-drawings");
        floors.MapGet("/", (Guid id, FloorLayoutService s, CancellationToken ct) => s.ListAsync(id, ct));
        floors.MapGet("/files/{fileId:guid}", async (Guid id, Guid fileId, FloorLayoutService s, CancellationToken ct) => new DrawingResult(await s.GetFileAsync(id, fileId, ct), isPublic: false));
        floors.MapPost("/{floor:int}/upload", async (Guid id, int floor, IFormFile file, [FromForm] string? rowVersion, FloorLayoutService s, CancellationToken ct) =>
            await s.UploadAsync(id, floor, await ReadDrawingAsync(file, ct), rowVersion, ct)).DisableAntiforgery().RequireRateLimiting(ImportLimit).WithMetadata(new RequestSizeLimitAttribute(MaxDrawingBytes + 100_000));
        floors.MapPut("/{floor:int}/shapes", (Guid id, int floor, FloorShapesInput input, FloorLayoutService s, CancellationToken ct) => s.SaveShapesAsync(id, floor, input.RowVersion, input.Shapes, ct));
        floors.MapPut("/{floor:int}/visible", (Guid id, int floor, FloorVisibleInput input, FloorLayoutService s, CancellationToken ct) => s.ShowAsync(id, floor, input.RowVersion, input.Visible, ct));
        floors.MapPost("/{floor:int}/copy", (Guid id, int floor, FloorCopyInput input, FloorLayoutService s, CancellationToken ct) => s.CopyAsync(id, floor, input.RowVersion, input.Floors, input.Visible, ct));
        floors.MapGet("/buildings", (Guid id, BuildingCopyService s, CancellationToken ct) => s.ListAsync(id, ct));
        floors.MapPost("/buildings", (Guid id, BuildingCopyInput input, BuildingCopyService s, CancellationToken ct) => s.CopyAsync(id, input.Buildings, input.Visible, ct));
        floors.MapPost("/{floor:int}/remove", (Guid id, int floor, DraftVersion input, FloorLayoutService s, CancellationToken ct) => s.RemoveAsync(id, floor, input.RowVersion, ct));

        w.MapGet("/projects/{id:guid}/unit-types", (Guid id, InventoryService s, CancellationToken ct) => s.ListUnitTypesAsync(id, ct));
        w.MapPost("/projects/{id:guid}/unit-types", async (Guid id, UnitTypeInput input, InventoryService s, CancellationToken ct) => new CreatedId(await s.CreateUnitTypeAsync(id, input, ct)));
        w.MapPut("/unit-types/{id:guid}", (Guid id, UnitTypeInput input, InventoryService s, CancellationToken ct) => s.UpdateUnitTypeAsync(id, input, ct));
        w.MapPut("/unit-types/{id:guid}/rooms", (Guid id, RoomsInput input, InventoryService s, CancellationToken ct) => s.SetRoomsAsync(id, input.Rooms, ct));
        w.MapDelete("/unit-types/{id:guid}", (Guid id, InventoryService s, CancellationToken ct) => s.DeleteUnitTypeAsync(id, ct));
        w.MapGet("/unit-types/{id:guid}/floor-plan/{fileId:guid}", async (Guid id, Guid fileId, FloorPlanService s, CancellationToken ct) => new DrawingResult(await s.GetFileAsync(id, fileId, ct), isPublic: false));
        w.MapPost("/unit-types/{id:guid}/floor-plan", async (Guid id, IFormFile file, FloorPlanService s, CancellationToken ct) => await s.UploadAsync(id, await ReadDrawingAsync(file, ct), ct))
            .DisableAntiforgery().RequireRateLimiting(ImportLimit).WithMetadata(new RequestSizeLimitAttribute(MaxDrawingBytes + 100_000));
        w.MapDelete("/unit-types/{id:guid}/floor-plan", (Guid id, FloorPlanService s, CancellationToken ct) => s.RemoveAsync(id, ct));

        w.MapPost("/buildings/{id:guid}/units", async (Guid id, UnitInput input, InventoryService s, CancellationToken ct) => new CreatedId(await s.CreateUnitAsync(id, input, ct)));
        w.MapPut("/units/{id:guid}", (Guid id, UnitInput input, InventoryService s, CancellationToken ct) => s.UpdateUnitAsync(id, input, ct));
        w.MapPut("/units/{id:guid}/offer", (Guid id, OfferInput input, InventoryService s, CancellationToken ct) => s.ChangeOfferAsync(id, input, ct));
        w.MapPut("/units/{id:guid}/reservation", (Guid id, ReservationInput input, ReservationService s, CancellationToken ct) => s.SetAsync(id, input, ct));
        w.MapPost("/units/{id:guid}/release", (Guid id, ReleaseInput input, ReservationService s, CancellationToken ct) => s.ReleaseAsync(id, input.Version, ct));
        w.MapGet("/overview", (OverviewService s, CancellationToken ct) => s.GetAsync(ct));
        w.MapGet("/reservations", (ReservationService s, CancellationToken ct) => s.ListAsync(ct));
        w.MapPost("/reservations/asks/{id:guid}/decline", (Guid id, ReservationService s, CancellationToken ct) => s.DeclineAsync(id, ct));
        w.MapGet("/reservations/people", (ReservationService s, CancellationToken ct) => s.PeopleAsync(ct));
        w.MapGet("/reservations/ending-count", async (ReservationService s, CancellationToken ct) => new CountView(await s.CountEndingAsync(ct)));
        w.MapDelete("/units/{id:guid}", (Guid id, InventoryService s, CancellationToken ct) => s.DeleteUnitAsync(id, ct));

        w.MapGet("/projects/{id:guid}/links", (Guid id, LinkService s, CancellationToken ct) => s.ListAsync(id, ct));
        w.MapPost("/projects/{id:guid}/links", async (Guid id, LinkInput input, LinkService s, CancellationToken ct) => new CreatedId(await s.CreateAsync(id, input, ct)));
        w.MapPut("/links/{id:guid}", (Guid id, LinkInput input, LinkService s, CancellationToken ct) => s.ChangeAsync(id, input, ct));
        w.MapDelete("/links/{id:guid}", (Guid id, LinkService s, CancellationToken ct) => s.DeleteAsync(id, ct));

        w.MapGet("/inquiries", (string? status, bool? released, Guid? unit, bool? mine, bool? due, string? find, int? page, InquiryInbox s, CancellationToken ct) =>
            s.ListAsync(new(Status<InquiryStatus>(status), released ?? false, unit, mine ?? false, due ?? false, find), page ?? 1, ct));
        w.MapGet("/inquiries/people", (InquiryInbox s, CancellationToken ct) => s.PeopleAsync(ct));
        w.MapPut("/inquiries/{id:guid}/follow-up", (Guid id, FollowUpInput input, InquiryInbox s, CancellationToken ct) => s.FollowUpAsync(id, input, ct));
        w.MapGet("/inquiries/new-count", (InquiryInbox s, CancellationToken ct) => s.CountNewAsync(ct));
        w.MapPut("/inquiries/{id:guid}/status", (Guid id, StatusInput input, InquiryInbox s, CancellationToken ct) => s.ChangeStatusAsync(id, input.Status, ct));

        w.MapDelete("/inquiries/{id:guid}", (Guid id, InquiryInbox s, CancellationToken ct) => s.DeleteAsync(id, ct));

        w.MapGet("/privacy", (PrivacyService s, CancellationToken ct) => s.GetAsync(ct));
        w.MapPut("/privacy", (PrivacyInput input, PrivacyService s, CancellationToken ct) => s.ChangeAsync(input, ct));

        var brand = w.MapGroup("/brand");
        brand.MapGet("/", (BrandService s, CancellationToken ct) => s.GetAsync(ct));
        brand.MapPut("/", (ColorInput input, BrandService s, CancellationToken ct) => s.SetColorAsync(input.Color, ct));
        brand.MapGet("/logo/{fileId:guid}", async (Guid fileId, BrandService s, CancellationToken ct) => new DrawingResult(await s.GetLogoAsync(fileId, ct), isPublic: false));
        brand.MapPost("/logo", async (IFormFile file, BrandService s, CancellationToken ct) => await s.SetLogoAsync(await ReadDrawingAsync(file, ct), ct))
            .DisableAntiforgery().RequireRateLimiting(ImportLimit).WithMetadata(new RequestSizeLimitAttribute(MaxDrawingBytes + 100_000));
        brand.MapDelete("/logo", (BrandService s, CancellationToken ct) => s.RemoveLogoAsync(ct));

        var odoo = w.MapGroup("/integrations/odoo");
        odoo.MapGet("/", (CrmService s, CancellationToken ct) => s.GetAsync(ct));
        odoo.MapDelete("/", (CrmService s, CancellationToken ct) => s.DisconnectAsync(ct));
        odoo.MapGet("/deliveries", (string? status, int? page, CrmService s, CancellationToken ct) => s.ListDeliveriesAsync(Status<CrmDeliveryStatus>(status), page ?? 1, ct));
        odoo.MapPost("/deliveries/retry", (CrmService s, CancellationToken ct) => s.RetryAsync(null, ct));
        odoo.MapPost("/deliveries/{id:guid}/retry", (Guid id, CrmService s, CancellationToken ct) => s.RetryAsync(id, ct));
        // These make our server call an address someone typed in, so they are limited like sign-in attempts.
        var calls = odoo.MapGroup("").RequireRateLimiting(AccountEndpoints.AccountRateLimit);
        calls.MapPut("/", (CrmConnectInput input, CrmService s, CancellationToken ct) => s.ConnectAsync(input, ct));
        calls.MapPost("/check", (CrmService s, CancellationToken ct) => s.CheckAsync(ct));
        calls.MapGet("/teams", (CrmService s, CancellationToken ct) => s.ListTeamsAsync(ct));
        calls.MapPut("/settings", (CrmSettingsInput input, CrmService s, CancellationToken ct) => s.ChangeSettingsAsync(input, ct));

        odoo.MapGet("/models", (UnitFeedService s, CancellationToken ct) => s.ListModelsAsync(ct)).RequireRateLimiting(ImportLimit);
        odoo.MapGet("/models/{model}/fields", (string model, UnitFeedService s, CancellationToken ct) => s.ListFieldsAsync(model, ct)).RequireRateLimiting(ImportLimit);
        odoo.MapGet("/models/{model}/fields/{field}/values", (string model, string field, UnitFeedService s, CancellationToken ct) => s.ListValuesAsync(model, field, ct)).RequireRateLimiting(ImportLimit);
        var feed = w.MapGroup("/projects/{id:guid}/unit-source");
        feed.MapGet("/", (Guid id, UnitFeedService s, CancellationToken ct) => s.GetAsync(id, ct));
        feed.MapPut("/odoo", (Guid id, FeedInput input, UnitFeedService s, CancellationToken ct) => s.SaveAsync(id, input, ct));
        feed.MapPut("/sheet", (Guid id, SheetInput input, UnitFeedService s, CancellationToken ct) => s.SaveSheetAsync(id, input, ct));
        feed.MapPost("/sheet/headings", (Guid id, UnitFeedService s, CancellationToken ct) => s.ReadHeadingsAsync(id, ct)).RequireRateLimiting(ImportLimit);
        feed.MapPut("/system", (Guid id, SystemInput input, UnitFeedService s, CancellationToken ct) => s.SaveSystemAsync(id, input, ct));
        feed.MapDelete("/", (Guid id, UnitFeedService s, CancellationToken ct) => s.DeleteAsync(id, ct));
        feed.MapPut("/run", (Guid id, FeedRunInput input, UnitFeedService s, CancellationToken ct) => s.RunAsync(id, input, ct));
        feed.MapPost("/preview", (Guid id, UnitFeedService s, CancellationToken ct) => s.PreviewAsync(id, ct)).RequireRateLimiting(ImportLimit);
        feed.MapPost("/import", (Guid id, TokenInput input, UnitFeedService s, CancellationToken ct) => s.ImportAsync(id, input.Token, ct)).RequireRateLimiting(ImportLimit);

        var prices = w.MapGroup("/projects/{id:guid}/price-changes");
        prices.MapGet("/", (Guid id, PriceChangeService s, CancellationToken ct) => s.ListAsync(id, ct));
        prices.MapPost("/preview", (Guid id, PriceChangeInput input, PriceChangeService s, CancellationToken ct) => s.PreviewAsync(id, input, ct));
        prices.MapPost("/", (Guid id, PriceChangeInput input, PriceChangeService s, CancellationToken ct) => s.ApplyAsync(id, input, ct));
        w.MapDelete("/price-changes/{id:guid}", (Guid id, PriceChangeService s, CancellationToken ct) => s.CancelAsync(id, ct));

        w.MapGet("/team", (TeamService s, CancellationToken ct) => s.GetAsync(ct));
        w.MapPost("/team/invitations", async (InvitationInput input, TeamService s, CancellationToken ct) => new InvitationToken(await s.InviteAsync(input, ct)))
            .RequireRateLimiting(AccountEndpoints.AccountRateLimit); // Each one sends an email.
        w.MapDelete("/team/invitations/{id:guid}", (Guid id, TeamService s, CancellationToken ct) => s.RevokeInvitationAsync(id, ct));
        w.MapPut("/team/members/{id:guid}/access", (Guid id, AccessInput input, TeamService s, CancellationToken ct) => s.ChangeAccessAsync(id, input.Role, input.ImportAccess, input.InquiryAlerts, ct));
        w.MapDelete("/team/members/{id:guid}", (Guid id, TeamService s, CancellationToken ct) => s.RemoveAsync(id, ct));
        var brokers = w.MapGroup("/brokers");
        brokers.MapGet("/", (BrokerAdminService s, CancellationToken ct) => s.GetAsync(ct));
        brokers.MapPost("/invitations", async (BrokerInvitationInput input, BrokerAdminService s, CancellationToken ct) => new InvitationToken(await s.InviteAsync(input, ct)))
            .RequireRateLimiting(AccountEndpoints.AccountRateLimit);
        brokers.MapDelete("/{id:guid}", (Guid id, BrokerAdminService s, CancellationToken ct) => s.RemoveAsync(id, ct));
        brokers.MapPut("/{id:guid}/whatsapp", (Guid id, WhatsAppInput input, BrokerAdminService s, CancellationToken ct) => s.SetWhatsAppAsync(id, input.WhatsApp, ct));
        brokers.MapPut("/{id:guid}/projects/{projectId:guid}", (Guid id, Guid projectId, BrokerSwitches input, BrokerAdminService s, CancellationToken ct) => s.SetAccessAsync(id, projectId, input, ct));
        brokers.MapDelete("/{id:guid}/projects/{projectId:guid}", (Guid id, Guid projectId, BrokerAdminService s, CancellationToken ct) => s.CloseProjectAsync(id, projectId, ct));

        // The broker's own pages. Everything above refuses them.
        var own = w.MapGroup("/broker");
        own.MapGet("/", (BrokerService s, CancellationToken ct) => s.GetAsync(ct));
        own.MapPut("/whatsapp", (WhatsAppInput input, BrokerService s, CancellationToken ct) => s.SetWhatsAppAsync(input.WhatsApp, ct));
        own.MapGet("/projects/{id:guid}", (Guid id, BrokerService s, CancellationToken ct) => s.GetProjectAsync(id, ct));
        own.MapGet("/projects/{id:guid}/plan/{fileId:guid}", async (Guid id, Guid fileId, BrokerService s, CancellationToken ct) => new DrawingResult(await s.GetPlanFileAsync(id, fileId, ct), isPublic: false));
        own.MapGet("/buyers", (int? page, BrokerService s, CancellationToken ct) => s.GetBuyersAsync(page ?? 1, ct));
        own.MapPost("/units/{id:guid}/ask", (Guid id, AskInput input, BrokerService s, CancellationToken ct) => s.AskAsync(id, input.Note, ct));
        own.MapDelete("/asks/{id:guid}", (Guid id, BrokerService s, CancellationToken ct) => s.WithdrawAsync(id, ct));

        w.MapGet("/activity", (int? page, TeamService s, CancellationToken ct) => s.GetActivityAsync(page ?? 1, ct));
    }

    /// <summary>Query values are matched exactly by default, but the API writes statuses in lower case.</summary>
    private static T? Status<T>(string? value) where T : struct, Enum =>
        value is null ? null
        : Enum.TryParse<T>(value, ignoreCase: true, out var status) && Enum.IsDefined(status) ? status
        : throw new InvalidInputException("status", "invalid");

    /// <summary>Sent beside the file, in the same form as when a photo's details are changed later.</summary>
    private static PhotoInput Details(string json, JsonOptions options)
    {
        try
        {
            return JsonSerializer.Deserialize<PhotoInput>(json, options.SerializerOptions) ?? throw new InvalidInputException("details", "invalid");
        }
        catch (JsonException)
        {
            throw new InvalidInputException("details", "invalid");
        }
    }

    private static async Task<byte[]> ReadDrawingAsync(IFormFile file, CancellationToken ct)
    {
        await using var stream = Open(file, MaxDrawingBytes);
        var content = new byte[file.Length];
        await stream.ReadExactlyAsync(content, ct);
        return content;
    }

    private static Stream Open(IFormFile file, int maxBytes) =>
        file.Length <= maxBytes ? file.OpenReadStream() : throw new InvalidInputException("file", "tooLarge");

    /// <summary>Checks membership in the database on every request. Outsiders get the same 404 as for a missing workspace.</summary>
    private sealed class WorkspaceFilter : IEndpointFilter
    {
        public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
        {
            var http = context.HttpContext;
            var accounts = http.RequestServices.GetRequiredService<AccountService>();
            var tenant = http.RequestServices.GetRequiredService<TenantContext>();
            var slug = (string)http.GetRouteValue("workspace")!;
            return await accounts.EnterWorkspaceAsync(tenant, slug, http.User.Id(), http.RequestAborted)
                ? await next(context)
                : Results.Problem(statusCode: 404);
        }
    }
}
