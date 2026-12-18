using System.Net;
using System.Text.Json;
using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.Application.Services;
using CO4029_BE.Tests.Fakes;
using Microsoft.Extensions.Configuration;

namespace CO4029_BE.Tests;

public class ChatReplyTests
{
    private static ChatbotApiResponse Reply(object content) => new("text", JsonSerializer.SerializeToElement(content));

    [Fact]
    public void ReplyText_ReadsTheAssistantMessageOfTheChatbotService()
    {
        Assert.Equal("Phòng B9-202 nằm ở tầng 2 tòa B9.",
            ChatboxService.ReplyText(Reply(new { role = "assistant", content = "Phòng B9-202 nằm ở tầng 2 tòa B9." })));
        Assert.Equal("Xin chào", ChatboxService.ReplyText(Reply("Xin chào")));
        Assert.Equal("a\nb", ChatboxService.ReplyText(Reply(new object[] { new { content = "a" }, "b" })));
    }

    [Fact]
    public void ReplyText_GivesAPoliteMessageWhenTheReplyIsEmptyOrMissing()
    {
        Assert.Equal(ChatboxService.AssistantUnavailable, ChatboxService.ReplyText(null));
        Assert.Equal(ChatboxService.AssistantUnavailable, ChatboxService.ReplyText(Reply(new { role = "assistant" })));
        Assert.Equal(ChatboxService.AssistantUnavailable, ChatboxService.ReplyText(Reply("")));
        Assert.Equal(ChatboxService.AssistantUnavailable, ChatboxService.ReplyText(new ChatbotApiResponse("text", null)));
    }

    private const string DirectionsReply = """
        {"type":"text","content":{"role":"assistant","content":"Mình sẽ dẫn bạn tới tòa B9."},
         "navigation":{"building_id":"b9-id","building":"B9","room":null,"label":"tòa B9"}}
        """;

    private sealed class Handler(string body) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    private static ChatbotApiService Chatbot(Handler handler) => new(
        new HttpClient(handler),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ChatbotUrl"] = "https://chatbot.test", ["ChatbotApiKey"] = "secret" }).Build());

    [Fact]
    public async Task Navigation_IsReadFromTheChatbotReply()
    {
        var response = await Chatbot(new Handler(DirectionsReply)).AskAsync("chỉ đường tới B9", "h1");

        var place = ChatboxService.Navigation(response);
        Assert.NotNull(place);
        Assert.Equal("b9-id", place!.BuildingId);
        Assert.Equal("B9", place.Building);
        Assert.Null(place.Room);
        Assert.Equal("tòa B9", place.Label);
        Assert.Equal("Mình sẽ dẫn bạn tới tòa B9.", ChatboxService.ReplyText(response));
    }

    [Fact]
    public void Navigation_IsNullWithoutABuilding()
    {
        Assert.Null(ChatboxService.Navigation(null));
        Assert.Null(ChatboxService.Navigation(Reply("Xin chào")));
        Assert.Null(ChatboxService.Navigation(new ChatbotApiResponse("text", null, new ChatbotNavigation("x", " ", "B9-104", "y"))));

        var room = ChatboxService.Navigation(new ChatbotApiResponse("text", null, new ChatbotNavigation(null, " B9 ", "B9-104", null)));
        Assert.Equal("B9", room!.Building);
        Assert.Equal("B9-104", room.Room);
        Assert.Equal("B9", room.Label);
        Assert.Null(room.BuildingId);
    }

    [Fact]
    public async Task GuestChat_ReturnsTheNavigationWithTheReply()
    {
        var guest = new GuestChatService(Chatbot(new Handler(DirectionsReply)), new TestBed().CurrentUser);

        var answer = await guest.AskAsync(new GuestChatRequest { Message = "chỉ đường tới B9" }, null, null);

        Assert.Equal("Mình sẽ dẫn bạn tới tòa B9.", answer.Reply);
        Assert.Equal("B9", answer.Navigation!.Building);
        var plain = await new GuestChatService(
                Chatbot(new Handler("""{"type":"text","content":{"role":"assistant","content":"B9 ở cơ sở 1."},"navigation":null}""")),
                new TestBed().CurrentUser)
            .AskAsync(new GuestChatRequest { Message = "B9 ở đâu?" }, null, null);
        Assert.Null(plain.Navigation);
    }
}
