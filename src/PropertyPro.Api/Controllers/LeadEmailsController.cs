using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Api.Extensions;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Application.Services;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Api.Controllers;

public record LeadMessage(Guid RequestId, [Required, StringLength(4000)] string Body);

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/leads/{id:int}/emails")]
public sealed class LeadEmailsController(LeadService leads, AppDbContext db, IConfiguration config, ICurrentUser user, MailWakeup wakeup) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> History(int id, CancellationToken ct)
    {
        await leads.GetAsync(id, ct); // Same lead visibility rules as the detail screen.
        return Ok(await db.Set<LeadEmail>().Where(m => m.LeadId == id).OrderByDescending(m => m.Id)
            .Take(20).Select(m => new { m.Id, m.Audience, m.Status, m.Attempts, m.Error }).ToListAsync(ct));
    }

    [HttpPost]
    public async Task<IActionResult> Queue(int id, LeadMessage message, CancellationToken ct)
    {
        if (message.RequestId == Guid.Empty || string.IsNullOrWhiteSpace(message.Body))
            return BadRequest("Enter a message and a valid submission ID.");
        var creator = user.UserId ?? throw new ForbiddenException();
        var body = message.Body.Trim();
        return await db.Database.CreateExecutionStrategy().ExecuteAsync<IActionResult>(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var lead = (await leads.GetAsync(id, ct)).Lead;
            var previous = await db.Set<LeadEmail>().FirstOrDefaultAsync(m => m.LeadId == id && m.CreatorId == creator
                && m.RequestId == message.RequestId, ct);
            if (previous != null)
                return previous.Body == body ? Accepted() : Conflict("This submission ID has already been used.");
            if (!Mailbox(lead.CustomerEmail, out var customer))
                return Problem(detail: "Update the customer's email address before sending.", statusCode: 400);
            if (!Mailbox(config["PropertyNotifications:Recipient"], out var admin)
                || !Mailbox(config["Smtp:From"], out _) || string.IsNullOrWhiteSpace(config["Smtp:Username"])
                || string.IsNullOrWhiteSpace(config["Smtp:Password"]))
                return Problem(detail: "Configure the admin recipient, SMTP sender, username and app password on the API server.", statusCode: 503);

            void Enqueue(string recipient, string audience)
            {
                db.Add(new LeadEmail { LeadId = id, CreatorId = creator, RequestId = message.RequestId,
                    Audience = audience, Recipient = recipient, Body = body, AvailableAt = DateTime.UtcNow,
                    Subject = $"Your property requirement – PropertyPro ({lead.LeadCode})" });
            }
            if (string.Equals(customer, admin, StringComparison.OrdinalIgnoreCase))
                Enqueue(customer, "Customer and admin");
            else
            {
                Enqueue(customer, "Customer");
                Enqueue(admin, "Admin copy");
            }
            await leads.AddNoteAsync(id, new("Follow-up email queued for customer and admin.", PropertyPro.Domain.Enums.LeadActivityType.Note), ct);
            await tx.CommitAsync(ct);
            wakeup.Signal();
            return Accepted();
        });
    }

    private static bool Mailbox(string? value, out string address)
    {
        address = value?.Trim() ?? "";
        return MailAddress.TryCreate(address, out var parsed) && parsed.Address == address;
    }
}
