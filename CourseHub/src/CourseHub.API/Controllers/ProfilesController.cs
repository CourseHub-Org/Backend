using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[ApiController]
[Route("api/profiles")]
public sealed class ProfilesController(IProfileService service) : ApiControllerBase
{
    [AllowAnonymous, HttpGet("{userId}")]
    public async Task<IActionResult> Get(string userId, CancellationToken ct) =>
        Handle(await service.GetAsync(userId, ct), profile => Envelope(profile));
}
