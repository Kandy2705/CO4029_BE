using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace CO4029_BE.Facades;

/// <summary>Review before publishing: building changes proposed by Employees.</summary>
[ApiController]
[Route("api/v1/change-requests")]
public class ChangeRequestFacade : ApiFacadeBase
{
    private readonly ChangeRequestService requests;

    public ChangeRequestFacade(ChangeRequestService requests)
    {
        this.requests = requests;
    }

    [HttpGet("")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<ChangeRequestResponse>>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetRequests([FromQuery] string? status = null) =>
        ExecuteWithToken(token => requests.GetAsync(token, status), "Lấy danh sách yêu cầu thay đổi thành công");

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(ApiResponse<ChangeRequestResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetRequest(string id) =>
        ExecuteWithToken(token => requests.GetByIdAsync(token, id), "Lấy yêu cầu thay đổi thành công");

    [HttpPost("{id}/review")]
    [ProducesResponseType(typeof(ApiResponse<ChangeRequestResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Review(string id, [FromBody] ReviewRequest request) =>
        ExecuteWithToken(token => requests.ReviewAsync(token, id, request), "Đã xét duyệt yêu cầu thay đổi");

    [HttpPost("{id}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<ChangeRequestResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Cancel(string id) =>
        ExecuteWithToken(token => requests.CancelAsync(token, id), "Đã hủy yêu cầu thay đổi");
}
