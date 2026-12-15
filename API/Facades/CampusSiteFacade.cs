using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Services;
using CO4029_BE.Utils;
using Microsoft.AspNetCore.Mvc;

namespace CO4029_BE.Facades;

/// <summary>Campuses (sites with their ENU origin) and building entrances; Employee/Admin only.</summary>
[ApiController]
[Route("api/v1")]
public class CampusSiteFacade : ApiFacadeBase
{
    private readonly CampusSiteService campuses;
    private readonly BuildingEntranceService entrances;

    public CampusSiteFacade(CampusSiteService campuses, BuildingEntranceService entrances)
    {
        this.campuses = campuses;
        this.entrances = entrances;
    }

    [HttpGet("campuses")]
    public Task<ActionResult> GetCampuses() =>
        ExecuteWithToken(token => campuses.GetCampuses(token), "Lấy danh sách cơ sở thành công");

    [HttpGet("campuses/{campusId}")]
    public Task<ActionResult> GetCampus(string campusId) =>
        ExecuteWithToken(token => campuses.GetCampus(campusId, token), "Lấy cơ sở thành công");

    [HttpPost("campuses")]
    public Task<ActionResult> CreateCampus([FromBody] CampusRequest request) =>
        ExecuteWithToken(token => campuses.CreateCampus(request, token), "Tạo cơ sở thành công");

    [HttpPut("campuses/{campusId}")]
    public Task<ActionResult> UpdateCampus(string campusId, [FromBody] CampusRequest request) =>
        ExecuteWithToken(token => campuses.UpdateCampus(campusId, request, token), "Cập nhật cơ sở thành công");

    [HttpDelete("campuses/{campusId}")]
    public Task<ActionResult> DeleteCampus(string campusId) =>
        ExecuteWithToken(token => campuses.DeleteCampus(campusId, token), "Xóa cơ sở thành công");

    [HttpGet("buildings/{buildingId}/entrances")]
    public Task<ActionResult> GetEntrances(string buildingId) =>
        ExecuteWithToken(token => entrances.GetEntrances(buildingId, token), "Lấy danh sách lối vào thành công");

    [HttpPost("buildings/{buildingId}/entrances")]
    public Task<ActionResult> CreateEntrance(string buildingId, [FromBody] EntranceRequest request) =>
        ExecuteWithToken(token => entrances.CreateEntrance(buildingId, request, token), "Tạo lối vào thành công");

    [HttpPut("entrances/{entranceId}")]
    public Task<ActionResult> UpdateEntrance(string entranceId, [FromBody] EntranceRequest request) =>
        ExecuteWithToken(token => entrances.UpdateEntrance(entranceId, request, token), "Cập nhật lối vào thành công");

    [HttpDelete("entrances/{entranceId}")]
    public Task<ActionResult> DeleteEntrance(string entranceId) =>
        ExecuteWithToken(token => entrances.DeleteEntrance(entranceId, token), "Xóa lối vào thành công");
}
