using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using PropSelect.Application.Team;
using PropSelect.Domain.Identity;

namespace PropSelect.Infrastructure.Mail;

/// <summary>The three emails about accounts. Secrets go after the #, which browsers never send to a server.</summary>
public sealed class AccountMail(IMailer mailer, IMemoryCache recent, IConfiguration configuration) : IInvitationMail
{
    // Never taken from the request, whose Host header anyone can forge.
    private readonly string _site = (configuration["App:PublicUrl"] ?? "http://localhost:5173").TrimEnd('/');

    public bool Enabled => mailer.Enabled;

    public void Confirm(string email, string token, string? language) => SendOnceAMinute("confirmation", email, language, $"/confirm#{token}",
        ("Confirm your email for UnitScene", "Confirm that this is your email address to start using UnitScene.", "Confirm email", "The link works for 2 hours."),
        ("تأكيد بريدك في UnitScene", "أكّد أن هذا بريدك لتبدأ استخدام UnitScene.", "تأكيد البريد", "يعمل الرابط لمدة ساعتين."));

    public void Reset(string email, string token, string? language) => SendOnceAMinute("password", email, language, $"/reset#{token}",
        ("Choose a new UnitScene password", "Someone asked for a new password for this email address.", "Choose a new password", "The link works once, for 2 hours."),
        ("كلمة مرور جديدة في UnitScene", "طلب شخص كلمة مرور جديدة لهذا البريد.", "اختيار كلمة مرور جديدة", "يعمل الرابط مرة واحدة خلال ساعتين."));

    public void Invite(string email, string workspaceName, string token, string? language)
    {
        // Strangers choose this name, so it must not be able to carry a message or a link of its own.
        var name = new string([.. workspaceName.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '&')]).Trim();
        name = name.Length > 60 ? name[..60] : name;
        Send("invitation", email, language, $"/join#{token}",
            ("Invitation to a UnitScene workspace", $"You have been invited to join the workspace “{name}”.", "Open invitation", $"The link works once, for {Invitation.Lifetime.Days} days."),
            ("دعوة إلى مساحة عمل في UnitScene", $"تمت دعوتك للانضمام إلى مساحة العمل «{name}».", "فتح الدعوة", $"يعمل الرابط مرة واحدة خلال {Invitation.Lifetime.Days} أيام."));
    }

    private void SendOnceAMinute(string kind, string email, string? language, string path, (string, string, string, string) en, (string, string, string, string) ar)
    {
        // Stops anyone from filling another person's inbox.
        var key = (kind, email.ToUpperInvariant());
        if (recent.TryGetValue(key, out _)) return;
        recent.Set(key, true, TimeSpan.FromMinutes(1));
        Send(kind, email, language, path, en, ar);
    }

    private void Send(string kind, string email, string? language, string path,
        (string Subject, string Text, string Button, string Note) en, (string Subject, string Text, string Button, string Note) ar)
    {
        var (t, dir, ignore) = language == "ar" ? (ar, "rtl", "إذا لم تتوقع هذه الرسالة فتجاهلها.") : (en, "ltr", "If you did not expect this email, ignore it.");
        var link = _site + path;
        static string H(string text) => WebUtility.HtmlEncode(text);
        mailer.Queue(new(kind, email, t.Subject, $"{t.Text}\n\n{link}\n\n{t.Note} {ignore}\n",
            $"""
            <!doctype html><html lang="{(dir == "rtl" ? "ar" : "en")}" dir="{dir}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width"></head><body style="font-family:Arial,sans-serif;font-size:16px;line-height:1.6;color:#202826;padding:16px">
            <p dir="ltr" style="font-size:18px;font-weight:bold">UnitScene</p>
            <p>{H(t.Text)}</p>
            <p><a href="{H(link)}" style="display:inline-block;background:#4f6a61;color:#ffffff;padding:12px 20px;border-radius:4px;text-decoration:none">{H(t.Button)}</a></p>
            <p style="color:#585e5c;font-size:14px">{H(t.Note)} {H(ignore)}</p>
            </body></html>
            """));
    }
}
