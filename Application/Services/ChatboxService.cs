using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.API.Contracts.Mappers;
using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Utils;
using Supabase;

namespace CO4029_BE.Application.Services;

public class ChatboxService
{
    private readonly IChatBoxRepository chatBoxRepository;
    private readonly IHistoryRepository historyRepository;
    private readonly IUserRepository userRepository;
    private readonly ChatbotApiService chatbotApiService;
    private readonly Client _supabaseClient;

    public ChatboxService(IChatBoxRepository chatBoxRepository
                        , IHistoryRepository historyRepository
                        , Client client
                        , IUserRepository userRepository
                        , ChatbotApiService chatbotApiService)
    {
        this.chatBoxRepository = chatBoxRepository;
        this.historyRepository = historyRepository;
        this.userRepository = userRepository;
        _supabaseClient = client;
        this.chatbotApiService = chatbotApiService;
    }

    /// <summary>Asks the chatbot service, stores the question and the reply, and returns both (question first).</summary>
    public async Task<IEnumerable<ChatboxReponse>> CreateChatbox(string accessToken, CreateChatboxRequest request)
    {
        var user = await AccessToken.GetUser(accessToken, _supabaseClient, userRepository);

        var history = await historyRepository.GetByIdAsync(request.History_id!);
        if (history == null)
            throw new KeyNotFoundException("Không tìm thấy History với ID đã cung cấp.");
        EnsureCanReadHistory(user, history);

        string reply;
        ChatNavigationResponse? navigation = null;
        try
        {
            var response = await chatbotApiService.AskAsync(request.Content!, request.History_id!, user.id);
            reply = ReplyText(response);
            navigation = Navigation(response);
        }
        catch (HttpRequestException)
        {
            reply = AssistantUnavailable;
        }

        // Both messages are kept so the conversation shows up again in the history screens.
        var now = DateTime.UtcNow;
        var question = await chatBoxRepository.CreateAsync(new Chatbox
        {
            content = request.Content, contact_person = UserSender, contact_time = now, history_id = history.id,
        });
        var answer = await chatBoxRepository.CreateAsync(new Chatbox
        {
            content = reply, contact_person = AssistantSender, contact_time = now.AddMilliseconds(1), history_id = history.id,
        });
        var answerResponse = ChatboxMapper.ToReponse(answer);
        answerResponse.Navigation = navigation;
        return new[] { ChatboxMapper.ToReponse(question), answerResponse };
    }

    /// <summary>The place the chatbot offers to guide to, or null when it offers none (or names no building).</summary>
    public static ChatNavigationResponse? Navigation(ChatbotApiResponse? response)
    {
        if (response?.navigation is not { } place || string.IsNullOrWhiteSpace(place.building))
            return null;
        return new ChatNavigationResponse
        {
            BuildingId = string.IsNullOrWhiteSpace(place.building_id) ? null : place.building_id,
            Building = place.building.Trim(),
            Room = string.IsNullOrWhiteSpace(place.room) ? null : place.room.Trim(),
            Label = string.IsNullOrWhiteSpace(place.label) ? place.building.Trim() : place.label.Trim(),
        };
    }

    public const string UserSender = "User";
    public const string AssistantSender = "Assistant";
    public const string AssistantUnavailable = "Trợ lý tạm thời không phản hồi. Bạn vui lòng thử lại sau.";

    /// <summary>The reply text of the chatbot service: content is {role, content}, a plain string, or a list of such.</summary>
    public static string ReplyText(ChatbotApiResponse? response)
    {
        if (response?.content is not { } content)
            return AssistantUnavailable;

        switch (content.ValueKind)
        {
            case System.Text.Json.JsonValueKind.String:
                return content.GetString() is { Length: > 0 } text ? text : AssistantUnavailable;
            case System.Text.Json.JsonValueKind.Object:
                return content.TryGetProperty("content", out var inner) && inner.ValueKind == System.Text.Json.JsonValueKind.String
                       && inner.GetString() is { Length: > 0 } value
                    ? value
                    : AssistantUnavailable;
            case System.Text.Json.JsonValueKind.Array:
                var parts = content.EnumerateArray()
                    .Select(item => ReplyText(new ChatbotApiResponse(response.type, item)))
                    .Where(part => part != AssistantUnavailable)
                    .ToList();
                return parts.Count > 0 ? string.Join("\n", parts) : AssistantUnavailable;
            default:
                return AssistantUnavailable;
        }
    }

    public async Task<IEnumerable<ChatboxReponse>> GetAllChatboxes(string accessToken)
    {
        var user = await AccessToken.GetUser(accessToken, _supabaseClient, userRepository);

        IEnumerable<Chatbox> chatboxes;
        if (AuthorizeHelper.AuthorizeForEmployee(user))
        {
            chatboxes = await chatBoxRepository.GetAllAsync();
        }
        else
        {
            var histories = await historyRepository.GetHistorysByUserId(user.id);
            chatboxes = await chatBoxRepository.GetChatboxesByHistoryIds(
                histories.Where(history => history.id != null).Select(history => history.id!));
        }

        return chatboxes.Select(c => ChatboxMapper.ToReponse(c));
    }

    public async Task<ChatboxReponse> GetChatboxById(string accessToken, string chatboxId)
    {
        var user = await AccessToken.GetUser(accessToken, _supabaseClient, userRepository);
        
        var chatbox = await chatBoxRepository.GetByIdAsync(chatboxId);
        if (chatbox == null)
            throw new KeyNotFoundException("Không tìm thấy Chatbox với ID đã cung cấp.");

        var history = await historyRepository.GetByIdAsync(chatbox.history_id!);
        if (history == null)
            throw new KeyNotFoundException("Không tìm thấy History của Chatbox.");
        EnsureCanReadHistory(user, history);
        
        return ChatboxMapper.ToReponse(chatbox);
    }

    public async Task<IEnumerable<ChatboxReponse>> GetAllChatboxesByHistory(string accessToken, string historyId)
    {
        var user = await AccessToken.GetUser(accessToken, _supabaseClient, userRepository);

        var history = await historyRepository.GetByIdAsync(historyId);
        if (history == null)
            throw new KeyNotFoundException("Không tìm thấy History với ID đã cung cấp.");
        EnsureCanReadHistory(user, history);

        var chatboxes = await chatBoxRepository.GetChatboxesByHistoryId(historyId);
        
        return chatboxes.Select(c => ChatboxMapper.ToReponse(c));
    }

    public async Task<bool> DeleteChatbox(string accessToken ,string chatboxId)
    {
        var user = await AccessToken.GetUser(accessToken, _supabaseClient, userRepository);
        
        var chatbox = await chatBoxRepository.GetByIdAsync(chatboxId);

        if (chatbox == null)
        {
            throw new KeyNotFoundException("Không tìm thấy Chatbox với ID đã cung cấp.");
        }
        
        var history = await historyRepository.GetByIdAsync(chatbox.history_id!);

        if (history == null)
        {
            throw new KeyNotFoundException("Không tìm thấy History với ID đã cung cấp.");
        }
        if (user.id != history.user_id && !AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền này");
        }
        
        await chatBoxRepository.DeleteAsync(chatbox.id!);

        return true;
    }

    public async Task<bool> DeleteHistory(string accessToken, string historyId)
    {
        var user = await AccessToken.GetUser(accessToken, _supabaseClient, userRepository);

        var history = await historyRepository.GetByIdAsync(historyId);

        if (history == null)
        {
            throw new KeyNotFoundException("Không tìm thấy History với ID đã cung cấp");
        }

        if (user.id != history.user_id && !AuthorizeHelper.AuthorizeForEmployee(user))
            throw new UnauthorizedAccessException("Bạn không có quyền xóa history này");

        await chatBoxRepository.DeleteByHistoryId(historyId);
        
        await historyRepository.DeleteAsync(historyId);

        return true;
    }

    private static void EnsureCanReadHistory(User user, History history)
    {
        if (user.id != history.user_id && !AuthorizeHelper.AuthorizeForEmployee(user))
            throw new UnauthorizedAccessException("Bạn không có quyền truy cập lịch sử trò chuyện này.");
    }
}
