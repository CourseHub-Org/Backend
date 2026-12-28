using System.Threading.Channels;
using CourseHub.BLL.Abstractions;
using CourseHub.DAL;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public interface INotificationEmailQueue
{
    void Enqueue(int notificationId);
    void EnqueueEmail(string email, string fullName, string title, string message, string? link);
    IAsyncEnumerable<NotificationEmailWork> ReadAllAsync(CancellationToken cancellationToken);
}

public sealed record NotificationEmailWork(int? NotificationId, string? Email = null, string? FullName = null,
    string? Title = null, string? Message = null, string? Link = null);

public sealed class NotificationEmailQueue : INotificationEmailQueue
{
    private readonly Channel<NotificationEmailWork> _channel = Channel.CreateUnbounded<NotificationEmailWork>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });

    public void Enqueue(int notificationId) => Enqueue(new NotificationEmailWork(notificationId));

    public void EnqueueEmail(string email, string fullName, string title, string message, string? link) =>
        Enqueue(new NotificationEmailWork(null, email, fullName, title, message, link));

    private void Enqueue(NotificationEmailWork work)
    {
        if (!_channel.Writer.TryWrite(work))
            throw new InvalidOperationException("The notification email queue is not accepting work.");
    }

    public IAsyncEnumerable<NotificationEmailWork> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

public sealed class NotificationEmailWorker(
    INotificationEmailQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<NotificationEmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var work in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await SendAsync(work, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not send notification email work item {NotificationId}", work.NotificationId);
            }
        }
    }

    private async Task SendAsync(NotificationEmailWork work, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        if (work.NotificationId is null)
        {
            if (string.IsNullOrWhiteSpace(work.Email)) return;
            await emailSender.SendNotificationEmailAsync(work.Email, work.FullName ?? "", work.Title ?? "إشعار من CourseHub",
                work.Title ?? "إشعار من CourseHub", work.Message ?? "", work.Link, ct);
            logger.LogInformation("Sent release email notification to {Email}", work.Email);
            return;
        }

        var notificationId = work.NotificationId.Value;
        var data = await (from notification in db.Notifications.AsNoTracking()
            join user in db.Users.AsNoTracking() on notification.RecipientId equals user.Id
            where notification.Id == notificationId
            select new
            {
                notification.Kind,
                notification.Title,
                notification.Message,
                notification.Link,
                user.Email,
                user.FullName,
                user.EmailConfirmed,
                user.IsActive,
                user.IsBanned
            }).SingleOrDefaultAsync(ct);

        if (data is null || string.IsNullOrWhiteSpace(data.Email) || !data.IsActive || data.IsBanned)
        {
            logger.LogWarning("Email notification skipped because recipient for notification {NotificationId} has no active deliverable address", notificationId);
            return;
        }
        if (!data.EmailConfirmed)
        {
            logger.LogInformation("Email notification skipped because recipient for notification {NotificationId} has not confirmed their address", notificationId);
            return;
        }

        await emailSender.SendNotificationEmailAsync(data.Email, data.FullName,
            $"[CourseHub] {data.Title}", data.Title, data.Message, data.Link, ct);
        logger.LogInformation("Sent {Kind} email notification for notification {NotificationId}", data.Kind, notificationId);
    }
}
