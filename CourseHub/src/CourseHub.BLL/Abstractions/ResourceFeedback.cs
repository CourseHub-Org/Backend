namespace CourseHub.BLL.Abstractions;

public sealed record FeedbackInput(int? Stars, bool Liked, string? Review);
public sealed record FeedbackSaveContext(string OwnerId, string Title, FeedbackInput? Previous);
public sealed record FeedbackEntry(string AuthorId, string Author, int? Stars, bool Liked, string? Review, DateTime UpdatedAt, bool IsMine);
public sealed record FeedbackOverview(double? Average, int RatingCount, int LikeCount, IReadOnlyList<FeedbackEntry> Entries, FeedbackInput? Mine, bool IsOwner);

public interface IResourceFeedbackStore
{
    Task<bool> ResourceExistsAsync(int resourceId, bool includeInactive, CancellationToken ct);
    Task<bool> IsOwnerAsync(int resourceId, string userId, CancellationToken ct);
    Task<FeedbackOverview> GetAsync(int resourceId, string? userId, CancellationToken ct);
    Task<FeedbackSaveContext> GetSaveContextAsync(int resourceId, string userId, CancellationToken ct);
    Task SaveAsync(int resourceId, string userId, FeedbackInput input, CancellationToken ct);
    Task DeleteAsync(int resourceId, string userId, CancellationToken ct);
}
