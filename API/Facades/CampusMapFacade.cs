using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.API.RateLimiting;
using CO4029_BE.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CO4029_BE.Facades;

/// <summary>Read-only campus data for the mobile app: guests and any active, signed-in user.</summary>
[ApiController]
[Route("api/v1/campus")]
public class CampusMapFacade : ApiFacadeBase
{
    private readonly CampusMapService service;

    public CampusMapFacade(CampusMapService service)
    {
        this.service = service;
    }

    [HttpGet("map")]
    [EnableRateLimiting(RateLimitPolicies.Public)]
    [ProducesResponseType(typeof(ApiResponse<CampusMapResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> GetMap() =>
        ExecuteAsGuestOrUser((token, _) => service.GetMapAsync(token), "Lấy dữ liệu khuôn viên thành công");
}
