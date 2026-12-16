namespace CourseHub.BLL.DTOs.Auth;

public sealed record RegisterRequest(string FullName, string Email, string Password, string StudentCode, short EnrollmentYear, int SpecializationId);
public sealed record RegistrationEmailCodeRequest(string Email, string Code);
public sealed record RegistrationEmailRequest(string Email);
public sealed record RegistrationEmailCodeResponse(string Email, int ExpiresInSeconds);
public sealed record LoginRequest(string Email, string Password);
public sealed record GoogleIdentity(string Subject, string Email, string FullName);
public sealed record GoogleSignInRequest(string IdToken);
public sealed record GoogleStudentRegistrationRequest(string IdToken, string StudentCode, short EnrollmentYear, int SpecializationId);
public sealed record GoogleStudentProfileRequest(string StudentCode, short EnrollmentYear, int SpecializationId);
public sealed record GoogleSignInOutcome(bool RegistrationRequired, string? Email, string? FullName, AuthSession? Session);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record SpecializationSummary(int Id, string Name, string Code);
public sealed record UserDto(string Id, string FullName, string Email, string Role, string? StudentCode, short? EnrollmentYear, int? SuggestedLevel, SpecializationSummary? Specialization, string? AdminScope = null, int UploadedFileCount = 0, bool HasPassword = true);
public sealed record CreateCohortAdminRequest(string FullName, string Email, string Password, string StudentCode, short EnrollmentYear, int SpecializationId);
public sealed record ManagedStudentDto(string Id, string FullName, string Email, string StudentCode, short EnrollmentYear, int SuggestedLevel, bool IsActive, int UploadedFileCount, SpecializationSummary? Specialization);
public sealed record AuthResponse(string AccessToken, DateTime ExpiresAtUtc, UserDto User);
public sealed record AuthSession(AuthResponse Response, string RefreshToken, DateTime RefreshExpiresAtUtc);
