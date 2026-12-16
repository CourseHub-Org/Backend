namespace CourseHub.BLL.Results;

public enum ErrorType { Validation, Unauthorized, Forbidden, NotFound, Conflict, PayloadTooLarge, UnsupportedMediaType, Locked, TooManyRequests, ServiceUnavailable, Unexpected }

public sealed record Error(string Code, string Message, ErrorType Type, IReadOnlyDictionary<string, string[]>? Details = null)
{
    public static Error Validation(IReadOnlyDictionary<string, string[]> details, string message = "One or more validation errors occurred.") => new("validation_failed", message, ErrorType.Validation, details);
    public static Error Unauthorized(string code = "unauthorized", string message = "Authentication is required.") => new(code, message, ErrorType.Unauthorized);
    public static Error Forbidden(string code = "forbidden", string message = "You are not allowed to perform this action.") => new(code, message, ErrorType.Forbidden);
    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);
    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);
    public static Error ServiceUnavailable(string code, string message) => new(code, message, ErrorType.ServiceUnavailable);
    public static Error Unexpected() => new("internal_error", "An unexpected error occurred.", ErrorType.Unexpected);
}

public class Result
{
    protected Result(bool success, Error? error) { IsSuccess = success; Error = error; }
    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public Error? Error { get; }
    public static Result Success() => new(true, null);
    public static Result Failure(Error error) => new(false, error);
    public static implicit operator Result(Error error) => Failure(error);
}

public sealed class Result<T> : Result
{
    private Result(T value) : base(true, null) => Value = value;
    private Result(Error error) : base(false, error) => Value = default!;
    public T Value { get; }
    public static Result<T> Success(T value) => new(value);
    public new static Result<T> Failure(Error error) => new(error);
    public static implicit operator Result<T>(T value) => Success(value);
    public static implicit operator Result<T>(Error error) => Failure(error);
}

