using CourseHub.DAL;
using CourseHub.Domain.Entities;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Controllers;

[ApiController]
[Route("api/admin/audit-logs")]
[Authorize(Policy = "AdminOnly")]
public sealed class AuditLogsController(AppDbContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? query = null, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        IQueryable<AuditLog> logs = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            logs = logs.Where(x => x.ActorName.Contains(term) || x.ActorId.Contains(term) || x.ActorRole.Contains(term) || x.Path.Contains(term) || x.HttpMethod.Contains(term));
        }

        var totalCount = await logs.LongCountAsync(ct);
        var items = await logs.OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new AuditLogItem(x.Id, x.ActorId, x.ActorName, x.ActorRole, x.HttpMethod, x.Path, x.StatusCode, x.OccurredAtUtc))
            .ToListAsync(ct);

        return Envelope(new AuditLogPage(items, page, pageSize, totalCount, (int)Math.Ceiling(totalCount / (double)pageSize)));
    }

    public sealed record AuditLogItem(long Id, string ActorId, string ActorName, string ActorRole, string HttpMethod, string Path, int StatusCode, DateTime OccurredAtUtc);
    public sealed record AuditLogPage(IReadOnlyList<AuditLogItem> Items, int Page, int PageSize, long TotalCount, int TotalPages);
}
