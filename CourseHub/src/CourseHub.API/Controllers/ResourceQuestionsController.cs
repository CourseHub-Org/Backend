using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Route("api/resources/{resourceId:int}/questions")]
public sealed class ResourceQuestionsController(ResourceQuestionService questions, ICurrentUser user) : ApiControllerBase
{
    public sealed record TextInput(string Text);

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> List(int resourceId, int page = 1, CancellationToken ct = default)
    {
        if (!await questions.IsVisibleAsync(resourceId, user.IsAdmin, ct)) return NotFound();
        page = Math.Max(1, page);
        return Envelope(await questions.ListAsync(resourceId, page, ct));
    }

    [Authorize, HttpPost]
    public async Task<IActionResult> Ask(int resourceId, TextInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        if (string.IsNullOrWhiteSpace(input.Text) || input.Text.Trim().Length > 2000) return BadRequest();
        if (!await questions.AskAsync(resourceId, user.UserId, input.Text, user.IsAdmin, ct)) return NotFound();
        return Envelope(new { created = true }, 201);
    }

    [AllowAnonymous, HttpGet("{questionId:int}/answers")]
    public async Task<IActionResult> Answers(int resourceId, int questionId, int page = 1, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        var result = await questions.AnswersAsync(resourceId, questionId, page, user.IsAdmin, ct);
        return result is null ? NotFound() : Envelope(result);
    }

    [Authorize, HttpPost("{questionId:int}/answers")]
    public async Task<IActionResult> Answer(int resourceId, int questionId, TextInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        if (string.IsNullOrWhiteSpace(input.Text) || input.Text.Trim().Length > 2000) return BadRequest();
        if (!await questions.AnswerAsync(resourceId, questionId, user.UserId, input.Text, user.IsAdmin, ct)) return NotFound();
        return Envelope(new { created = true }, 201);
    }
}
