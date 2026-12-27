using CourseHub.DAL;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed record NotificationItem(int Id, NotificationKind Kind, string Title, string Message,
    string? Link, DateTime CreatedAtUtc, DateTime? ReadAtUtc, string? ActorId, string? ActorName);

public sealed record NotificationPage(IReadOnlyList<NotificationItem> Items, int UnreadCount, int TotalCount,
    int Page, int PageSize, int TotalPages);

public sealed class NotificationQueryService(AppDbContext db)
{
    public async Task<NotificationPage> ListAsync(string userId, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Notifications.AsNoTracking().Where(n => n.RecipientId == userId);
        var total = await query.CountAsync(ct);
        var unreadCount = await query.CountAsync(n => n.ReadAtUtc == null, ct);
        var items = await query.OrderByDescending(n => n.CreatedAtUtc).ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(n => new NotificationItem(n.Id, n.Kind, n.Title, n.Message, n.Link, n.CreatedAtUtc, n.ReadAtUtc,
                n.ActorId, n.Actor == null ? null : n.Actor.FullName))
            .ToListAsync(ct);
        return new NotificationPage(items, unreadCount, total, page, pageSize, Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)));
    }

    public async Task<bool> MarkReadAsync(int id, string userId, CancellationToken ct)
    {
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.RecipientId == userId, ct);
        if (notification is null) return false;
        notification.ReadAtUtc ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task MarkAllReadAsync(string userId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await db.Notifications.Where(n => n.RecipientId == userId && n.ReadAtUtc == null)
            .ExecuteUpdateAsync(update => update.SetProperty(n => n.ReadAtUtc, now), ct);
    }
}
