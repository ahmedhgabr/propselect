using System.Threading.Channels;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace PropSelect.Infrastructure.Mail;

/// <param name="Kind">Named in the log instead of the person or the text.</param>
public sealed record Message(string Kind, string To, string Subject, string Text, string Html);

public interface IMailer
{
    /// <summary>False when no mail server is set, which is only allowed in development.</summary>
    bool Enabled { get; }

    /// <summary>Returns at once, so a page's speed never reveals whether an account exists.</summary>
    void Queue(Message message);
}

/// <summary>
/// Sends through any SMTP service. The queue is in memory: a restart loses at most a few minutes of messages,
/// and everyone waiting for one can ask for it again.
/// </summary>
internal sealed class Mailer(IConfiguration configuration, ILogger<Mailer> log) : BackgroundService, IMailer
{
    private static readonly TimeSpan[] Pauses = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    private readonly Channel<Message> _queue = Channel.CreateBounded<Message>(1000);

    public bool Enabled { get; } = !string.IsNullOrWhiteSpace(configuration["Email:Host"]);

    public void Queue(Message message)
    {
        if (!Enabled || !_queue.Writer.TryWrite(message)) log.LogError("A {Kind} email was not sent: there is no mail server or too many are waiting.", message.Kind);
    }

    protected override Task ExecuteAsync(CancellationToken ct) =>
        Parallel.ForEachAsync(_queue.Reader.ReadAllAsync(ct), new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, SendAsync);

    private async ValueTask SendAsync(Message message, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await SendOnceAsync(message, ct);
                return;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                // Only the kind of error: a mail server's answer often repeats the address.
                var reason = e is SmtpCommandException c ? $"{e.GetType().Name} {(int)c.StatusCode}" : e.GetType().Name;
                if (attempt == Pauses.Length)
                {
                    log.LogError("Gave up on a {Kind} email: {Reason}.", message.Kind, reason);
                    return;
                }
                log.LogWarning("Could not send a {Kind} email: {Reason}. Trying again.", message.Kind, reason);
                await Task.Delay(Pauses[attempt], ct);
            }
        }
    }

    private async Task SendOnceAsync(Message message, CancellationToken ct)
    {
        var section = configuration.GetSection("Email");
        using var mail = new MimeMessage();
        mail.From.Add(new MailboxAddress(section["FromName"] ?? "PropSelect", section["From"]!));
        mail.To.Add(MailboxAddress.Parse(message.To));
        mail.Subject = message.Subject;
        mail.Body = new BodyBuilder { TextBody = message.Text, HtmlBody = message.Html }.ToMessageBody();
        mail.Headers.Add("Auto-Submitted", "auto-generated");

        // The certificate itself is still checked. Asking its issuer about it each time would stop all email whenever the issuer is unreachable.
        using var smtp = new SmtpClient { Timeout = 20_000, CheckCertificateRevocation = false };
        await smtp.ConnectAsync(section["Host"]!, section.GetValue("Port", 587), section["Security"] switch
        {
            "None" => SecureSocketOptions.None, // Refused in production.
            "Ssl" => SecureSocketOptions.SslOnConnect,
            _ => SecureSocketOptions.StartTls,
        }, ct);
        if (section["User"] is { Length: > 0 } user) await smtp.AuthenticateAsync(user, section["Password"] ?? "", ct);
        await smtp.SendAsync(new SmtpSendRequest(mail), ct);
        await smtp.DisconnectAsync(true, ct);
    }
}
