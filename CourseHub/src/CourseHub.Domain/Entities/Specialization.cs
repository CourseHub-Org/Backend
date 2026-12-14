namespace CourseHub.Domain.Entities;

public sealed class Specialization
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<SubjectSpecialization> SubjectSpecializations { get; set; } = new List<SubjectSpecialization>();
    public ICollection<ApplicationUser> Users { get; set; } = new List<ApplicationUser>();
}
