namespace CourseHub.Domain.Entities;

public sealed class ResourceFeedback
{
    public int ResourceId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int? Stars { get; set; }
    public bool Liked { get; set; }
    public string? Review { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Resource Resource { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
}
