namespace CourseHub.Domain.Entities;

public sealed class FileType
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsBuiltIn { get; set; }
    public bool IsAdminOnly { get; set; }
}
