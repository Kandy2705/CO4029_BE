using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.API.RateLimiting;
using CO4029_BE.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CO4029_BE.Facades;

/// <summary>Navigation logs from the app, the user's route history and the access statistics.</summary>
[ApiController]
[Route("api/v1")]
public class NavigationFacade : ApiFacadeBase
{
    private readonly NavigationLogService logs;
    private readonly NavigationStatisticsService statistics;

    public NavigationFacade(NavigationLogService logs, NavigationStatisticsService statistics)
    {
        this.logs = logs;
        this.statistics = statistics;
    }

    [HttpPost("navigation/logs")]
    [EnableRateLimiting(RateLimitPolicies.Public)]
    [ProducesResponseType(typeof(ApiResponse<IdResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> CreateLog([FromBody] NavigationLogRequest request) =>
        ExecuteAsGuestOrUser((token, guestId) => logs.CreateAsync(request, token, guestId), "Đã ghi nhận");

    [HttpGet("navigation/history")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<RouteHistoryItem>>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetHistory([FromQuery] int limit = 20) =>
        ExecuteWithToken(token => logs.GetHistoryAsync(token, limit), "Lấy lịch sử lộ trình thành công");

    [HttpDelete("navigation/history")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public Task<ActionResult> ClearHistory() =>
        ExecuteWithToken(token => logs.ClearHistoryAsync(token), "Đã xóa lịch sử lộ trình");

    [HttpGet("admin/statistics/navigation")]
    [ProducesResponseType(typeof(ApiResponse<NavigationStatisticsResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetStatistics([FromQuery] string? from = null, [FromQuery] string? to = null,
        [FromQuery] string? campusId = null, [FromQuery] string? buildingId = null, [FromQuery] string? platform = null) =>
        ExecuteWithToken(token => statistics.GetAsync(token, from, to, campusId, buildingId, platform),
            "Lấy thống kê truy cập thành công");

    [HttpGet("admin/navigation-logs")]
    [ProducesResponseType(typeof(ApiResponse<PagedResponse<NavigationLogResponse>>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetLogs([FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string? userId = null, [FromQuery] string? eventType = null, [FromQuery] string? buildingId = null,
        [FromQuery] string? from = null, [FromQuery] string? to = null) =>
        ExecuteWithToken(token => logs.GetLogsForAdminAsync(token, page, pageSize, userId, eventType, buildingId, from, to),
            "Lấy nhật ký lộ trình thành công");
}
