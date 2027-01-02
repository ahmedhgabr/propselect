using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PropSelect.Application.Inquiries;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Mail;

/// <summary>Emails the chosen members about a new request. The buyer's name, number and message stay out of the email service.</summary>
internal sealed class InquiryAlerts(PropSelectDbContext db, IMailer mailer, IMemoryCache recent, IConfiguration configuration, ILogger<InquiryAlerts> log) : IInquiryAlerts
{
    /// <summary>Requests can be sent by anyone, so a flood of them must not become a flood of emails.</summary>
    private const int MostPerHour = 30;

    private readonly string _site = (configuration["App:PublicUrl"] ?? "http://localhost:5173").TrimEnd('/');

    public async Task SendAsync(Inquiry inquiry, CancellationToken ct)
    {
        if (!mailer.Enabled) return;
        try
        {
            var members = await db.AcrossTenants<Membership>().AsNoTracking().Where(m => m.TenantId == inquiry.TenantId && m.InquiryAlerts).ToListAsync(ct);
            // Asked again here, so nobody hears about requests they may not open.
            var ids = members.Where(m => m.Role.Allows(Permission.HandleInquiries)).Select(m => m.UserId).ToList();
            if (ids.Count == 0) return;
            if (!UnderLimit(inquiry.TenantId))
            {
                log.LogWarning("More than {Most} request alerts in an hour for workspace {Tenant}. The rest are not emailed.", MostPerHour, inquiry.TenantId);
                return;
            }
            var emails = await db.Users.Where(u => ids.Contains(u.Id)).Select(u => u.Email!).ToListAsync(ct);
            var workspace = await db.Tenants.Where(t => t.Id == inquiry.TenantId).Select(t => t.Slug).SingleAsync(ct);
            var project = await db.AcrossTenants<Project>().Where(p => p.Id == inquiry.ProjectId).Select(p => p.Name).SingleAsync(ct);
            var building = await db.AcrossTenants<Building>().Where(b => b.Id == inquiry.BuildingId).Select(b => b.Code).SingleOrDefaultAsync(ct);
            var unit = await db.AcrossTenants<Unit>().Where(u => u.Id == inquiry.UnitId).Select(u => u.Number).SingleOrDefaultAsync(ct);

            string About(string name) => string.Join(" · ", new[] { name, building, unit }.Where(x => x is not null));
            var link = $"{_site}/w/{workspace}/inquiries?status=new";
            var (en, ar) = ($"A buyer sent a request about {About(project.En)}.", $"أرسل مشترٍ طلبًا عن {About(project.Ar)}.");
            const string noteEn = "You get this because your team chose you to be told about new requests.", noteAr = "تصلك هذه الرسالة لأن فريقك اختارك لتصلك تنبيهات الطلبات الجديدة.";
            static string H(string text) => WebUtility.HtmlEncode(text);
            var html = $"""
                <!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width"></head><body style="font-family:Arial,sans-serif;font-size:16px;line-height:1.6;color:#202826;padding:16px">
                <p style="font-size:18px;font-weight:bold">UnitScene</p>
                <p dir="rtl" lang="ar">{H(ar)}</p>
                <p dir="ltr" lang="en">{H(en)}</p>
                <p><a href="{H(link)}" style="display:inline-block;background:#4f6a61;color:#ffffff;padding:12px 20px;border-radius:4px;text-decoration:none">فتح الطلبات · Open requests</a></p>
                <p dir="rtl" lang="ar" style="color:#585e5c;font-size:14px">{noteAr}</p>
                <p dir="ltr" lang="en" style="color:#585e5c;font-size:14px">{noteEn}</p>
                </body></html>
                """;
            foreach (var email in emails)
                mailer.Queue(new("request alert", email, "طلب جديد · New request", $"{ar}\n{en}\n\n{link}\n\n{noteAr}\n{noteEn}\n", html));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The request itself is already saved, and the buyer must not be told that it failed.
            log.LogError(e, "Could not prepare request alerts.");
        }
    }

    private bool UnderLimit(Guid tenantId)
    {
        var count = recent.GetOrCreate((nameof(InquiryAlerts), tenantId), entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            return new Counter();
        })!;
        return Interlocked.Increment(ref count.Value) <= MostPerHour;
    }

    private sealed class Counter { public int Value; }
}
