using System.Text.Json;
using CO4029_BE.Application.Services;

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
}
