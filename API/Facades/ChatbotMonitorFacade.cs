using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace CO4029_BE.Facades;

/// <summary>Status and usage of the assistant (language model, embeddings, rate limits) for the admin page.</summary>
[ApiController]
[Route("api/v1")]
public class ChatbotMonitorFacade : ApiFacadeBase
{
    private readonly ChatbotMonitorService monitor;

    public ChatbotMonitorFacade(ChatbotMonitorService monitor)
    {
        this.monitor = monitor;
    }

    [HttpGet("admin/chatbot/status")]
    [ProducesResponseType(typeof(ApiResponse<ChatbotStatusResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<ActionResult> GetStatus() =>
        ExecuteWithToken(token => monitor.GetStatusAsync(token), "Lấy trạng thái trợ lý thành công");
}
