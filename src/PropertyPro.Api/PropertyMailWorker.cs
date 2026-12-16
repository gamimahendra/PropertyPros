using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Api;

public sealed class PropertyMailWorker(IServiceScopeFactory scopes, MailSender mail, ILogger<PropertyMailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await DrainAsync<PropertyEmail>(stop);
            await DrainAsync<LeadEmail>(stop);
            await Task.Delay(TimeSpan.FromMinutes(1), stop);
        }
    }

    private async Task DrainAsync<T>(CancellationToken stop) where T : QueuedEmail
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 30 && await DeliverNextAsync<T>(db, stop); i++) { }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception)
        {
            logger.LogWarning("Cannot process {Queue} outbox. Check connectivity and deployment schema.", typeof(T).Name);
        }
    }

    private async Task<bool> DeliverNextAsync<T>(AppDbContext db, CancellationToken stop) where T : QueuedEmail
    {
        var items = db.Set<T>();
        var now = DateTime.UtcNow;
        var ready = items.Where(x => (x.Status == "Pending" || x.Status == "Processing") && x.AvailableAt <= now);
        var id = await ready.OrderBy(x => x.AvailableAt).ThenBy(x => x.Id)
            .Select(x => (int?)x.Id).FirstOrDefaultAsync(stop);
        if (id == null) return false;

        var lease = Guid.NewGuid();
        await ready.Where(x => x.Id == id).ExecuteUpdateAsync(update => update
            .SetProperty(x => x.Status, "Processing")
            .SetProperty(x => x.Lease, lease)
            .SetProperty(x => x.Attempts, x => x.Attempts + 1)
            .SetProperty(x => x.AvailableAt, now.AddMinutes(5)), stop);
        var owned = items.Where(x => x.Id == id && x.Lease == lease && x.Status == "Processing");
        var item = await owned.AsNoTracking().SingleOrDefaultAsync(stop);
        if (item == null) return true;

        var error = "";
        try
        {
            await SendAsync(item, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { throw; }
        catch (SmtpException ex) { error = Describe($"SMTP delivery failed (status {(int)ex.StatusCode})", ex); }
        catch (OperationCanceledException) { error = "SMTP delivery timed out."; }
        catch (Exception ex) { error = Describe("Check SMTP settings, sender and recipient", ex); }
        if (error.Length > 0)
            logger.LogWarning("{Queue} #{Id} to {Recipient} not delivered (attempt {Attempt}): {Error}",
                typeof(T).Name, item.Id, item.Recipient, item.Attempts, error);

        var sent = error.Length == 0;
        var status = sent ? "Sent" : item.Attempts >= 5 ? "Failed" : "Pending";
        var completed = DateTime.UtcNow;
        var retryAt = completed.AddMinutes(Math.Pow(2, Math.Min(item.Attempts, 6)));
        await owned.ExecuteUpdateAsync(update => update
            .SetProperty(x => x.Status, status)
            .SetProperty(x => x.Error, error)
            .SetProperty(x => x.AvailableAt, retryAt)
            .SetProperty(x => x.Lease, (Guid?)null)
            .SetProperty(x => x.SentAt, sent ? completed : (DateTime?)null), stop);
        return true;
    }

    /// <summary>
    /// Error text stored on the outbox row: a short prefix plus the SMTP server's own reply or the underlying
    /// network/TLS reason (e.g. "5.7.8 Username and Password not accepted", "The remote certificate is invalid…").
    /// These messages never contain the SMTP password. Capped to fit the Error column (nvarchar(250)).
    /// </summary>
    private static string Describe(string prefix, Exception ex)
    {
        var reasons = new List<string>();
        for (Exception? e = ex; e != null; e = e.InnerException)
        {
            var msg = e.Message.Replace("\r", " ").Replace("\n", " ").Trim();
            if (msg.Length > 0 && !reasons.Contains(msg)) reasons.Add(msg);
        }
        var text = reasons.Count == 0 ? prefix + "." : $"{prefix}: {string.Join(" → ", reasons)}";
        return text.Length <= 240 ? text : text[..237] + "...";
    }

    private Task SendAsync(QueuedEmail item, CancellationToken stop) =>
        mail.SendAsync(item.Recipient, item is LeadEmail lead ? lead.Subject : "New Property Added – PropertyPro", item.Body, stop);
}
