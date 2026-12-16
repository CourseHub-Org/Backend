using CourseHub.BLL.Results;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Common;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult Handle<T>(Result<T> result, Func<T, IActionResult> onSuccess)
    {
        if (result.IsSuccess) return onSuccess(result.Value);
        var error = result.Error ?? Error.Unexpected();
        return StatusCode(StatusCodeFor(error.Type), new ApiResponse<object>(false, null, new ApiError(error.Code, error.Message, error.Details), HttpContext.TraceIdentifier));
    }

    protected IActionResult Handle(Result result)
    {
        if (result.IsSuccess) return Ok(new ApiResponse<object>(true, null, null, HttpContext.TraceIdentifier));
        var error = result.Error ?? Error.Unexpected();
        return StatusCode(StatusCodeFor(error.Type), new ApiResponse<object>(false, null, new ApiError(error.Code, error.Message, error.Details), HttpContext.TraceIdentifier));
    }

    public static int StatusCodeFor(ErrorType type) => type switch
    {
        ErrorType.Validation => 400, ErrorType.Unauthorized => 401, ErrorType.Forbidden => 403, ErrorType.NotFound => 404,
        ErrorType.Conflict => 409, ErrorType.PayloadTooLarge => 413, ErrorType.UnsupportedMediaType => 415,
        ErrorType.Locked => 423, ErrorType.TooManyRequests => 429, ErrorType.ServiceUnavailable => 503, _ => 500
    };

    protected IActionResult Envelope<T>(T data, int status = 200) => StatusCode(status, new ApiResponse<T>(true, data, null, HttpContext.TraceIdentifier));
}

