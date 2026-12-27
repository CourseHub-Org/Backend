using CourseHub.BLL.Abstractions;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.DAL.Repositories;

public sealed class ResourceFeedbackStore(AppDbContext db) : IResourceFeedbackStore
{
    public Task<bool> ResourceExistsAsync(int resourceId, bool includeInactive, CancellationToken ct) =>
        db.Resources.AnyAsync(r => r.Id == resourceId && (includeInactive || r.Subject.IsActive), ct);

    public Task<bool> IsOwnerAsync(int resourceId, string userId, CancellationToken ct) =>
        db.Resources.AnyAsync(r => r.Id == resourceId && r.UploadedById == userId, ct);

    public async Task<FeedbackOverview> GetAsync(int resourceId, string? userId, CancellationToken ct)
    {
        var query = db.ResourceFeedback.AsNoTracking().Where(x => x.ResourceId == resourceId);
        var count = await query.CountAsync(x => x.Stars != null, ct);
        var likes = await query.CountAsync(x => x.Liked, ct);
        var average = await query.AverageAsync(x => (double?)x.Stars, ct);
        var entries = await query.OrderByDescending(x => x.UpdatedAt).Take(100)
            .Select(x => new FeedbackEntry(x.UserId, x.User.FullName, x.Stars, x.Liked, x.Review, x.UpdatedAt, x.UserId == userId))
            .ToListAsync(ct);
        var mine = userId == null ? null : await query.Where(x => x.UserId == userId)
            .Select(x => new FeedbackInput(x.Stars, x.Liked, x.Review)).SingleOrDefaultAsync(ct);
        var isOwner = userId != null && await IsOwnerAsync(resourceId, userId, ct);
        return new FeedbackOverview(average, count, likes, entries, mine, isOwner);
    }

    public async Task<FeedbackSaveContext> GetSaveContextAsync(int resourceId, string userId, CancellationToken ct)
    {
        var target = await db.Resources.AsNoTracking().Where(r => r.Id == resourceId)
            .Select(r => new { r.UploadedById, r.Title }).SingleAsync(ct);
        var previous = await db.ResourceFeedback.AsNoTracking().Where(f => f.ResourceId == resourceId && f.UserId == userId)
            .Select(f => new FeedbackInput(f.Stars, f.Liked, f.Review)).SingleOrDefaultAsync(ct);
        return new FeedbackSaveContext(target.UploadedById, target.Title, previous);
    }

    public async Task SaveAsync(int resourceId, string userId, FeedbackInput input, CancellationToken ct)
    {
        var row = await db.ResourceFeedback.FindAsync([resourceId, userId], ct);
        if (row == null)
        {
            row = new ResourceFeedback { ResourceId = resourceId, UserId = userId };
            db.ResourceFeedback.Add(row);
        }
        row.Stars = input.Stars;
        row.Liked = input.Liked;
        row.Review = string.IsNullOrWhiteSpace(input.Review) ? null : input.Review.Trim();
        row.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int resourceId, string userId, CancellationToken ct)
    {
        var row = await db.ResourceFeedback.FindAsync([resourceId, userId], ct);
        if (row == null) return;
        db.ResourceFeedback.Remove(row);
        await db.SaveChangesAsync(ct);
    }
}
