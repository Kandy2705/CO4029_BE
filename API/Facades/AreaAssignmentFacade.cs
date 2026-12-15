using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace CO4029_BE.Facades;

/// <summary>Per-area permissions of support staff.</summary>
[ApiController]
[Route("api/v1")]
public class AreaAssignmentFacade : ApiFacadeBase
{
    private readonly AreaAssignmentService assignments;

    public AreaAssignmentFacade(AreaAssignmentService assignments)
    {
        this.assignments = assignments;
    }

    [HttpGet("users/me/areas")]
    [ProducesResponseType(typeof(ApiResponse<MyAreasResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetMyAreas() =>
        ExecuteWithToken(token => assignments.GetMyAreasAsync(token), "Lấy khu vực phụ trách thành công");

    [HttpGet("admin/area-assignments")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<AreaAssignmentResponse>>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetAssignments([FromQuery] string? userId = null) =>
        ExecuteWithToken(token => assignments.GetAsync(token, userId), "Lấy danh sách phân quyền thành công");

    [HttpPost("admin/area-assignments")]
    [ProducesResponseType(typeof(ApiResponse<AreaAssignmentResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Create([FromBody] AreaAssignmentRequest request) =>
        ExecuteWithToken(token => assignments.CreateAsync(token, request), "Phân quyền khu vực thành công");

    [HttpDelete("admin/area-assignments/{id}")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public Task<ActionResult> Delete(string id) =>
        ExecuteWithToken(token => assignments.DeleteAsync(token, id), "Xóa phân quyền thành công");
}
