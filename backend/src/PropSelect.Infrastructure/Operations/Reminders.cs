using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PropSelect.Application.Common;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;
using PropSelect.Infrastructure.Mail;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Operations;

/// <summary>Emails a salesperson the day before a unit they hold runs out. The unit stays reserved: what happens next is their decision.</summary>
public sealed class Reminders(IServiceScopeFactory scopes, TeamMail mail, TimeProvider clock, ILogger<Reminders> log) : BackgroundService
{
    private const int FirstHour = 9; // In Cairo, so nobody's phone rings at midnight.

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!mail.Enabled) return;
        await Task.Delay(TimeSpan.FromMinutes(1), ct); // Let a starting server settle.
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
        do
        {
            try
            {
                if (CairoTime.Of(clock.GetUtcNow().UtcDateTime).Hour >= FirstHour) await SendAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Could not send reservation reminders. Trying again in half an hour.");
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }

    public async Task SendAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PropSelectDbContext>();
        var tomorrow = clock.Today().AddDays(1);
        var due = await (
            from r in db.AcrossTenants<Reservation>()
            where r.EndsOn <= tomorrow && (r.RemindedFor == null || r.RemindedFor != r.EndsOn)
            join m in db.AcrossTenants<Membership>() on new { r.TenantId, UserId = r.HolderId } equals new { m.TenantId, m.UserId } // Only while they are in the team.
            join t in db.Tenants on r.TenantId equals t.Id
            where t.IsActive
            join a in db.Users on r.HolderId equals a.Id
            join u in db.AcrossTenants<Unit>() on r.UnitId equals u.Id
            join b in db.AcrossTenants<Building>() on u.BuildingId equals b.Id
            join p in db.AcrossTenants<Project>() on r.ProjectId equals p.Id
            select new { r.Id, r.EndsOn, m.Role, a.Email, Workspace = t.Slug, p.Name, b.Code, u.Number }).AsNoTracking().ToListAsync(ct);
        foreach (var r in due.Where(r => r.Role.Allows(Permission.ChangeOffers)))
        {
            // Marked first, and by one server only. A lost email is better than one every half hour.
            if (await db.AcrossTenants<Reservation>().Where(x => x.Id == r.Id && x.EndsOn == r.EndsOn && (x.RemindedFor == null || x.RemindedFor != r.EndsOn))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RemindedFor, r.EndsOn), ct) == 0) continue;
            string About(string project) => $"{project} · {r.Code} · {r.Number}";
            var day = r.EndsOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            mail.Queue("reservation reminder", r.Email!, new("A reservation is ending", "حجز على وشك الانتهاء"),
                new($"Your reservation of {About(r.Name.En)} ends on {day}. Extend it or release the unit.", $"ينتهي حجزك للوحدة {About(r.Name.Ar)} في {day}. مدّد الحجز أو أتح الوحدة."),
                new("Open reservations", "فتح الحجوزات"), $"/w/{r.Workspace}/reservations",
                new("You get this because you hold this unit. It stays reserved until someone releases it.", "تصلك هذه الرسالة لأن الوحدة محجوزة باسمك. تبقى محجوزة حتى يتيحها أحد."));
        }
    }
}
