using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Route("api/resources/{id:int}/feedback")]
public sealed class ResourceFeedbackController(IResourceFeedbackStore store, ICurrentUser user) : ApiControllerBase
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
        await store.SaveAsync(id, user.UserId, input, ct);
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
