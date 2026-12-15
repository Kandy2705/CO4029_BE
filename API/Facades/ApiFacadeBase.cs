using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Application.Exceptions;
using CO4029_BE.Utils;
using Microsoft.AspNetCore.Mvc;

namespace CO4029_BE.Facades;

/// <summary>
/// Shared exception → status mapping: 400 ArgumentException, 401 UnauthorizedAccessException,
/// 403 ForbiddenAccessException, 404 KeyNotFoundException, 409 InvalidOperationException, anything else 500
/// (recorded in error_log, details never returned). 429 is answered by the rate limiter.
/// </summary>
public abstract class ApiFacadeBase : Controller
{
    protected async Task<ActionResult> Execute<T>(Func<Task<T>> action, string message)
    {
        try
        {
            return Ok(ApiResponse<T>.Ok(await action(), message));
        }
        catch (Exception ex)
        {
            return HandleException(ex);
        }
    }

    protected Task<ActionResult> ExecuteWithToken<T>(Func<string, Task<T>> action, string message)
        => Execute(async () => await action(await AccessToken.GetAccessToken(HttpContext)), message);

    /// <summary>For guest-accessible routes: the token is null without an Authorization header.</summary>
    protected Task<ActionResult> ExecuteAsGuestOrUser<T>(Func<string?, string?, Task<T>> action, string message)
        => Execute(() => action(AccessToken.GetOptionalAccessToken(HttpContext), GuestIdentity.FromRequest(HttpContext)),
            message);

    protected ActionResult HandleException(Exception exception)
    {
        switch (exception)
        {
            case ArgumentException:
                return BadRequest(ApiResponse<object?>.Fail(exception.Message, "BAD_REQUEST"));
            case UnauthorizedAccessException:
                return Unauthorized(ApiResponse<object?>.Fail(exception.Message, "UNAUTHORIZED"));
            case ForbiddenAccessException:
                return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object?>.Fail(exception.Message, "FORBIDDEN"));
            case KeyNotFoundException:
                return NotFound(ApiResponse<object?>.Fail(exception.Message, "NOT_FOUND"));
            case InvalidOperationException:
                return Conflict(ApiResponse<object?>.Fail(exception.Message, "CONFLICT"));
            default:
                return InternalError(exception);
        }
    }

    /// <summary>Logs the exception, records it in error_log (best-effort) and answers a generic 500.</summary>
    protected ActionResult InternalError(Exception exception)
    {
        HttpContext.RequestServices.GetService<ILoggerFactory>()?.CreateLogger(GetType())
            .LogError(exception, "Unexpected error in {Method} {Path}", Request.Method, Request.Path);
        RecordUnexpectedError(HttpContext, exception);
        return StatusCode(StatusCodes.Status500InternalServerError,
            ApiResponse<object?>.Fail("Đã xảy ra lỗi nội bộ.", "INTERNAL_ERROR"));
    }

    /// <summary>Records an unexpected error in error_log; usable from facades that keep their own catch blocks.</summary>
    public static void RecordUnexpectedError(HttpContext context, Exception exception)
    {
        try
        {
            var services = context.RequestServices;
            var template = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
            var route = template != null ? "/" + template.TrimStart('/') : context.Request.Path.Value;
            _ = services.GetService<IErrorLogWriter>()?.RecordApiErrorAsync(exception, $"{context.Request.Method} {route}");
        }
        catch
        {
            // Recording an error must never turn into another error.
        }
    }
}
