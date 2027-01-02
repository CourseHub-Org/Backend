using CourseHub.BLL.DTOs.Catalog;
using CourseHub.BLL.DTOs.Auth;
using CourseHub.BLL.DTOs.Common;
using CourseHub.BLL.DTOs.Resources;
using CourseHub.BLL.Results;
using CourseHub.Domain.Entities;
using CourseHub.Domain.Enums;

namespace CourseHub.BLL.Abstractions;

public interface ICurrentUser
{
    string? UserId { get; }
    string? Role { get; }
    bool IsAuthenticated { get; }
    bool IsAdmin { get; }
    bool IsCohortAdmin { get; }
    short? EnrollmentYear { get; }
    byte? SuggestedLevel { get; }
}

public interface IFileStorage
{
    Task<string> SaveAsync(Stream content, string relativeName, CancellationToken ct);
    Task<Stream> OpenReadAsync(string relativePath, CancellationToken ct);
    Task<bool> ExistsAsync(string relativePath, CancellationToken ct);
    Task DeleteAsync(string relativePath, CancellationToken ct);
}

public interface ITokenService
{
    string CreateAccessToken(ApplicationUser user, string role, out DateTime expiresAtUtc, TimeSpan? lifetime = null);
    (string Raw, string Hash) CreateRefreshToken();
    string Hash(string raw);
}

public interface IEmailSender
{
    Task SendRegistrationCodeAsync(string email, string fullName, string code, CancellationToken ct);
    Task SendPasswordResetCodeAsync(string email, string fullName, string code, CancellationToken ct);
    Task SendContactMessageAsync(string name, string email, string subject, string message, CancellationToken ct);
    Task SendNotificationEmailAsync(string email, string fullName, string subject, string title, string message, string? link, CancellationToken ct);
}

public interface IAdminService
{
    Task<Result<UserDto>> CreateCohortAdminAsync(CreateCohortAdminRequest request, CancellationToken ct);
    Task<Result<ManagedStudentDto>> CreateVerifiedStudentAsync(CreateVerifiedStudentRequest request, CancellationToken ct);
    Task<Result<UserDto>> PromoteStudentToCohortAdminAsync(PromoteCohortAdminRequest request, CancellationToken ct);
    Task<Result> DemoteCohortAdminAsync(string adminId, CancellationToken ct);
    Task<Result> PromoteCohortAdminToSystemAdminAsync(string adminId, CancellationToken ct);
    Task<Result> DemoteSystemAdminToCohortAdminAsync(string adminId, CancellationToken ct);
    Task<Result<IReadOnlyList<UserDto>>> ListCohortAdminsAsync(CancellationToken ct);
    Task<Result<IReadOnlyList<ManagedStudentDto>>> ListStudentsAsync(short? enrollmentYear, CancellationToken ct);
    Task<Result<IReadOnlyList<UnverifiedAccountDto>>> ListUnverifiedAccountsAsync(CancellationToken ct);
    Task<Result> VerifyUnverifiedAccountAsync(string userId, CancellationToken ct);
    Task<Result> DeleteUnverifiedAccountAsync(string userId, CancellationToken ct);
    Task<Result<IReadOnlyList<BlockedRegistrationEmailDto>>> ListBlockedRegistrationEmailsAsync(CancellationToken ct);
    Task<Result> ReleaseBlockedRegistrationEmailAsync(string email, CancellationToken ct);
    Task<Result<ManagedStudentDto>> GetStudentAsync(string studentId, CancellationToken ct);
    Task<Result> SetStudentActiveAsync(string studentId, bool isActive, CancellationToken ct);
    Task<Result> SetStudentBanAsync(string studentId, bool isBanned, bool banIp, CancellationToken ct);
    Task<Result> DeleteStudentAsync(string studentId, CancellationToken ct);
}

public interface IProfileService
{
    Task<Result<PublicProfileDto>> GetAsync(string userId, CancellationToken ct);
    Task<Result<UploadQuotaDto>> GetUploadQuotaAsync(string userId, CancellationToken ct);
}

public interface IAuthService
{
    Task<Result<RegistrationEmailCodeResponse>> RegisterAsync(RegisterRequest request, string? ip, CancellationToken ct);
    Task<Result<AuthSession>> VerifyRegistrationEmailAsync(RegistrationEmailCodeRequest request, string? ip, CancellationToken ct);
    Task<Result<RegistrationEmailCodeResponse>> ResendRegistrationEmailCodeAsync(RegistrationEmailRequest request, string? ip, CancellationToken ct);
    Task<Result<PasswordResetCodeResponse>> ForgotPasswordAsync(ForgotPasswordRequest request, string? ip, CancellationToken ct);
    Task<Result> ResetPasswordAsync(ResetPasswordRequest request, string? ip, CancellationToken ct);
    Task<Result<AuthSession>> LoginAsync(LoginRequest request, string? ip, CancellationToken ct);
    Task<Result<GoogleSignInOutcome>> GoogleLoginAsync(GoogleIdentity identity, string? ip, CancellationToken ct, bool rememberMe = false);
    Task<Result<AuthSession>> CompleteGoogleRegistrationAsync(GoogleIdentity identity, GoogleStudentProfileRequest request, string? ip, CancellationToken ct, bool rememberMe = false);
    Task<Result<AuthSession>> RefreshAsync(string? rawToken, CancellationToken ct);
    Task<Result> LogoutAsync(string userId, string? refreshToken, CancellationToken ct);
    Task<Result> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken ct);
    Task<Result<UserDto>> MeAsync(string userId, CancellationToken ct);
}

public interface ISpecializationService
{
    Task<Result<IReadOnlyList<SpecializationDto>>> ListAsync(bool includeInactive, CancellationToken ct);
    Task<Result<SpecializationDto>> CreateAsync(SpecializationRequest request, CancellationToken ct);
    Task<Result<SpecializationDto>> UpdateAsync(int id, SpecializationRequest request, CancellationToken ct);
    Task<Result> DeleteAsync(int id, CancellationToken ct);
}

public interface ISubjectService
{
    Task<Result<IReadOnlyList<SubjectDto>>> ListAsync(byte? level, byte? semester, int? specializationId, bool includeInactive, CancellationToken ct);
    Task<Result<SubjectDto>> GetAsync(int id, bool isAdmin, CancellationToken ct);
    Task<Result<SubjectDto>> CreateAsync(SubjectRequest request, CancellationToken ct);
    Task<Result<SubjectDto>> UpdateAsync(int id, SubjectRequest request, CancellationToken ct);
    Task<Result<SubjectDeleteOutcome>> DeleteAsync(int id, CancellationToken ct);
}

public interface IResourceService
{
    Task<Result<IReadOnlyList<ResourceDto>>> ListRelatedAsync(int id, bool isAdmin, CancellationToken ct);
    Task<Result<PagedResult<ResourceDto>>> ListBySubjectAsync(int subjectId, string? order, int page, int pageSize, bool isAdmin, CancellationToken ct);
    Task<Result<PagedResult<ResourceDto>>> SearchAsync(string? query, string? order, int? subjectId, string? category, int page, int pageSize, bool isAdmin, CancellationToken ct);
    Task<Result<ResourceDto>> GetAsync(int id, bool isAdmin, CancellationToken ct);
    Task<Result<ResourceDto>> UploadAsync(ResourceUpload request, CancellationToken ct);
    Task<Result<ResourceDto>> AddDriveLinkAsync(DriveLinkUpload request, CancellationToken ct);
    Task<Result<ResourceDto>> PublishUploadAsync(ResourceUpload request, string authorId, string? approvedById, CancellationToken ct);
    Task<Result<ResourceDto>> PublishDriveLinkAsync(DriveLinkUpload request, string authorId, string? approvedById, CancellationToken ct);
    Task<Result<ResourceDto>> UpdateMetadataAsync(int id, ResourceMetadataUpdate request, CancellationToken ct);
    Task<Result<ResourceDto>> ReplaceStoredFileAsync(int id, Stream content, string fileName, string contentType, long length, CancellationToken ct);
    Task<Result<ResourceDto>> SetWebOnlyAsync(int id, bool isWebOnly, CancellationToken ct);
    Task<Result<ResourceDownload>> DownloadAsync(int id, bool isAdmin, CancellationToken ct, bool inline = false);
    Task<Result> DeleteAsync(int id, CancellationToken ct);
}

public interface IFileTypeService
{
    Task<Result<IReadOnlyList<FileTypeDto>>> ListAsync(CancellationToken ct);
    Task<Result<FileTypeDto>> CreateAsync(FileTypeRequest request, CancellationToken ct);
    Task<Result<FileTypeDto>> UpdateAsync(int id, FileTypeRequest request, CancellationToken ct);
    Task<Result> DeleteAsync(int id, CancellationToken ct);
}
