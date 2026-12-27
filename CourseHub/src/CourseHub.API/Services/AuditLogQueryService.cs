using CourseHub.DAL;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed record AuditLogItem(long Id, string ActorId, string ActorName, string ActorRole,
    string HttpMethod, string Path, int StatusCode, DateTime OccurredAtUtc);
public sealed record AuditLogPage(IReadOnlyList<AuditLogItem> Items, int Page, int PageSize, long TotalCount, int TotalPages);

public sealed class AuditLogQueryService(AppDbContext db)
{
    public async Task<AuditLogPage> ListAsync(int page, int pageSize, string? query, CancellationToken ct)
    {
        IQueryable<Domain.Entities.AuditLog> logs = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            logs = logs.Where(x => x.ActorName.Contains(term) || x.ActorId.Contains(term) || x.ActorRole.Contains(term)
                || x.Path.Contains(term) || x.HttpMethod.Contains(term));
        }

        var totalCount = await logs.LongCountAsync(ct);
        var items = await logs.OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new AuditLogItem(x.Id, x.ActorId, x.ActorName, x.ActorRole, x.HttpMethod, x.Path, x.StatusCode, x.OccurredAtUtc))
            .ToListAsync(ct);
        return new AuditLogPage(items, page, pageSize, totalCount, (int)Math.Ceiling(totalCount / (double)pageSize));
    }
}
