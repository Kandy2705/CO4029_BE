using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>The assistant without an account: one question, one answer, nothing stored.</summary>
public class GuestChatService
{
    public const int MaxMessageLength = 1000;

    private readonly ChatbotApiService chatbot;
    private readonly ICurrentUserResolver currentUser;

    public GuestChatService(ChatbotApiService chatbot, ICurrentUserResolver currentUser)
    {
        this.chatbot = chatbot;
        this.currentUser = currentUser;
    }

    public async Task<GuestChatResponse> AskAsync(GuestChatRequest request, string? accessToken, string? guestId)
    {
        await currentUser.ResolveOptionalAsync(accessToken);
        var message = InputValidator.RequireText(request.Message, MaxMessageLength, "message");
        // The assistant groups turns by history id; a guest without X-Guest-Id gets a one-off conversation.
        var historyId = "guest-" + (guestId ?? Guid.NewGuid().ToString());
        try
        {
            var answer = await chatbot.AskAsync(message, historyId, userId: null);
            return new GuestChatResponse
            {
                Reply = ChatboxService.ReplyText(answer),
                Navigation = ChatboxService.Navigation(answer),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new GuestChatResponse { Reply = ChatboxService.AssistantUnavailable };
        }
    }
}
