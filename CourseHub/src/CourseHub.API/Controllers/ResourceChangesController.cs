using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.DAL;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Controllers;

[Authorize, Route("api/resource-changes")]
public sealed class ResourceChangesController(AppDbContext db, ResourceChangeQueue queue, ICurrentUser user, IFileStorage storage) : ApiControllerBase
{
    public sealed record ReviewInput(bool Approve, string? Reason);
    public sealed record ChangeItem(int Id, string Kind, string Status, string Title, int SubjectId, string Subject,
        string RequesterId, string Requester, string? ReviewedById, string? ReviewedBy,
        string? FileName, string? ExternalUrl, int? ResourceId, string? RejectionReason, DateTime CreatedAt);

    private IQueryable<ChangeItem> Project(IQueryable<ResourceChangeRequest> query) =>
        query.Select(r => new ChangeItem(r.Id, r.Kind.ToString(), r.Status.ToString(), r.Title, r.SubjectId, r.Subject.Name,
            r.RequesterId, r.Requester.FullName, r.ReviewedById,
            r.ReviewedById == null ? null : db.Users.Where(u => u.Id == r.ReviewedById).Select(u => u.FullName).FirstOrDefault(),
            r.FileName, r.ExternalUrl, r.ResourceId, r.RejectionReason, r.CreatedAt));

    [HttpGet("mine")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        var rows = await Project(db.ResourceChangeRequests.AsNoTracking().Where(r => r.RequesterId == user.UserId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)).ToListAsync(ct);
        return Envelope(rows);
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] ChangeStatus? status = null, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, Limits.MaxPageSize);
        var query = (await queue.ReviewableAsync(ct)).AsNoTracking();
        if (status == ChangeStatus.Pending)
            query = query.Where(r => r.Status == ChangeStatus.Pending || r.Status == ChangeStatus.Processing);
        else if (status.HasValue)
            query = query.Where(r => r.Status == status.Value);
        var total = await query.CountAsync(ct);
        var items = await Project(query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync(ct);
        return Envelope(new { items, page, pageSize, totalCount = total, totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)) });
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpPut("{id:int}/review")]
    public async Task<IActionResult> Review(int id, ReviewInput input, CancellationToken ct) =>
        Handle(await queue.ReviewAsync(id, input.Approve, input.Reason, ct), dto => Envelope(dto));

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpGet("{id:int}/file")]
    public async Task<IActionResult> FilePreview(int id, CancellationToken ct)
    {
        var row = await (await queue.ReviewableAsync(ct)).AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        if (row?.StoredPath == null) return NotFound();
        if (!await storage.ExistsAsync(row.StoredPath, ct)) return NotFound();
        return File(await storage.OpenReadAsync(row.StoredPath, ct), row.ContentType ?? "application/octet-stream", row.FileName);
    }
}
