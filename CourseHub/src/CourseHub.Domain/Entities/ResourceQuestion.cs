namespace CourseHub.Domain.Entities;

public sealed class ResourceQuestion
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public string AuthorId { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public Resource Resource { get; set; } = null!;
    public ApplicationUser Author { get; set; } = null!;
    public ICollection<ResourceAnswer> Answers { get; set; } = new List<ResourceAnswer>();
}

public sealed class ResourceAnswer
{
    public int Id { get; set; }
    public int QuestionId { get; set; }
    public string AuthorId { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public ResourceQuestion Question { get; set; } = null!;
    public ApplicationUser Author { get; set; } = null!;
}
