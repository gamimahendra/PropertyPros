using System.Net;
using System.Net.Mail;
using System.Text;

namespace PropertyPro.Api;

/// <summary>
/// Sends one email through the configured SMTP server (Smtp:Host, Port, Username, Password, From).
/// Safety switch: when <c>Smtp:RedirectAllTo</c> is set, every message goes to that address instead of the real
/// recipient (the original recipient is noted in the subject). Use it on development and test machines so sample
/// customer addresses in the database are never emailed.
/// </summary>
public sealed class MailSender(IConfiguration config)
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(config["Smtp:From"]) && !string.IsNullOrWhiteSpace(config["Smtp:Username"]) && !string.IsNullOrWhiteSpace(config["Smtp:Password"]);

    public async Task SendAsync(string recipient, string subject, string body, CancellationToken ct)
    {
        string Required(string key) => !string.IsNullOrWhiteSpace(config[key]) ? config[key]! : throw new InvalidOperationException($"{key} is not configured.");
        var redirect = config["Smtp:RedirectAllTo"]?.Trim();
        var to = string.IsNullOrEmpty(redirect) ? recipient : redirect;
        if (!string.IsNullOrEmpty(redirect)) subject = $"[to {recipient}] {subject}";

        using var smtp = new SmtpClient(config["Smtp:Host"] ?? "smtp.gmail.com", config.GetValue("Smtp:Port", 587))
        {
            EnableSsl = config.GetValue("Smtp:EnableSsl", true),
            Credentials = new NetworkCredential(Required("Smtp:Username"), Required("Smtp:Password"))
        };
        using var message = new MailMessage(new MailAddress(Required("Smtp:From"), "PropertyPro"), new MailAddress(to))
        {
            Subject = subject,
            Body = body,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        await smtp.SendMailAsync(message, timeout.Token);
    }
}
