using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Route("api/leaderboard")]
public sealed class LeaderboardController(LeaderboardQueryService leaderboard, ICurrentUser user) : ApiControllerBase
{
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> List(string scope = "global", CancellationToken ct = default)
    {
        if (scope != "global" && scope != "cohort") return BadRequest();
        if (scope == "cohort" && string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        var items = await leaderboard.ListAsync(scope == "cohort", user.UserId, ct);
        if (items is null) return BadRequest();
        return Envelope(new { items });
    }
}
