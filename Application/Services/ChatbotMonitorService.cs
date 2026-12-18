using System.Text.Json;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>The assistant's status and usage for the admin page (Admin only).</summary>
public class ChatbotMonitorService
{
    public static readonly TimeSpan StatsTimeout = TimeSpan.FromSeconds(10);

    private readonly ChatbotApiService chatbot;
    private readonly ICurrentUserResolver currentUser;

    public ChatbotMonitorService(ChatbotApiService chatbot, ICurrentUserResolver currentUser)
    {
        this.chatbot = chatbot;
        this.currentUser = currentUser;
    }

    public async Task<ChatbotStatusResponse> GetStatusAsync(string accessToken)
    {
        AuthorizeHelper.RequireAdmin(await currentUser.ResolveAsync(accessToken));
        if (!chatbot.IsConfigured)
            return new ChatbotStatusResponse { Configured = false, Error = "Backend chưa cấu hình ChatbotUrl hoặc ChatbotApiKey." };
        using var timeout = new CancellationTokenSource(StatsTimeout);
        try
        {
            var stats = await chatbot.GetStatsAsync(timeout.Token);
            return new ChatbotStatusResponse { Configured = true, Reachable = true, Stats = stats };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            var status = (ex as HttpRequestException)?.StatusCode;
            return new ChatbotStatusResponse
            {
                Configured = true,
                Reachable = false,
                Error = ex is TaskCanceledException
                    ? "Dịch vụ trợ lý không phản hồi trong 10 giây."
                    : $"Không đọc được số liệu của dịch vụ trợ lý{(status is null ? "" : $" (mã {(int)status})")}.",
            };
        }
    }
}
