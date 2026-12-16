using CourseHub.Domain.Enums;

namespace CourseHub.BLL.DTOs.Resources;

public sealed record ResourceUpload(string Title, string? Description, ResourceCategory Category, short? AcademicYear, int SubjectId, Stream Content, string FileName, string ContentType, long Length);
public sealed record ResourceMetadataUpdate(string Title, string? Description, ResourceCategory Category, short? AcademicYear, int SubjectId);
public sealed record ResourceUploaderDto(string Id, string FullName);
public sealed record ResourceSubjectDto(int Id, string Code, string Name);
public sealed record ResourceDto(int Id, string Title, string? Description, ResourceCategory Category, short? AcademicYear, string FileName, long FileSize, DateTime UploadedAt, ResourceUploaderDto Uploader, ResourceSubjectDto Subject, string ContentType = "application/pdf");
public sealed record ResourceDownload(Stream Content, string FileName, string ContentType);
