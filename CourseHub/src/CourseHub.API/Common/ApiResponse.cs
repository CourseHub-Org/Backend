namespace CourseHub.Common;

public sealed record ApiError(string Code, string Message, IReadOnlyDictionary<string, string[]>? Details = null);
public sealed record ApiResponse<T>(bool Success, T? Data, ApiError? Error, string TraceId);
