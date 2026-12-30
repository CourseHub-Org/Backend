using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Authorize, Route("api/profile-changes")]
public sealed class ProfileChangesController(ProfileChangeService service, ICurrentUser user) : ApiControllerBase
{
    public sealed record ReviewInput(bool Approve, string? Reason);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] ProfileChangeRequestInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        return Handle(await service.CreateAsync(user.UserId, input, ct), dto => Envelope(dto, StatusCodes.Status201Created));
    }

    [HttpGet("mine")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        return Envelope(await service.ListMineAsync(user.UserId, ct));
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] ChangeStatus? status = null, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, Limits.MaxPageSize);
        return Envelope(await service.ListReviewableAsync(page, pageSize, status, ct));
    }

    [Authorize(Roles = Roles.Admin + "," + Roles.CohortAdmin), HttpPut("{id:int}/review")]
    public async Task<IActionResult> Review(int id, [FromBody] ReviewInput input, CancellationToken ct) =>
        Handle(await service.ReviewAsync(id, input.Approve, input.Reason, ct), dto => Envelope(dto));
}
