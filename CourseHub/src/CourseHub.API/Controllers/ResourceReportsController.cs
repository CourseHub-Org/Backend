using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.DAL;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Controllers;

[Authorize, Route("api")]
public sealed class ResourceReportsController(AppDbContext db, ICurrentUser user) : ApiControllerBase
{
    public sealed record ReportInput(ReportReason Reason, string Details);
    public sealed record StatusInput(ReportStatus Status);
    public sealed record ReportItem(int Id, int ResourceId, string ResourceTitle, string Reporter,
        ReportReason Reason, string Details, ReportStatus Status, DateTime CreatedAt, DateTime? ReviewedAt);

    [HttpPost("resources/{id:int}/reports")]
    public async Task<IActionResult> Create(int id, ReportInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        if (!Enum.IsDefined(input.Reason) || string.IsNullOrWhiteSpace(input.Details) || input.Details.Trim().Length > 1000)
            return BadRequest();
        if (!await db.Resources.AnyAsync(r => r.Id == id && (user.IsAdmin || r.Subject.IsActive), ct)) return NotFound();
        if (await db.ResourceReports.AnyAsync(r => r.ResourceId == id && r.ReporterId == user.UserId, ct))
            return Conflict(new ApiResponse<object>(false, null, new ApiError("duplicate_report", "You already reported this resource."), HttpContext.TraceIdentifier));
        db.ResourceReports.Add(new ResourceReport { ResourceId = id, ReporterId = user.UserId, Reason = input.Reason,
            Details = input.Details.Trim(), CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        return Envelope(new { submitted = true }, 201);
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpGet("admin/resource-reports")]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, Limits.MaxPageSize);
        var query = db.ResourceReports.AsNoTracking();
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(r => new ReportItem(r.Id, r.ResourceId, r.Resource.Title, r.Reporter.FullName,
                r.Reason, r.Details, r.Status, r.CreatedAt, r.ReviewedAt)).ToListAsync(ct);
        return Envelope(new { items, page, pageSize, totalCount = total, totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)) });
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpPut("admin/resource-reports/{id:int}")]
    public async Task<IActionResult> Update(int id, StatusInput input, CancellationToken ct)
    {
        if (!Enum.IsDefined(input.Status)) return BadRequest();
        var report = await db.ResourceReports.FindAsync([id], ct);
        if (report == null) return NotFound();
        report.Status = input.Status;
        report.ReviewedAt = input.Status == ReportStatus.Pending ? null : DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Envelope(new { updated = true });
    }
}
