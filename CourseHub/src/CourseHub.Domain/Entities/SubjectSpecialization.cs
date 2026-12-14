namespace CourseHub.Domain.Entities;

public sealed class SubjectSpecialization
{
    public int SubjectId { get; set; }
    public int SpecializationId { get; set; }
    public byte Level { get; set; }
    public byte Semester { get; set; }
    public Subject Subject { get; set; } = null!;
    public Specialization Specialization { get; set; } = null!;
}
