using CourseHub.BLL.Abstractions;
using CourseHub.DAL;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed record ResourceQuestionItem(int Id, string Text, string AuthorId, string Author, DateTime CreatedAt, int AnswerCount);
public sealed record ResourceQuestionPage(IReadOnlyList<ResourceQuestionItem> Items, int Page, int TotalPages);
public sealed record ResourceAnswerItem(int Id, string Text, string AuthorId, string Author, DateTime CreatedAt);
public sealed record ResourceAnswerPage(IReadOnlyList<ResourceAnswerItem> Items, int Page, int TotalPages);

public sealed class ResourceQuestionService(AppDbContext db, NotificationService notifications)
{
    public Task<bool> IsVisibleAsync(int resourceId, bool isAdmin, CancellationToken ct) =>
        db.Resources.AnyAsync(r => r.Id == resourceId && (isAdmin || r.Subject.IsActive), ct);

    public async Task<ResourceQuestionPage> ListAsync(int resourceId, int page, CancellationToken ct)
    {
        const int size = 15;
        var query = db.ResourceQuestions.AsNoTracking().Where(q => q.ResourceId == resourceId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(q => q.CreatedAt).ThenByDescending(q => q.Id)
            .Skip((page - 1) * size).Take(size)
            .Select(q => new ResourceQuestionItem(q.Id, q.Text, q.AuthorId, q.Author.FullName, q.CreatedAt, q.Answers.Count()))
            .ToListAsync(ct);
        return new ResourceQuestionPage(items, page, Math.Max(1, (int)Math.Ceiling(total / (double)size)));
    }

    public async Task<bool> AskAsync(int resourceId, string authorId, string text, bool isAdmin, CancellationToken ct)
    {
        var target = await db.Resources.AsNoTracking().Where(r => r.Id == resourceId && (isAdmin || r.Subject.IsActive))
            .Select(r => new { r.UploadedById, r.Title }).SingleOrDefaultAsync(ct);
        if (target is null) return false;
        db.ResourceQuestions.Add(new ResourceQuestion { ResourceId = resourceId, AuthorId = authorId,
            Text = text.Trim(), CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        await notifications.CreateAsync(target.UploadedById, authorId, NotificationKind.ResourceQuestion,
            "\u0633\u0624\u0627\u0644 \u062c\u062f\u064a\u062f \u0639\u0644\u0649 \u0645\u0644\u0641\u0643",
            $"\u062d\u062f \u0633\u0623\u0644 \u0633\u0624\u0627\u0644 \u0639\u0644\u0649 \u0645\u0644\u0641\u0643: {target.Title}", $"#file/{resourceId}", ct);
        return true;
    }

    public async Task<ResourceAnswerPage?> AnswersAsync(int resourceId, int questionId, int page, bool isAdmin, CancellationToken ct)
    {
        if (!await IsVisibleAsync(resourceId, isAdmin, ct)
            || !await db.ResourceQuestions.AnyAsync(q => q.Id == questionId && q.ResourceId == resourceId, ct)) return null;
        const int size = 20;
        var query = db.ResourceAnswers.AsNoTracking().Where(a => a.QuestionId == questionId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Skip((page - 1) * size).Take(size)
            .Select(a => new ResourceAnswerItem(a.Id, a.Text, a.AuthorId, a.Author.FullName, a.CreatedAt)).ToListAsync(ct);
        return new ResourceAnswerPage(items, page, Math.Max(1, (int)Math.Ceiling(total / (double)size)));
    }

    public async Task<bool> AnswerAsync(int resourceId, int questionId, string authorId, string text, bool isAdmin, CancellationToken ct)
    {
        if (!await IsVisibleAsync(resourceId, isAdmin, ct)
            || !await db.ResourceQuestions.AnyAsync(q => q.Id == questionId && q.ResourceId == resourceId, ct)) return false;
        var target = await db.ResourceQuestions.AsNoTracking().Where(q => q.Id == questionId)
            .Select(q => new { q.AuthorId, q.ResourceId, q.Resource.UploadedById, q.Resource.Title }).SingleAsync(ct);
        db.ResourceAnswers.Add(new ResourceAnswer { QuestionId = questionId, AuthorId = authorId,
            Text = text.Trim(), CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        var message = $"\u0641\u064a \u0625\u062c\u0627\u0628\u0629 \u062c\u062f\u064a\u062f\u0629 \u0639\u0644\u0649 \u0633\u0624\u0627\u0644\u0643 \u0641\u064a \u0645\u0644\u0641: {target.Title}";
        await notifications.CreateAsync(target.AuthorId, authorId, NotificationKind.QuestionAnswer,
            "\u0625\u062c\u0627\u0628\u0629 \u062c\u062f\u064a\u062f\u0629 \u0639\u0644\u0649 \u0633\u0624\u0627\u0644\u0643", message, $"#file/{target.ResourceId}", ct);
        await notifications.CreateAsync(target.UploadedById, authorId, NotificationKind.QuestionAnswer,
            "\u0625\u062c\u0627\u0628\u0629 \u062c\u062f\u064a\u062f\u0629 \u0639\u0644\u0649 \u0645\u0644\u0641\u0643", message, $"#file/{target.ResourceId}", ct);
        return true;
    }
}
