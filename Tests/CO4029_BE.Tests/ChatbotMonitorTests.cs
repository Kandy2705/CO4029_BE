using System.Net;
using CO4029_BE.Application.Exceptions;
using CO4029_BE.Application.Services;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Tests.Fakes;
using Microsoft.Extensions.Configuration;

namespace CO4029_BE.Tests;

public class ChatbotMonitorTests
{
    private const string Stats = """{"answers":{"questions":3,"model":2},"llm":{"rate_limit":{"requests_remaining":987}}}""";

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static ChatbotApiService Chatbot(HttpMessageHandler handler, bool configured = true) => new(
        new HttpClient(handler),
        new ConfigurationBuilder().AddInMemoryCollection(configured
            ? new Dictionary<string, string?> { ["ChatbotUrl"] = "https://chatbot.test", ["ChatbotApiKey"] = "secret" }
            : new Dictionary<string, string?>()).Build());

    private static (ChatbotMonitorService, string admin, string employee) Monitor(ChatbotApiService chatbot)
    {
        var bed = new TestBed();
        return (new ChatbotMonitorService(chatbot, bed.CurrentUser), bed.TokenFor(UserRoles.Admin), bed.TokenFor(UserRoles.Employee));
    }

    [Fact]
    public async Task Admin_gets_the_stats_of_the_chatbot_with_its_key()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Stats) });
        var (monitor, admin, _) = Monitor(Chatbot(handler));

        var status = await monitor.GetStatusAsync(admin);

        Assert.True(status.Configured && status.Reachable);
        Assert.Equal(987, status.Stats!.Value.GetProperty("llm").GetProperty("rate_limit").GetProperty("requests_remaining").GetInt32());
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://chatbot.test/stats", request.RequestUri!.ToString());
        Assert.Equal("secret", request.Headers.GetValues("X-API-Key").Single());
    }

    [Fact]
    public async Task Only_an_admin_sees_the_chatbot()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Stats) });
        var (monitor, _, employee) = Monitor(Chatbot(handler));

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => monitor.GetStatusAsync(employee));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => monitor.GetStatusAsync("token-nobody"));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Reports_a_chatbot_that_is_down_or_not_configured()
    {
        var down = new Handler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var (monitor, admin, _) = Monitor(Chatbot(down));
        var status = await monitor.GetStatusAsync(admin);
        Assert.True(status.Configured);
        Assert.False(status.Reachable);
        Assert.Contains("503", status.Error);
        Assert.Null(status.Stats);

        var unreachable = new Handler(_ => throw new HttpRequestException("no route"));
        (monitor, admin, _) = Monitor(Chatbot(unreachable));
        Assert.False((await monitor.GetStatusAsync(admin)).Reachable);

        (monitor, admin, _) = Monitor(Chatbot(down, configured: false));
        status = await monitor.GetStatusAsync(admin);
        Assert.False(status.Configured);
        Assert.Empty(down.Requests.Skip(1));
    }
}
