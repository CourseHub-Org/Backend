using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.DAL;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Controllers;

[Authorize, Route("api/notifications")]
public sealed class NotificationsController(AppDbContext db, ICurrentUser user) : ApiControllerBase
{
    public sealed record NotificationItem(int Id, NotificationKind Kind, string Title, string Message,
        string? Link, DateTime CreatedAtUtc, DateTime? ReadAtUtc, string? ActorId, string? ActorName);

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 30, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = db.Notifications.AsNoTracking().Where(n => n.RecipientId == user.UserId);
        var total = await query.CountAsync(ct);
        var unreadCount = await query.CountAsync(n => n.ReadAtUtc == null, ct);
        var items = await query.OrderByDescending(n => n.CreatedAtUtc).ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(n => new NotificationItem(n.Id, n.Kind, n.Title, n.Message, n.Link, n.CreatedAtUtc, n.ReadAtUtc, n.ActorId, n.Actor == null ? null : n.Actor.FullName))
            .ToListAsync(ct);
        return Envelope(new { items, unreadCount, totalCount = total, page, pageSize, totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)) });
    }

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.RecipientId == user.UserId, ct);
        if (notification == null) return NotFound();
        notification.ReadAtUtc ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Envelope(new { read = true });
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        await db.Notifications.Where(n => n.RecipientId == user.UserId && n.ReadAtUtc == null)
            .ExecuteUpdateAsync(update => update.SetProperty(n => n.ReadAtUtc, DateTime.UtcNow), ct);
        return Envelope(new { read = true });
    }
}
