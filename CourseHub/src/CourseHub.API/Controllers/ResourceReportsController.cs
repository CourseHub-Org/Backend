using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.Services;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Authorize, Route("api")]
public sealed class ResourceReportsController(ResourceReportService reports, ICurrentUser user) : ApiControllerBase
{
    public sealed record ReportInput(ReportReason Reason, string Details);
    public sealed record StatusInput(ReportStatus Status);

    [HttpPost("resources/{id:int}/reports")]
    public async Task<IActionResult> Create(int id, ReportInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        if (!Enum.IsDefined(input.Reason) || string.IsNullOrWhiteSpace(input.Details) || input.Details.Trim().Length > 1000)
            return BadRequest();
        var outcome = await reports.CreateAsync(id, user.UserId, input.Reason, input.Details, user.IsAdmin, ct);
        if (outcome == CreateResourceReportOutcome.ResourceNotFound) return NotFound();
        if (outcome == CreateResourceReportOutcome.Duplicate)
            return Conflict(new ApiResponse<object>(false, null, new ApiError("duplicate_report", "You already reported this resource."), HttpContext.TraceIdentifier));
        return Envelope(new { submitted = true }, 201);
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpGet("admin/resource-reports")]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, Limits.MaxPageSize);
        return Envelope(await reports.ListAsync(page, pageSize, ct));
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpPut("admin/resource-reports/{id:int}")]
    public async Task<IActionResult> Update(int id, StatusInput input, CancellationToken ct)
    {
        if (!Enum.IsDefined(input.Status)) return BadRequest();
        var outcome = await reports.UpdateAsync(id, input.Status, user.UserId, ct);
        return outcome switch
        {
            UpdateResourceReportOutcome.NotFound => NotFound(),
            UpdateResourceReportOutcome.Conflict => Conflict(),
            _ => Envelope(new { updated = true })
        };
    }
}
