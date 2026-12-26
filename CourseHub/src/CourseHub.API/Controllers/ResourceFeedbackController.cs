using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.Services;
using CourseHub.DAL;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Route("api/resources/{id:int}/feedback")]
public sealed class ResourceFeedbackController(IResourceFeedbackStore store, ICurrentUser user, AppDbContext db, NotificationService notifications) : ApiControllerBase
{
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        if (!await store.ResourceExistsAsync(id, user.IsAdmin, ct)) return NotFound();
        return Envelope(await store.GetAsync(id, user.UserId, ct));
    }

    [Authorize, HttpPut]
    public async Task<IActionResult> Save(int id, [FromBody] FeedbackInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        if (input.Stars is < 1 or > 5 || input.Review?.Length > 1000 ||
            (!string.IsNullOrWhiteSpace(input.Review) && input.Stars == null) ||
            (input.Stars == null && !input.Liked))
            return BadRequest();
        if (!await store.ResourceExistsAsync(id, user.IsAdmin, ct)) return NotFound();
        if (input.Liked && await store.IsOwnerAsync(id, user.UserId, ct))
            return BadRequest(new { success = false, error = new { code = "self_like", message = "مينفعش تعمل لايك لملفك." } });
        var target = await db.Resources.AsNoTracking().Where(r => r.Id == id)
            .Select(r => new { r.UploadedById, r.Title }).SingleAsync(ct);
        var previous = await db.ResourceFeedback.AsNoTracking().Where(f => f.ResourceId == id && f.UserId == user.UserId)
            .Select(f => new { f.Liked, f.Review, f.Stars }).SingleOrDefaultAsync(ct);
        var newLike = input.Liked && previous?.Liked != true;
        var newReview = !string.IsNullOrWhiteSpace(input.Review) &&
            !string.Equals(input.Review.Trim(), previous?.Review?.Trim(), StringComparison.Ordinal);
        var newRating = input.Stars.HasValue && previous?.Stars != input.Stars;
        await store.SaveAsync(id, user.UserId, input, ct);
        if (newLike || newReview || newRating)
        {
            var actions = new List<string>();
            if (newLike) actions.Add("\u0644\u0627\u064a\u0643 \u062c\u062f\u064a\u062f");
            if (newRating) actions.Add("\u062a\u0642\u064a\u064a\u0645 \u062c\u062f\u064a\u062f");
            if (newReview) actions.Add("\u062a\u0639\u0644\u064a\u0642 \u062c\u062f\u064a\u062f");
            await notifications.CreateAsync(target.UploadedById, user.UserId, NotificationKind.ResourceFeedback,
                "\u062a\u0641\u0627\u0639\u0644 \u062c\u062f\u064a\u062f \u0639\u0644\u0649 \u0645\u0644\u0641\u0643", $"\u0648\u0635\u0644 {string.Join(" \u0648", actions)} \u0644\u0645\u0644\u0641\u0643: {target.Title}", $"#file/{id}", ct);
        }
        return Envelope(await store.GetAsync(id, user.UserId, ct));
    }

    [Authorize, HttpDelete]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        if (!await store.ResourceExistsAsync(id, user.IsAdmin, ct)) return NotFound();
        await store.DeleteAsync(id, user.UserId, ct);
        return Envelope(await store.GetAsync(id, user.UserId, ct));
    }
}
