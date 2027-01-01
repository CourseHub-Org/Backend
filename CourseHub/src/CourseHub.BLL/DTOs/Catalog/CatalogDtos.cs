namespace CourseHub.BLL.DTOs.Catalog;

public sealed record SpecializationRequest(string Name, string Code, string? Description, bool IsActive = true);
public sealed record SpecializationDto(int Id, string Name, string Code, string? Description, bool IsActive);
public sealed record SubjectSpecializationRequest(int SpecializationId, byte Level, byte Semester);
public sealed record SubjectRequest(string Code, string Name, string? Description, bool IsActive, IReadOnlyList<SubjectSpecializationRequest> Specializations);
public sealed record SubjectSpecializationDto(int SpecializationId, string Name, string Code, byte Level, byte Semester);
public sealed record SubjectDto(int Id, string Code, string Name, string? Description, bool IsActive, IReadOnlyList<SubjectSpecializationDto> Specializations);
public sealed record SubjectDeleteOutcome(string Outcome);
public sealed record FileTypeDto(int Id, string Code, string Label, int SortOrder, bool IsActive, bool IsBuiltIn, bool IsAdminOnly);
public sealed record FileTypeRequest(string Code, string Label, int SortOrder, bool IsActive, bool IsAdminOnly);
