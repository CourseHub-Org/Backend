using CourseHub.DAL;
using CourseHub.Domain.Entities;
using CourseHub.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed record ResourceReportItem(int Id, int ResourceId, string ResourceTitle, string Reporter,
    ReportReason Reason, string Details, ReportStatus Status, DateTime CreatedAt, DateTime? ReviewedAt);
public sealed record ResourceReportPage(IReadOnlyList<ResourceReportItem> Items, int Page, int PageSize, int TotalCount, int TotalPages);
public enum CreateResourceReportOutcome { Created, ResourceNotFound, Duplicate }
public enum UpdateResourceReportOutcome { Updated, NotFound, Unchanged, Conflict }

public sealed class ResourceReportService(AppDbContext db, NotificationService notifications)
{
    public async Task<CreateResourceReportOutcome> CreateAsync(int resourceId, string reporterId, ReportReason reason,
        string details, bool isAdmin, CancellationToken ct)
    {
        var target = await db.Resources.AsNoTracking().Where(r => r.Id == resourceId && (isAdmin || r.Subject.IsActive))
            .Select(r => new { r.SubjectId, r.Title }).SingleOrDefaultAsync(ct);
        if (target is null) return CreateResourceReportOutcome.ResourceNotFound;
        if (await db.ResourceReports.AnyAsync(r => r.ResourceId == resourceId && r.ReporterId == reporterId, ct))
            return CreateResourceReportOutcome.Duplicate;
        db.ResourceReports.Add(new ResourceReport { ResourceId = resourceId, ReporterId = reporterId,
            Reason = reason, Details = details.Trim(), CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        await notifications.NotifyReviewersAsync(target.SubjectId, reporterId, NotificationKind.ResourceReport,
            "\u0628\u0644\u0627\u063a \u062c\u062f\u064a\u062f \u0639\u0646 \u0645\u0644\u0641",
            $"\u0641\u064a \u0628\u0644\u0627\u063a \u062c\u062f\u064a\u062f \u0639\u0644\u0649 \u0627\u0644\u0645\u0644\u0641: {target.Title}", "#admin/changes", ct);
        return CreateResourceReportOutcome.Created;
    }

    public async Task<ResourceReportPage> ListAsync(int page, int pageSize, CancellationToken ct)
    {
        var query = db.ResourceReports.AsNoTracking();
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(r => new ResourceReportItem(r.Id, r.ResourceId, r.Resource.Title, r.Reporter.FullName,
                r.Reason, r.Details, r.Status, r.CreatedAt, r.ReviewedAt)).ToListAsync(ct);
        return new ResourceReportPage(items, page, pageSize, total, Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)));
    }

    public async Task<UpdateResourceReportOutcome> UpdateAsync(int id, ReportStatus status, string? actorId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var report = await db.ResourceReports.AsNoTracking().Where(r => r.Id == id)
            .Select(r => new { r.Status, r.ReporterId, r.ResourceId, r.Resource.Title, AuthorId = r.Resource.UploadedById })
            .SingleOrDefaultAsync(ct);
        if (report is null) return UpdateResourceReportOutcome.NotFound;
        if (report.Status == status) return UpdateResourceReportOutcome.Unchanged;
        DateTime? reviewedAt = status == ReportStatus.Pending ? null : DateTime.UtcNow;
        var updated = await db.ResourceReports.Where(r => r.Id == id && r.Status == report.Status)
            .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, status).SetProperty(r => r.ReviewedAt, reviewedAt), ct);
        if (updated == 0) return UpdateResourceReportOutcome.Conflict;
        var delta = (status == ReportStatus.Accepted ? 1 : 0) - (report.Status == ReportStatus.Accepted ? 1 : 0);
        if (delta != 0)
            await db.Users.Where(u => u.Id == report.AuthorId)
                .ExecuteUpdateAsync(update => update.SetProperty(u => u.AcceptedReportCount, u => u.AcceptedReportCount + delta), ct);
        await transaction.CommitAsync(ct);
        if (status != ReportStatus.Pending)
        {
            var result = status == ReportStatus.Accepted ? "\u0627\u062a\u0642\u0628\u0644" : "\u0627\u062a\u0631\u0641\u0636";
            await notifications.CreateAsync(report.ReporterId, actorId, NotificationKind.ResourceReport,
                "\u062a\u062d\u062f\u064a\u062b \u0639\u0644\u0649 \u0628\u0644\u0627\u063a\u0643",
                $"\u0627\u0644\u0628\u0644\u0627\u063a \u0627\u0644\u062e\u0627\u0635 \u0628\u0645\u0644\u0641 {report.Title} {result}.",
                $"#file/{report.ResourceId}", ct);
        }
        return UpdateResourceReportOutcome.Updated;
    }
}
