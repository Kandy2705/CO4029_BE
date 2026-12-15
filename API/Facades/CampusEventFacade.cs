using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.API.RateLimiting;
using CO4029_BE.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CO4029_BE.Facades;

[ApiController]
[Route("api/v1/events")]
public class CampusEventFacade : ApiFacadeBase
{
    private readonly CampusEventService events;

    public CampusEventFacade(CampusEventService events)
    {
        this.events = events;
    }

    [HttpGet("upcoming")]
    [EnableRateLimiting(RateLimitPolicies.Public)]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<CampusEventResponse>>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetUpcoming([FromQuery] string? buildingId = null, [FromQuery] int days = 30) =>
        ExecuteAsGuestOrUser((token, _) => events.GetUpcomingAsync(token, buildingId, days), "Lấy sự kiện sắp diễn ra thành công");

    [HttpGet("")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<CampusEventResponse>>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetEvents([FromQuery] string? status = null, [FromQuery] string? buildingId = null,
        [FromQuery] string? from = null, [FromQuery] string? to = null) =>
        ExecuteWithToken(token => events.GetAsync(token, status, buildingId, from, to), "Lấy danh sách sự kiện thành công");

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(ApiResponse<CampusEventResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetEvent(string id) =>
        ExecuteWithToken(token => events.GetByIdAsync(token, id), "Lấy sự kiện thành công");

    [HttpPost("")]
    [ProducesResponseType(typeof(ApiResponse<CampusEventResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Create([FromBody] CampusEventRequest request) =>
        ExecuteWithToken(token => events.CreateAsync(token, request), "Tạo sự kiện thành công");

    [HttpPut("{id}")]
    [ProducesResponseType(typeof(ApiResponse<CampusEventResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Update(string id, [FromBody] CampusEventRequest request) =>
        ExecuteWithToken(token => events.UpdateAsync(token, id, request), "Cập nhật sự kiện thành công");

    [HttpPost("{id}/submit")]
    [ProducesResponseType(typeof(ApiResponse<CampusEventResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Submit(string id) =>
        ExecuteWithToken(token => events.SubmitAsync(token, id), "Đã gửi sự kiện chờ duyệt");

    [HttpPost("{id}/review")]
    [ProducesResponseType(typeof(ApiResponse<CampusEventResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Review(string id, [FromBody] ReviewRequest request) =>
        ExecuteWithToken(token => events.ReviewAsync(token, id, request), "Đã xét duyệt sự kiện");

    [HttpDelete("{id}")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public Task<ActionResult> Delete(string id) =>
        ExecuteWithToken(token => events.DeleteAsync(token, id), "Xóa sự kiện thành công");
}
