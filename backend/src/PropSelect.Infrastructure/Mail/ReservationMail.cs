using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PropSelect.Application.Brokers;
using PropSelect.Domain.Brokers;
using PropSelect.Domain.Identity;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Mail;

/// <summary>Tells the sales team that a broker asks for a unit, and the broker what they decided. The broker's note stays out of the emails.</summary>
internal sealed class ReservationMail(PropSelectDbContext db, TeamMail mail, ILogger<ReservationMail> log) : IReservationMail
{
    public Task AskedAsync(ReservationAsk ask, CancellationToken ct) => TryAsync(async () =>
    {
        var members = await db.Memberships.AsNoTracking().Where(m => m.InquiryAlerts).ToListAsync(ct);
        var ids = members.Where(m => m.Role.Allows(Permission.ChangeOffers)).Select(m => m.UserId).ToList();
        if (ids.Count == 0) return;
        var emails = await db.Users.Where(u => ids.Contains(u.Id)).Select(u => u.Email!).ToListAsync(ct);
        var broker = await db.Users.Where(u => u.Id == ask.BrokerId).Select(u => u.FullName).SingleAsync(ct);
        var (en, ar, workspace) = await AboutAsync(ask, ct);
        foreach (var email in emails)
            mail.Queue("broker request", email, new("A broker asks for a unit", "وسيط يطلب حجز وحدة"), new($"{broker} asks you to reserve {en}.", $"يطلب {broker} حجز {ar}."),
                new("Open reservations", "فتح الحجوزات"), $"/w/{workspace}/reservations",
                new("You get this because your team chose you to be told about new requests.", "تصلك هذه الرسالة لأن فريقك اختارك لتصلك تنبيهات الطلبات الجديدة."));
    });

    public Task AnsweredAsync(ReservationAsk ask, DateOnly? endsOn, CancellationToken ct) => TryAsync(async () =>
    {
        var email = await db.Users.Where(u => u.Id == ask.BrokerId).Select(u => u.Email!).SingleAsync(ct);
        var (en, ar, workspace) = await AboutAsync(ask, ct);
        var day = endsOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        mail.Queue("broker answer", email, new("About the unit you asked for", "بخصوص الوحدة التي طلبتها"),
            day is null ? new($"The sales team did not reserve {en}.", $"لم يحجز فريق المبيعات {ar}.") : new($"{en} is reserved for you until {day}.", $"تم حجز {ar} لك حتى {day}."),
            new("Open your projects", "فتح مشروعاتك"), $"/w/{workspace}/broker",
            new("You get this because you asked for this unit.", "تصلك هذه الرسالة لأنك طلبت هذه الوحدة."));
    });

    private async Task<(string En, string Ar, string Workspace)> AboutAsync(ReservationAsk ask, CancellationToken ct)
    {
        var x = await (from u in db.Units where u.Id == ask.UnitId join b in db.Buildings on u.BuildingId equals b.Id join p in db.Projects on u.ProjectId equals p.Id
                       select new { u.Number, b.Code, p.Name }).SingleAsync(ct);
        return ($"{x.Name.En} · {x.Code} · {x.Number}", $"{x.Name.Ar} · {x.Code} · {x.Number}", await db.Tenants.Where(t => t.Id == ask.TenantId).Select(t => t.Slug).SingleAsync(ct));
    }

    private async Task TryAsync(Func<Task> work)
    {
        if (!mail.Enabled) return;
        try
        {
            await work();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogError(e, "Could not prepare an email about a broker's request.");
        }
    }
}
