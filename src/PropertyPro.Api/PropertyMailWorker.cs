using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Api;

/// <summary>
/// How often the background workers query the database when idle (Background:IntervalMinutes, default 5). Hosts whose
/// free database sleeps when unused and bills by active time set a longer interval, so idle checks do not keep it awake.
/// </summary>
public static class BackgroundInterval
{
    public static TimeSpan From(IConfiguration config) =>
        TimeSpan.FromMinutes(Math.Clamp(config.GetValue("Background:IntervalMinutes", 5), 1, 24 * 60));
}

/// <summary>Wakes the mail worker as soon as an e-mail is queued (after the queuing transaction commits).</summary>
public sealed class MailWakeup
{
    private readonly SemaphoreSlim _signal = new(0, 1);
    public void Signal() { try { _signal.Release(); } catch (SemaphoreFullException) { /* already signalled */ } }
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct) => _signal.WaitAsync(timeout, ct);
}

/// <summary>
/// Sends queued e-mails. Wakes immediately when one is queued; otherwise checks every 5 minutes, or every
/// Background:IntervalMinutes (retries that became due,
/// rows queued by another instance), instead of querying the database every minute while idle.
/// </summary>
public sealed class PropertyMailWorker(IServiceScopeFactory scopes, MailSender mail, MailWakeup wakeup, IConfiguration config, ILogger<PropertyMailWorker> logger) : BackgroundService
{
    private readonly TimeSpan _idlePoll = BackgroundInterval.From(config);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await DrainAsync<PropertyEmail>(stop);
            await DrainAsync<LeadEmail>(stop);
            try { await wakeup.WaitAsync(_idlePoll, stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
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
