using CourseHub.Domain.Enums;

namespace CourseHub.BLL.DTOs.Resources;

public sealed record ResourceUpload(string Title, string? Description, ResourceCategory Category, short? AcademicYear, int SubjectId, Stream Content, string FileName, string ContentType, long Length, int? ParentResourceId = null);
public sealed record ResourceMetadataUpdate(string Title, string? Description, ResourceCategory Category, short? AcademicYear, int SubjectId, string? ExternalUrl = null, bool? IsWebOnly = null);
public sealed record ResourceWebOnlyUpdate(bool IsWebOnly);
public sealed record ResourceUploaderDto(string Id, string FullName, string? AdminBadge = null);
public sealed record ResourceSubjectDto(int Id, string Code, string Name);
public sealed record ResourceDto(int Id, string Title, string? Description, ResourceCategory Category, short? AcademicYear, string FileName, long FileSize, DateTime UploadedAt, ResourceUploaderDto Uploader, ResourceSubjectDto Subject, string ContentType = "application/pdf", int? ParentResourceId = null, string? ExternalUrl = null, ResourceUploaderDto? ApprovedBy = null, bool IsWebOnly = false);
public sealed record DriveLinkUpload(string Title, string? Description, ResourceCategory Category, short? AcademicYear, int SubjectId, string Url, int? ParentResourceId = null);
public sealed record ResourceDownload(Stream Content, string FileName, string ContentType);
