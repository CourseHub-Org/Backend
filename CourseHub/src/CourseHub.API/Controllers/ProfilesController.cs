using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CourseHub.Controllers;

[ApiController]
[Route("api/profiles")]
public sealed class ProfilesController(IProfileService service) : ApiControllerBase
{
    [AllowAnonymous, HttpGet("{userId}")]
    public async Task<IActionResult> Get(string userId, CancellationToken ct) =>
        Handle(await service.GetAsync(userId, ct), profile => Envelope(profile));

    [Authorize, HttpGet("me/upload-quota")]
    public async Task<IActionResult> GetMyUploadQuota(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();
        return Handle(await service.GetUploadQuotaAsync(userId, ct), quota => Envelope(quota));
    }
}
