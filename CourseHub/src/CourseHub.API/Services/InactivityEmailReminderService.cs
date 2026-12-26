using CourseHub.BLL.Abstractions;
using CourseHub.DAL;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed class InactivityEmailReminderService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<InactivityEmailReminderService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var checkHours = Math.Clamp(configuration.GetValue("EmailNotifications:CheckIntervalHours", 24), 1, 168);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(checkHours));
        do
        {
            try { await SendRemindersAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Could not run the inactivity email reminder scan"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SendRemindersAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (now.Month is >= 6 and <= 9)
        {
            logger.LogDebug("Inactivity email reminders are paused from June through September");
            return;
        }
        var inactiveDays = Math.Clamp(configuration.GetValue("EmailNotifications:InactiveAfterDays", 30), 7, 365);
        var inactiveBefore = now.AddDays(-inactiveDays);
        var reminderBefore = inactiveBefore;
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var due = await db.Users.AsNoTracking()
            .Where(user => user.Email != null && user.EmailConfirmed && user.IsActive && !user.IsBanned
                && (user.LastLoginAtUtc ?? user.CreatedAt) <= inactiveBefore
                && (user.LastInactivityReminderAtUtc == null || user.LastInactivityReminderAtUtc <= reminderBefore))
            .OrderBy(user => user.LastLoginAtUtc ?? user.CreatedAt)
            .Take(50)
            .Select(user => new { user.Id, user.Email, user.FullName })
            .ToListAsync(ct);

        foreach (var user in due)
        {
            var claimedAt = DateTime.UtcNow;
            var claimed = await db.Users.Where(candidate => candidate.Id == user.Id
                    && (candidate.LastLoginAtUtc ?? candidate.CreatedAt) <= inactiveBefore
                    && (candidate.LastInactivityReminderAtUtc == null || candidate.LastInactivityReminderAtUtc <= reminderBefore))
                .ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.LastInactivityReminderAtUtc, claimedAt), ct);
            if (claimed == 0) continue;
            try
            {
                await emailSender.SendNotificationEmailAsync(user.Email!, user.FullName,
                    "وحشتنا في CourseHub 👋", "مذاكرتك مستنياك", "بقالك فترة مفتحتش CourseHub. ارجع كمّل مذاكرتك واكتشف آخر الملفات والمواد اللي اتضافت.",
                    "#home", ct);
            }
            catch (Exception ex)
            {
                await db.Users.Where(candidate => candidate.Id == user.Id && candidate.LastInactivityReminderAtUtc == claimedAt)
                    .ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.LastInactivityReminderAtUtc, (DateTime?)null), CancellationToken.None);
                logger.LogWarning(ex, "Could not send an inactivity reminder to user {UserId}", user.Id);
            }
        }
    }
}
