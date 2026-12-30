namespace CourseHub.Domain.Entities;

public enum NotificationKind { ResourceRequest, ResourceFeedback, ResourceQuestion, QuestionAnswer, ResourceReport, Release, ProfileChange }

public sealed class Notification
{
    public int Id { get; set; }
    public string RecipientId { get; set; } = string.Empty;
    public string? ActorId { get; set; }
    public NotificationKind Kind { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Link { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReadAtUtc { get; set; }
    public ApplicationUser Recipient { get; set; } = null!;
    public ApplicationUser? Actor { get; set; }
}
