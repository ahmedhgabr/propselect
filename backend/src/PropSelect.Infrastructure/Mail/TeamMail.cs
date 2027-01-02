using System.Net;
using Microsoft.Extensions.Configuration;

namespace PropSelect.Infrastructure.Mail;

/// <summary>The same words in both languages.</summary>
public sealed record TwoWords(string En, string Ar);

/// <summary>Emails to members of a team, in both languages because we don't know which one each of them reads.</summary>
public sealed class TeamMail(IMailer mailer, IConfiguration configuration)
{
    private readonly string _site = (configuration["App:PublicUrl"] ?? "http://localhost:5173").TrimEnd('/');

    public bool Enabled => mailer.Enabled;

    /// <param name="path">Of the page that the button opens.</param>
    /// <param name="note">Why this person gets the email.</param>
    public void Queue(string kind, string email, TwoWords subject, TwoWords text, TwoWords button, string path, TwoWords note)
    {
        var link = _site + path;
        static string H(string value) => WebUtility.HtmlEncode(value);
        mailer.Queue(new(kind, email, $"{subject.Ar} · {subject.En}", $"{text.Ar}\n{text.En}\n\n{link}\n\n{note.Ar}\n{note.En}\n",
            $"""
            <!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width"></head><body style="font-family:Arial,sans-serif;font-size:16px;line-height:1.6;color:#202826;padding:16px">
            <p style="font-size:18px;font-weight:bold">UnitScene</p>
            <p dir="rtl" lang="ar">{H(text.Ar)}</p>
            <p dir="ltr" lang="en">{H(text.En)}</p>
            <p><a href="{H(link)}" style="display:inline-block;background:#4f6a61;color:#ffffff;padding:12px 20px;border-radius:4px;text-decoration:none">{H(button.Ar)} · {H(button.En)}</a></p>
            <p dir="rtl" lang="ar" style="color:#585e5c;font-size:14px">{H(note.Ar)}</p>
            <p dir="ltr" lang="en" style="color:#585e5c;font-size:14px">{H(note.En)}</p>
            </body></html>
            """));
    }
}
