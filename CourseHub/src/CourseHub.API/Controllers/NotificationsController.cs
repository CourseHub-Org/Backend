using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Authorize, Route("api/notifications")]
public sealed class NotificationsController(NotificationQueryService notifications, NotificationService broadcaster, ICurrentUser user) : ApiControllerBase
{
    public sealed record ReleaseNotificationRequest(string Audience, string Delivery, string Title, string Message, string? Link, string? TargetEmail = null);

    [HttpPost("release"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> BroadcastRelease([FromBody] ReleaseNotificationRequest request, CancellationToken ct)
    {
        var audience = request.Audience?.Trim().ToLowerInvariant();
        if (audience is not ("students" or "admins" or "all" or "specific"))
            return BadRequest(new ApiResponse<object>(false, null, new ApiError("invalid_audience", "Audience must be students, admins, all, or specific."), HttpContext.TraceIdentifier));
        var delivery = request.Delivery?.Trim().ToLowerInvariant();
        if (delivery is not ("notification" or "email" or "both"))
            return BadRequest(new ApiResponse<object>(false, null, new ApiError("invalid_delivery", "Delivery must be notification, email, or both."), HttpContext.TraceIdentifier));
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 150 ||
            string.IsNullOrWhiteSpace(request.Message) || request.Message.Trim().Length > 500)
            return BadRequest(new ApiResponse<object>(false, null, new ApiError("invalid_release_notification", "Title and message are required and must fit their length limits."), HttpContext.TraceIdentifier));
        if (!string.IsNullOrWhiteSpace(request.Link) &&
            (!request.Link.StartsWith('#') && !request.Link.StartsWith('/') || request.Link.StartsWith("//", StringComparison.Ordinal)))
            return BadRequest(new ApiResponse<object>(false, null, new ApiError("invalid_notification_link", "Link must be an in-app path."), HttpContext.TraceIdentifier));

        var link = string.IsNullOrWhiteSpace(request.Link) ? null : request.Link.Trim();
        if (audience == "specific")
        {
            var targetEmail = request.TargetEmail?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(targetEmail) || targetEmail.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(targetEmail, out _))
                return BadRequest(new ApiResponse<object>(false, null, new ApiError("invalid_target_email", "Enter a valid Gmail address for the target account."), HttpContext.TraceIdentifier));

            var sent = await broadcaster.SendToEmailAsync(targetEmail, delivery, request.Title.Trim(), request.Message.Trim(), link, ct);
            if (!sent.Found)
                return NotFound(new ApiResponse<object>(false, null, new ApiError("recipient_not_found", "No account was found with this email address."), HttpContext.TraceIdentifier));
            if (!sent.Active)
                return BadRequest(new ApiResponse<object>(false, null, new ApiError("recipient_disabled", "This account is disabled or banned."), HttpContext.TraceIdentifier));
            if (delivery == "email" && !sent.EmailConfirmed)
                return BadRequest(new ApiResponse<object>(false, null, new ApiError("email_not_verified", "This account has not confirmed its email address yet."), HttpContext.TraceIdentifier));

            return Envelope(new { recipientCount = sent.RecipientCount, emailQueuedCount = sent.EmailQueuedCount, recipientName = sent.RecipientName, emailConfirmed = sent.EmailConfirmed, sender = "CourseHub" }, StatusCodes.Status201Created);
        }

        var result = await broadcaster.BroadcastReleaseAsync(audience, delivery, request.Title.Trim(), request.Message.Trim(), link, ct);
        return Envelope(new { recipientCount = result.RecipientCount, emailQueuedCount = result.EmailQueuedCount, sender = "CourseHub" }, StatusCodes.Status201Created);
    }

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
