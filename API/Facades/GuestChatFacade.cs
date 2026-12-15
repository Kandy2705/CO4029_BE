using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.API.RateLimiting;
using CO4029_BE.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CO4029_BE.Facades;

[ApiController]
[Route("api/v1/guest")]
public class GuestChatFacade : ApiFacadeBase
{
    private readonly GuestChatService chat;

    public GuestChatFacade(GuestChatService chat)
    {
        this.chat = chat;
    }

    [HttpPost("chat")]
    [EnableRateLimiting(RateLimitPolicies.GuestChat)]
    [ProducesResponseType(typeof(ApiResponse<GuestChatResponse>), StatusCodes.Status200OK)]
    public Task<ActionResult> Ask([FromBody] GuestChatRequest request) =>
        ExecuteAsGuestOrUser((token, guestId) => chat.AskAsync(request, token, guestId), "Trợ lý đã trả lời");
}
