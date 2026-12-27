using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Authorize, Route("api/resource-changes")]
public sealed class ResourceChangesController(ResourceChangeQueue queue, ICurrentUser user, IFileStorage storage) : ApiControllerBase
{
    public sealed record ReviewInput(bool Approve, string? Reason);

    [HttpGet("mine")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        var rows = await queue.ListMineAsync(user.UserId, ct);
        return Envelope(rows);
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] ChangeStatus? status = null, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, Limits.MaxPageSize);
        return Envelope(await queue.ListReviewableAsync(page, pageSize, status, ct));
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpPut("{id:int}/review")]
    public async Task<IActionResult> Review(int id, ReviewInput input, CancellationToken ct) =>
        Handle(await queue.ReviewAsync(id, input.Approve, input.Reason, ct), dto => Envelope(dto));

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpGet("{id:int}/file")]
    public async Task<IActionResult> FilePreview(int id, CancellationToken ct)
    {
        var file = await queue.GetReviewableFileAsync(id, ct);
        if (file is null || !await storage.ExistsAsync(file.Path, ct)) return NotFound();
        return File(await storage.OpenReadAsync(file.Path, ct), file.ContentType ?? "application/octet-stream", file.FileName);
    }
}
