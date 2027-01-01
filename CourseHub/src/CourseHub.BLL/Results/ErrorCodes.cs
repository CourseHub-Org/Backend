namespace CourseHub.BLL.Results;

public static class ErrorCodes
{
    public const string ValidationFailed = "validation_failed", InvalidCredentials = "invalid_credentials", AccountDisabled = "account_disabled", LockedOut = "locked_out";
    public const string RefreshTokenInvalid = "refresh_token_invalid", Unauthorized = "unauthorized", Forbidden = "forbidden", EmailTaken = "email_taken", StudentCodeTaken = "student_code_taken";
    public const string SpecializationNotFound = "specialization_not_found", SpecializationCodeTaken = "specialization_code_taken", SpecializationInUse = "specialization_in_use";
    public const string FileTypeNotFound = "file_type_not_found", FileTypeCodeTaken = "file_type_code_taken", FileTypeInUse = "file_type_in_use";
    public const string SubjectNotFound = "subject_not_found", SubjectCodeTaken = "subject_code_taken", ResourceNotFound = "resource_not_found", DuplicateResource = "duplicate_resource";
    public const string DuplicateResourceTitle = "duplicate_resource_title";
    public const string FileRequired = "file_required", FileTooLarge = "file_too_large", UnsupportedFileType = "unsupported_file_type", InvalidPdfSignature = "invalid_pdf_signature", FileMissing = "file_missing";
    public const string InvalidSortOrder = "invalid_sort_order", NotFound = "not_found", RateLimited = "rate_limited", InternalError = "internal_error";
}
