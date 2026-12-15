using CO4029_BE.Application.Services;
using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Utils;
using Microsoft.AspNetCore.Mvc;

namespace CO4029_BE.Facades;

[ApiController]
[Route("api/v1/buildings")]
public class CampusManagementFacade : ApiFacadeBase
{
    private readonly CampusService campusService;

    public CampusManagementFacade(CampusService campusService)
    {
        this.campusService = campusService;
    }

    [HttpGet("")]
    public Task<ActionResult> GetBuildings() =>
        ExecuteWithToken(token => campusService.GetAllBuildings(token), "Lấy các tòa nhà thành công");

    [HttpGet("{buildingId}")]
    public Task<ActionResult> GetBuilding(string buildingId) =>
        ExecuteWithToken(token => campusService.GetBuildingById(buildingId, token), "Lấy tòa nhà thành công");

    /// <summary>Admin: 200 with the building. Employee: 202 with the change request waiting for review.</summary>
    [HttpPost("")]
    [ProducesResponseType(typeof(ApiResponse<BuildingReponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<ChangeRequestResponse>), StatusCodes.Status202Accepted)]
    public Task<ActionResult> CreateBuilding([FromBody] CreateBuildingRequest request) =>
        WriteBuilding(token => campusService.CreateBuilding(request, token), "Tạo tòa nhà thành công");

    /// <summary>Admin: 200 with the building. Employee: 202 with the change request waiting for review.</summary>
    [HttpPut("{buildingId}")]
    [ProducesResponseType(typeof(ApiResponse<BuildingReponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<ChangeRequestResponse>), StatusCodes.Status202Accepted)]
    public Task<ActionResult> UpdateBuilding([FromBody] UpdateBuildingRequest request, string buildingId) =>
        WriteBuilding(token => campusService.UpdateBuilding(request, token, buildingId),
            "Thay đổi thông tin tòa nhà thành công");

    [HttpDelete("{buildingId}")]
    public Task<ActionResult> DeleteBuilding(string buildingId) =>
        ExecuteWithToken(token => campusService.DeleteBuilding(buildingId, token), "Xóa thành công tòa nhà");

    [HttpGet("users/{userId}")]
    public Task<ActionResult> GetBuildingByUserId(string userId) =>
        ExecuteWithToken(token => campusService.GetBuildingsByUserId(token, userId),
            "Lấy tòa nhà theo thông tin người add");

    private async Task<ActionResult> WriteBuilding(Func<string, Task<BuildingWriteResult>> action, string message)
    {
        try
        {
            var token = await AccessToken.GetAccessToken(HttpContext);
            var result = await action(token);
            if (result.ChangeRequest != null)
                return StatusCode(StatusCodes.Status202Accepted,
                    ApiResponse<ChangeRequestResponse>.Ok(result.ChangeRequest, ChangeRequestService.SubmittedMessage));
            return Ok(ApiResponse<BuildingReponse>.Ok(result.Building!, message));
        }
        catch (Exception ex)
        {
            return HandleException(ex);
        }
    }
}
