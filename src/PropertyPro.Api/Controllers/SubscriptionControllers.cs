using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PropertyPro.Api.Extensions;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Services;
using PropertyPro.Domain.Common;

namespace PropertyPro.Api.Controllers;

/// <summary>Super Admin: organizations, subscriptions, payments, plans and platform settings.</summary>
[ApiController]
[Authorize(Policy = Policies.SuperAdmin)]
[Route("api/platform")]
public class PlatformController(PlatformService service) : ControllerBase
{
    [HttpGet("summary")]
    public Task<PlatformSummaryDto> Summary(CancellationToken ct) => service.SummaryAsync(ct);

    [HttpGet("organizations")]
    public Task<PagedResult<OrganizationRowDto>> List([FromQuery] OrganizationQuery q, CancellationToken ct) => service.ListAsync(q, ct);

    [HttpGet("organizations/{id:int}")]
    public Task<OrganizationDetailDto> Get(int id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost("organizations")]
    public Task<OrganizationDetailDto> Create(CreateOrganizationDto dto, CancellationToken ct) => service.CreateAsync(dto, ct);

    [HttpPost("organizations/{id:int}/approve")]
    public Task<OrganizationDetailDto> Approve(int id, ApproveOrganizationDto dto, CancellationToken ct) => service.ApproveAsync(id, dto, ct);

    [HttpPost("organizations/{id:int}/reject")]
    public Task<OrganizationDetailDto> Reject(int id, ReasonDto dto, CancellationToken ct) => service.RejectAsync(id, dto.Reason, ct);

    [HttpPost("organizations/{id:int}/suspend")]
    public Task<OrganizationDetailDto> Suspend(int id, ReasonDto dto, CancellationToken ct) => service.SuspendAsync(id, dto.Reason, ct);

    [HttpPost("organizations/{id:int}/reactivate")]
    public Task<OrganizationDetailDto> Reactivate(int id, ReasonDto dto, CancellationToken ct) => service.ReactivateAsync(id, dto.Reason, ct);

    [HttpPost("organizations/{id:int}/subscription")]
    public Task<OrganizationDetailDto> ChangeSubscription(int id, AssignSubscriptionDto dto, CancellationToken ct) => service.ChangeSubscriptionAsync(id, dto, ct);

    [HttpPut("organizations/{id:int}/features")]
    public Task<OrganizationDetailDto> Features(int id, OrganizationFeaturesDto dto, CancellationToken ct) => service.UpdateFeaturesAsync(id, dto, ct);

    [HttpPost("organizations/{id:int}/payments")]
    public Task<OrganizationDetailDto> RecordPayment(int id, RecordPaymentDto dto, CancellationToken ct) => service.RecordPaymentAsync(id, dto, ct);

    [HttpPost("organizations/{id:int}/payments/{paymentId:int}/verify")]
    public Task<OrganizationDetailDto> Verify(int id, int paymentId, ReasonDto dto, CancellationToken ct) => service.VerifyPaymentAsync(id, paymentId, true, dto.Reason, ct);

    [HttpPost("organizations/{id:int}/payments/{paymentId:int}/reject")]
    public Task<OrganizationDetailDto> RejectPayment(int id, int paymentId, ReasonDto dto, CancellationToken ct) => service.VerifyPaymentAsync(id, paymentId, false, dto.Reason, ct);

    [HttpGet("invoices/{termId:int}")]
    public Task<SubscriptionDocumentDto> Invoice(int termId, CancellationToken ct) => service.InvoiceAsync(termId, null, ct);

    [HttpGet("receipts/{paymentId:int}")]
    public Task<SubscriptionDocumentDto> Receipt(int paymentId, CancellationToken ct) => service.ReceiptAsync(paymentId, null, ct);

    [HttpGet("plans")]
    public Task<IReadOnlyList<PlanDto>> Plans(CancellationToken ct) => service.PlansAsync(false, ct);

    [HttpPost("plans")]
    public Task<PlanDto> CreatePlan(PlanUpsertDto dto, CancellationToken ct) => service.SavePlanAsync(null, dto, ct);

    [HttpPut("plans/{id:int}")]
    public Task<PlanDto> UpdatePlan(int id, PlanUpsertDto dto, CancellationToken ct) => service.SavePlanAsync(id, dto, ct);

    [HttpGet("settings")]
    public Task<PlatformContactDto> Settings(CancellationToken ct) => service.ContactAsync(ct);

    [HttpPut("settings")]
    public Task<PlatformContactDto> SaveSettings(PlatformContactDto dto, CancellationToken ct) => service.SaveContactAsync(dto, ct);

    [HttpGet("test-clock")]
    public TestClockDto Clock() => service.Clock();

    [HttpPut("test-clock")]
    public Task<TestClockDto> SetClock([FromBody] TestClockDto dto, CancellationToken ct) => service.SetClockAsync(dto.OffsetDays, ct);
}

/// <summary>The signed-in organization's own subscription (read-only).</summary>
[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/my-subscription")]
public class MySubscriptionController(MySubscriptionService service) : ControllerBase
{
    [HttpGet("status")]
    public Task<SubscriptionStatusDto> Status(CancellationToken ct) => service.StatusAsync(ct);

    [HttpGet]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<MySubscriptionDto> Get(CancellationToken ct) => service.GetAsync(ct);

    [HttpPost("reminder-seen")]
    public async Task<IActionResult> ReminderSeen(CancellationToken ct)
    {
        await service.AcknowledgeReminderAsync(ct);
        return NoContent();
    }

    [HttpGet("invoices/{termId:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<SubscriptionDocumentDto> Invoice(int termId, CancellationToken ct) => service.InvoiceAsync(termId, ct);

    [HttpGet("receipts/{paymentId:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<SubscriptionDocumentDto> Receipt(int paymentId, CancellationToken ct) => service.ReceiptAsync(paymentId, ct);
}

/// <summary>Website sign-up for builders, developers and brokers (waits for Super Admin approval).</summary>
[ApiController]
[AllowAnonymous]
[Route("api/public")]
public class BusinessRegistrationController(
    BusinessRegistrationService service, PlatformService platform, MailSender mail, IConfiguration config, ILogger<BusinessRegistrationController> logger) : ControllerBase
{
    [HttpPost("organization-registrations")]
    [EnableRateLimiting("business-registration")]
    public async Task<BusinessRegistrationResult> Register(BusinessRegistrationDto dto, CancellationToken ct)
    {
        var (org, result) = await service.RegisterAsync(dto, ct);
        // Notify the Super Admin (Smtp:RedirectAllTo, when set, sends it to the test inbox instead).
        var to = config["Platform:NotifyEmail"];
        if (mail.IsConfigured && !string.IsNullOrWhiteSpace(to))
        {
            var body = $"""
                New {org.OrganizationType} registration waiting for approval:

                {org.Name}, {org.City}
                Administrator: {org.AdminName}, {org.Mobile}, {org.Email}

                Review it in PropertyPro › Super Admin › Pending Approvals.
                """;
            _ = Task.Run(async () =>
            {
                try { await mail.SendAsync(to, $"New registration: {org.Name}", body, CancellationToken.None); }
                catch (Exception ex) { logger.LogWarning("Registration notice for organization {Id} not delivered: {Error}", org.Id, ex.Message); }
            }, CancellationToken.None);
        }
        return result;
    }

    /// <summary>Super Admin contact details for the expired page and renewal reminder (no private data).</summary>
    [HttpGet("platform-contact")]
    public async Task<object> Contact(CancellationToken ct)
    {
        var c = await platform.ContactAsync(ct);
        return new { c.Name, c.Mobile, c.WhatsApp };
    }
}
