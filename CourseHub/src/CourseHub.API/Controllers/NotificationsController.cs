using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Authorize, Route("api/notifications")]
public sealed class NotificationsController(NotificationQueryService notifications, ICurrentUser user) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 30, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 50);
        return Envelope(await notifications.ListAsync(user.UserId, page, pageSize, ct));
    }

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        if (!await notifications.MarkReadAsync(id, user.UserId, ct)) return NotFound();
        return Envelope(new { read = true });
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        await notifications.MarkAllReadAsync(user.UserId, ct);
        return Envelope(new { read = true });
    }
}
