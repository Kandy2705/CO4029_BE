using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.API.RateLimiting;
using CO4029_BE.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CO4029_BE.Facades;

[ApiController]
[Route("api/v1")]
public class ErrorLogFacade : ApiFacadeBase
{
    private readonly ErrorLogService errors;

    public ErrorLogFacade(ErrorLogService errors)
    {
        this.errors = errors;
    }

    [HttpPost("error-logs")]
    [EnableRateLimiting(RateLimitPolicies.Public)]
    [ProducesResponseType(typeof(ApiResponse<IdResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Report([FromBody] ErrorReportRequest request) =>
        ExecuteAsGuestOrUser((token, guestId) => errors.ReportAsync(request, token, guestId), "Đã ghi nhận lỗi");

    [HttpGet("admin/error-logs")]
    [ProducesResponseType(typeof(ApiResponse<PagedResponse<ErrorLogResponse>>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetLogs([FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string? source = null, [FromQuery] string? level = null, [FromQuery] bool? resolved = null,
        [FromQuery] string? search = null, [FromQuery] string? from = null, [FromQuery] string? to = null) =>
        ExecuteWithToken(token => errors.GetLogsAsync(token, page, pageSize, source, level, resolved, search, from, to),
            "Lấy nhật ký lỗi thành công");

    [HttpGet("admin/error-logs/summary")]
    [ProducesResponseType(typeof(ApiResponse<ErrorLogSummaryResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetSummary([FromQuery] string? from = null, [FromQuery] string? to = null) =>
        ExecuteWithToken(token => errors.GetSummaryAsync(token, from, to), "Lấy tổng hợp lỗi thành công");

    [HttpPatch("admin/error-logs/{id}")]
    [ProducesResponseType(typeof(ApiResponse<ErrorLogResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Update(string id, [FromBody] UpdateErrorLogRequest request) =>
        ExecuteWithToken(token => errors.UpdateAsync(token, id, request), "Cập nhật lỗi thành công");
}
