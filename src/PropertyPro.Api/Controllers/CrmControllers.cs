using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PropertyPro.Api.Extensions;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Services;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/leads")]
public class LeadsController(LeadService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<LeadListItemDto>> List([FromQuery] LeadQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    /// <summary>All matching leads (no paging, capped server-side) for the kanban board.</summary>
    [HttpGet("board")]
    public Task<IReadOnlyList<LeadListItemDto>> Board([FromQuery] LeadQuery query, CancellationToken ct) => service.BoardAsync(query, ct);

    [HttpGet("pipeline")]
    public Task<IReadOnlyList<PipelineStageDto>> Pipeline([FromQuery] LeadQuery query, CancellationToken ct) => service.GetPipelineAsync(query, ct);

    [HttpGet("{id:int}")]
    public Task<LeadDetailDto> Get(int id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<LeadDetailDto>> Create(LeadUpsertDto dto, CancellationToken ct)
    {
        var created = await service.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Lead.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<LeadDetailDto> Update(int id, LeadUpsertDto dto, CancellationToken ct) => service.UpdateAsync(id, dto, ct);

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> Status(int id, LeadStatusChangeDto dto, CancellationToken ct)
    {
        await service.ChangeStatusAsync(id, dto, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/priority")]
    public async Task<IActionResult> Priority(int id, LeadPriorityDto dto, CancellationToken ct)
    {
        await service.SetPriorityAsync(id, dto.Priority, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/assign")]
    public async Task<IActionResult> Assign(int id, LeadAssignDto dto, CancellationToken ct)
    {
        await service.AssignAsync(id, dto.AgentId, ct);
        return NoContent();
    }

    /// <summary>Lead notes (LeadActivities with ActivityType = Note).</summary>
    [HttpGet("{id:int}/notes")]
    public Task<IReadOnlyList<LeadActivityDto>> Notes(int id, CancellationToken ct) => service.ActivitiesAsync(id, LeadActivityType.Note, ct);

    /// <summary>Full activity timeline, optionally filtered by type.</summary>
    [HttpGet("{id:int}/activities")]
    public Task<IReadOnlyList<LeadActivityDto>> Activities(int id, [FromQuery] LeadActivityType? type, CancellationToken ct) => service.ActivitiesAsync(id, type, ct);

    [HttpPost("{id:int}/activities")]
    public Task<LeadActivityDto> AddActivity(int id, LeadNoteDto dto, CancellationToken ct) => service.AddNoteAsync(id, dto, ct);

    [HttpPost("{id:int}/notes")]
    public Task<LeadActivityDto> AddNote(int id, LeadNoteDto dto, CancellationToken ct) => service.AddNoteAsync(id, dto, ct);

    [HttpPost("{id:int}/convert")]
    public Task<DealDto> Convert(int id, LeadConvertDto dto, CancellationToken ct) => service.ConvertAsync(id, dto, ct);

    [HttpPost("{id:int}/lost")]
    public async Task<IActionResult> Lost(int id, LeadLostDto dto, CancellationToken ct)
    {
        await service.MarkLostAsync(id, dto.Reason, ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await service.ArchiveAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/customers")]
public class CustomersController(CustomerService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<CustomerListItemDto>> List([FromQuery] CustomerQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    [HttpGet("picker")]
    public Task<IReadOnlyList<PickerItemDto>> Picker([FromQuery] string? q, CancellationToken ct) => service.PickerAsync(q, ct);

    [HttpGet("{id:int}")]
    public Task<CustomerDetailDto> Get(int id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("{id:int}/profile")]
    public Task<CustomerProfileDto> Profile(int id, CancellationToken ct) => service.GetProfileAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<CustomerDetailDto>> Create(CustomerUpsertDto dto, CancellationToken ct)
    {
        var created = await service.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<CustomerDetailDto> Update(int id, CustomerUpsertDto dto, CancellationToken ct) => service.UpdateAsync(id, dto, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await service.ArchiveAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/site-visits")]
public class SiteVisitsController(SiteVisitService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<SiteVisitDto>> List([FromQuery] SiteVisitQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    /// <summary>Visits between two UTC instants (max 62 days) for the calendar view.</summary>
    [HttpGet("calendar")]
    public Task<IReadOnlyList<SiteVisitDto>> Calendar([FromQuery] DateTime from, [FromQuery] DateTime to, [FromQuery] int? agentId, CancellationToken ct) =>
        service.RangeAsync(from, to, agentId, ct);

    [HttpGet("{id:int}")]
    public Task<SiteVisitDto> Get(int id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<SiteVisitDto>> Create(SiteVisitUpsertDto dto, CancellationToken ct)
    {
        var created = await service.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<SiteVisitDto> Update(int id, SiteVisitUpsertDto dto, CancellationToken ct) => service.UpdateAsync(id, dto, ct);

    [HttpPatch("{id:int}/status")]
    public Task<SiteVisitDto> Status(int id, SiteVisitStatusDto dto, CancellationToken ct) => service.ChangeStatusAsync(id, dto, ct);

    [HttpPatch("{id:int}/reschedule")]
    public Task<SiteVisitDto> Reschedule(int id, RescheduleDto dto, CancellationToken ct) => service.RescheduleAsync(id, dto, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/follow-ups")]
public class FollowUpsController(FollowUpService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<FollowUpDto>> List([FromQuery] FollowUpQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    [HttpGet("overdue")]
    public Task<PagedResult<FollowUpDto>> Overdue([FromQuery] FollowUpQuery query, CancellationToken ct)
    {
        query.Bucket = "overdue";
        return service.ListAsync(query, ct);
    }

    [HttpGet("summary")]
    public Task<FollowUpSummaryDto> Summary(CancellationToken ct) => service.SummaryAsync(ct);

    [HttpGet("leads-without-next-action")]
    public Task<IReadOnlyList<LeadListItemDto>> WithoutNextAction(CancellationToken ct) => service.LeadsWithoutNextActionAsync(ct);

    [HttpGet("{id:int}")]
    public Task<FollowUpDto> Get(int id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<FollowUpDto>> Create(FollowUpUpsertDto dto, CancellationToken ct)
    {
        var created = await service.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<FollowUpDto> Update(int id, FollowUpUpsertDto dto, CancellationToken ct) => service.UpdateAsync(id, dto, ct);

    [HttpPost("{id:int}/complete")]
    public Task<FollowUpDto> Complete(int id, FollowUpCompleteDto dto, CancellationToken ct) => service.CompleteAsync(id, dto, ct);

    [HttpPatch("{id:int}/reschedule")]
    public Task<FollowUpDto> Reschedule(int id, RescheduleDto dto, CancellationToken ct) => service.RescheduleAsync(id, dto, ct);

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        await service.CancelAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/agents")]
public class AgentsController(AgentService service) : ControllerBase
{
    /// <summary>All agents. sort: fullName | -conversions | -salesValue | -assignedLeads | -experienceYears.</summary>
    [HttpGet]
    public Task<IReadOnlyList<AgentListItemDto>> List([FromQuery] string? q, [FromQuery] bool? active, [FromQuery] string? sort, CancellationToken ct) =>
        service.ListAllAsync(q, active, sort, ct);

    [HttpGet("paged")]
    public Task<PagedResult<AgentListItemDto>> Paged([FromQuery] string? q, [FromQuery] bool? active, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        service.ListAsync(q, active, page, Math.Clamp(pageSize, 1, 100), ct);

    [HttpGet("{id:int}/profile")]
    public Task<AgentProfileDto> Profile(int id, CancellationToken ct) => service.ProfileAsync(id, ct);

    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<AgentUpsertDto> GetForEdit(int id, CancellationToken ct) => service.GetForEditAsync(id, ct);

    [HttpPost]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<AgentListItemDto> Create(AgentUpsertDto dto, CancellationToken ct) => service.CreateAsync(dto, ct);

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<AgentListItemDto> Update(int id, AgentUpsertDto dto, CancellationToken ct) => service.UpdateAsync(id, dto, ct);

    /// <summary>Open work still assigned to the agent (shown before deactivating or deleting).</summary>
    [HttpGet("{id:int}/impact")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<AgentImpactDto> Impact(int id, CancellationToken ct) => service.ImpactAsync(id, ct);

    [HttpPost("{id:int}/deactivate")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<AgentListItemDto> Deactivate(int id, AgentReassignDto dto, CancellationToken ct) => service.DeactivateAsync(id, dto.ReassignTo, ct);

    [HttpPost("{id:int}/activate")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<AgentListItemDto> Activate(int id, CancellationToken ct) => service.ActivateAsync(id, ct);

    /// <summary>Profile photo upload (multipart field "file"; JPG/PNG/WebP up to 8 MB).</summary>
    [HttpPost("{id:int}/photo")]
    [Authorize(Policy = Policies.AdminOnly)]
    [RequestSizeLimit(9 * 1024 * 1024)]
    public async Task<AgentListItemDto> Photo(int id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return await service.UploadPhotoAsync(id, new UploadFile(stream, file.FileName, file.Length), ct);
    }

    /// <summary>Soft-deletes the agent; open work moves to reassignTo (or becomes unassigned). Closed deals keep the agent.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Delete(int id, [FromQuery] int? reassignTo, CancellationToken ct)
    {
        await service.ArchiveAsync(id, reassignTo, ct);
        return NoContent();
    }
}

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/dashboard")]
public class DashboardController(DashboardService service) : ControllerBase
{
    /// <summary>Everything the admin dashboard needs in one call. period: today | week | month | quarter | year.</summary>
    [HttpGet]
    public Task<DashboardDto> Get([FromQuery] string? period, CancellationToken ct) => service.GetAsync(period, ct);

    [HttpGet("summary")]
    public Task<DashboardSummaryDto> Summary([FromQuery] string? period, CancellationToken ct) => service.SummaryAsync(period, ct);

    [HttpGet("conversion")]
    public Task<ConversionSummaryDto> Conversion(CancellationToken ct) => service.ConversionAsync(ct);

    [HttpGet("property-status")]
    public Task<IReadOnlyList<ChartPointDto>> PropertyStatus(CancellationToken ct) => service.PropertyStatusAsync(ct);

    [HttpGet("monthly-enquiries")]
    public Task<IReadOnlyList<TrendPointDto>> MonthlyEnquiries([FromQuery] int months = 6, CancellationToken ct = default) =>
        service.MonthlyEnquiriesAsync(Math.Clamp(months, 1, 24), ct);

    [HttpGet("upcoming-visits")]
    public Task<IReadOnlyList<SiteVisitDto>> UpcomingVisits([FromQuery] int take = 5, CancellationToken ct = default) =>
        service.UpcomingVisitsAsync(Math.Clamp(take, 1, 50), ct);

    [HttpGet("activity")]
    public Task<IReadOnlyList<ActivityLogEntryDto>> Activity([FromQuery] int take = 10, CancellationToken ct = default) =>
        service.ActivityAsync(Math.Clamp(take, 1, 100), ct);

    [HttpGet("notifications")]
    public Task<IReadOnlyList<AppNotificationDto>> Notifications(CancellationToken ct) => service.NotificationsAsync(ct);
}
