namespace CourseHub.Domain.Entities;

public sealed class UserUploadQuota
{
    public string UserId { get; set; } = string.Empty;
    public long UsedBytes { get; set; }
    public ApplicationUser User { get; set; } = null!;
}
