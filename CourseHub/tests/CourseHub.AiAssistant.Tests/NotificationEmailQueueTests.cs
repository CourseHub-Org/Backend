using CourseHub.Services;
using Xunit;

namespace CourseHub.AiAssistant.Tests;

public sealed class NotificationEmailQueueTests
{
    [Fact]
    public async Task EnqueuedNotificationIds_AreReadInOrder()
    {
        var queue = new NotificationEmailQueue();
        using var cancellation = new CancellationTokenSource();
        await using var reader = queue.ReadAllAsync(cancellation.Token).GetAsyncEnumerator();

        queue.Enqueue(17);
        queue.Enqueue(29);

        Assert.True(await reader.MoveNextAsync());
        Assert.Equal(17, reader.Current.NotificationId);
        Assert.True(await reader.MoveNextAsync());
        Assert.Equal(29, reader.Current.NotificationId);
        cancellation.Cancel();
    }
}
