using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.DAL;
using CourseHub.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Controllers;

[Route("api/resources/{resourceId:int}/questions")]
public sealed class ResourceQuestionsController(AppDbContext db, ICurrentUser user) : ApiControllerBase
{
    public sealed record TextInput(string Text);

    private Task<bool> Visible(int id, CancellationToken ct) =>
        db.Resources.AnyAsync(r => r.Id == id && (user.IsAdmin || r.Subject.IsActive), ct);

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> List(int resourceId, int page = 1, CancellationToken ct = default)
    {
        if (!await Visible(resourceId, ct)) return NotFound();
        page = Math.Max(1, page);
        const int size = 15;
        var query = db.ResourceQuestions.AsNoTracking().Where(q => q.ResourceId == resourceId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(q => q.CreatedAt).ThenByDescending(q => q.Id)
            .Skip((page - 1) * size).Take(size)
            .Select(q => new { q.Id, q.Text, Author = q.Author.FullName, q.CreatedAt, AnswerCount = q.Answers.Count() }).ToListAsync(ct);
        return Envelope(new { items, page, totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)size)) });
    }

    [Authorize, HttpPost]
    public async Task<IActionResult> Ask(int resourceId, TextInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        if (string.IsNullOrWhiteSpace(input.Text) || input.Text.Trim().Length > 2000) return BadRequest();
        if (!await Visible(resourceId, ct)) return NotFound();
        db.ResourceQuestions.Add(new ResourceQuestion { ResourceId = resourceId, AuthorId = user.UserId,
            Text = input.Text.Trim(), CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        return Envelope(new { created = true }, 201);
    }

    [AllowAnonymous, HttpGet("{questionId:int}/answers")]
    public async Task<IActionResult> Answers(int resourceId, int questionId, int page = 1, CancellationToken ct = default)
    {
        if (!await Visible(resourceId, ct) || !await db.ResourceQuestions.AnyAsync(q => q.Id == questionId && q.ResourceId == resourceId, ct)) return NotFound();
        page = Math.Max(1, page);
        const int size = 20;
        var query = db.ResourceAnswers.AsNoTracking().Where(a => a.QuestionId == questionId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Skip((page - 1) * size).Take(size)
            .Select(a => new { a.Id, a.Text, Author = a.Author.FullName, a.CreatedAt }).ToListAsync(ct);
        return Envelope(new { items, page, totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)size)) });
    }

    [Authorize, HttpPost("{questionId:int}/answers")]
    public async Task<IActionResult> Answer(int resourceId, int questionId, TextInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
        if (string.IsNullOrWhiteSpace(input.Text) || input.Text.Trim().Length > 2000) return BadRequest();
        if (!await Visible(resourceId, ct) || !await db.ResourceQuestions.AnyAsync(q => q.Id == questionId && q.ResourceId == resourceId, ct)) return NotFound();
        db.ResourceAnswers.Add(new ResourceAnswer { QuestionId = questionId, AuthorId = user.UserId,
            Text = input.Text.Trim(), CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        return Envelope(new { created = true }, 201);
    }
}
