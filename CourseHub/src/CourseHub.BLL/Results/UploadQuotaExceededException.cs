namespace CourseHub.BLL.Results;

public sealed class UploadQuotaExceededException : Exception
{
    public UploadQuotaExceededException() : base("The per-user upload quota was exceeded.") { }
}
