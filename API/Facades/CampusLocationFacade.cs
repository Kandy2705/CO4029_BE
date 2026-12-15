using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Services;
using CO4029_BE.Utils;
using Microsoft.AspNetCore.Mvc;

namespace CO4029_BE.Facades;

[ApiController]
[Route("api/v1")]
public class CampusLocationFacade : ApiFacadeBase
{
    private readonly CampusLocationService service;

    public CampusLocationFacade(CampusLocationService service)
    {
        this.service = service;
    }

    [HttpGet("buildings/{buildingId}/floors")]
    public Task<ActionResult> GetFloors(string buildingId) =>
        ExecuteWithToken(token => service.GetFloors(buildingId, token), "Lấy danh sách tầng thành công");

    [HttpPost("buildings/{buildingId}/floors")]
    public Task<ActionResult> CreateFloor(string buildingId, [FromBody] CreateFloorRequest request) =>
        ExecuteWithToken(token => service.CreateFloor(buildingId, request, token), "Tạo tầng thành công");

    [HttpGet("floors/{floorId}")]
    public Task<ActionResult> GetFloor(string floorId) =>
        ExecuteWithToken(token => service.GetFloor(floorId, token), "Lấy tầng thành công");

    [HttpPut("floors/{floorId}")]
    public Task<ActionResult> UpdateFloor(string floorId, [FromBody] UpdateFloorRequest request) =>
        ExecuteWithToken(token => service.UpdateFloor(floorId, request, token), "Cập nhật tầng thành công");

    [HttpDelete("floors/{floorId}")]
    public Task<ActionResult> DeleteFloor(string floorId) =>
        ExecuteWithToken(token => service.DeleteFloor(floorId, token), "Xóa tầng thành công");

    [HttpGet("floors/{floorId}/rooms")]
    public Task<ActionResult> GetRooms(string floorId) =>
        ExecuteWithToken(token => service.GetRooms(floorId, token), "Lấy danh sách phòng thành công");

    [HttpPost("floors/{floorId}/rooms")]
    public Task<ActionResult> CreateRoom(string floorId, [FromBody] CreateRoomRequest request) =>
        ExecuteWithToken(token => service.CreateRoom(floorId, request, token), "Tạo phòng thành công");

    [HttpGet("rooms/{roomId}")]
    public Task<ActionResult> GetRoom(string roomId) =>
        ExecuteWithToken(token => service.GetRoom(roomId, token), "Lấy phòng thành công");

    [HttpPut("rooms/{roomId}")]
    public Task<ActionResult> UpdateRoom(string roomId, [FromBody] UpdateRoomRequest request) =>
        ExecuteWithToken(token => service.UpdateRoom(roomId, request, token), "Cập nhật phòng thành công");

    [HttpDelete("rooms/{roomId}")]
    public Task<ActionResult> DeleteRoom(string roomId) =>
        ExecuteWithToken(token => service.DeleteRoom(roomId, token), "Xóa phòng thành công");
}
