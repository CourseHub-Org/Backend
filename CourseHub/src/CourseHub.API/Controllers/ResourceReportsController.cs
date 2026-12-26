using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.Services;
using CourseHub.DAL;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Controllers;

[Authorize, Route("api")]
public sealed class ResourceReportsController(AppDbContext db, ICurrentUser user, NotificationService notifications) : ApiControllerBase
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
        var target = await db.Resources.AsNoTracking().Where(r => r.Id == id)
            .Select(r => new { r.SubjectId, r.Title }).SingleAsync(ct);
        db.ResourceReports.Add(new ResourceReport { ResourceId = id, ReporterId = user.UserId, Reason = input.Reason,
            Details = input.Details.Trim(), CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        await notifications.NotifyReviewersAsync(target.SubjectId, user.UserId, NotificationKind.ResourceReport,
            "\u0628\u0644\u0627\u063a \u062c\u062f\u064a\u062f \u0639\u0646 \u0645\u0644\u0641", $"\u0641\u064a \u0628\u0644\u0627\u063a \u062c\u062f\u064a\u062f \u0639\u0644\u0649 \u0627\u0644\u0645\u0644\u0641: {target.Title}", "#admin/changes", ct);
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
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var report = await db.ResourceReports.AsNoTracking().Where(r => r.Id == id)
            .Select(r => new { r.Status, r.ReporterId, r.ResourceId, r.Resource.Title, AuthorId = r.Resource.UploadedById }).SingleOrDefaultAsync(ct);
        if (report == null) return NotFound();
        if (report.Status == input.Status) return Envelope(new { updated = true });
        DateTime? reviewedAt = input.Status == ReportStatus.Pending ? null : DateTime.UtcNow;
        var updated = await db.ResourceReports.Where(r => r.Id == id && r.Status == report.Status)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, input.Status).SetProperty(r => r.ReviewedAt, reviewedAt), ct);
        if (updated == 0) return Conflict();
        var delta = (input.Status == ReportStatus.Accepted ? 1 : 0) - (report.Status == ReportStatus.Accepted ? 1 : 0);
        if (delta != 0)
            await db.Users.Where(u => u.Id == report.AuthorId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.AcceptedReportCount, u => u.AcceptedReportCount + delta), ct);
        await transaction.CommitAsync(ct);
        if (input.Status != ReportStatus.Pending)
        {
            var result = input.Status == ReportStatus.Accepted ? "\u0627\u062a\u0642\u0628\u0644" : "\u0627\u062a\u0631\u0641\u0636";
            await notifications.CreateAsync(report.ReporterId, user.UserId, NotificationKind.ResourceReport,
                "\u062a\u062d\u062f\u064a\u062b \u0639\u0644\u0649 \u0628\u0644\u0627\u063a\u0643", $"\u0627\u0644\u0628\u0644\u0627\u063a \u0627\u0644\u062e\u0627\u0635 \u0628\u0645\u0644\u0641 {report.Title} {result}.", $"#file/{report.ResourceId}", ct);
        }
        return Envelope(new { updated = true });
    }
}
