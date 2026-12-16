namespace CourseHub.BLL.DTOs.Auth;

public sealed record RegisterRequest(string FullName, string Email, string Password, string StudentCode, short EnrollmentYear, int SpecializationId);
public sealed record LoginRequest(string Email, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record SpecializationSummary(int Id, string Name, string Code);
public sealed record UserDto(string Id, string FullName, string Email, string Role, string? StudentCode, short? EnrollmentYear, int? SuggestedLevel, SpecializationSummary? Specialization, string? AdminScope = null, int UploadedFileCount = 0);
public sealed record CreateCohortAdminRequest(string FullName, string Email, string Password, string StudentCode, short EnrollmentYear, int SpecializationId);
public sealed record ManagedStudentDto(string Id, string FullName, string Email, string StudentCode, short EnrollmentYear, int SuggestedLevel, bool IsActive, int UploadedFileCount, SpecializationSummary? Specialization);
public sealed record AuthResponse(string AccessToken, DateTime ExpiresAtUtc, UserDto User);
public sealed record AuthSession(AuthResponse Response, string RefreshToken, DateTime RefreshExpiresAtUtc);
