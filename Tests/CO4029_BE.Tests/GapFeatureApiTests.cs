using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CO4029_BE.Tests;

/// <summary>HTTP tests of the gap-feature routes, with low rate limits of their own.</summary>
public class GapFeatureApiTests : IClassFixture<GapFeatureApiTests.Factory>
{
    public sealed class Factory : WebApplicationFactory<Program>
    {
        public TestBed Bed { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Supabase:Url", "http://localhost:54321");
            builder.UseSetting("Supabase:PublishableKey", "test-key");
            builder.UseSetting("ChatbotUrl", "");
            builder.UseSetting("RateLimiting:PublicPerMinute", "1000");
            builder.UseSetting("RateLimiting:GuestChatPerMinute", "2");
            builder.ConfigureServices(services => Bed.ReplaceServices(services));
        }
    }

    private const string GuestId = "6f1c2a9e-1d2b-4c3d-8e4f-5a6b7c8d9e0f";
    private readonly HttpClient client;
    private readonly TestBed bed;

    public GapFeatureApiTests(Factory factory)
    {
        client = factory.CreateClient();
        bed = factory.Bed;
        bed.Campuses.Items.TryAdd("lt", new Campus { Id = "lt", Name = "Lý Thường Kiệt" });
        bed.Buildings.Items.TryAdd("b9", new Building { ID = "b9", Name = "B9", CampusId = "lt" });
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response)
        => await response.Content.ReadFromJsonAsync<JsonElement>();

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? token = null, object? body = null,
        string? forwardedFor = null, string? guestId = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body != null)
            request.Content = JsonContent.Create(body);
        if (token != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (forwardedFor != null)
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        if (guestId != null)
            request.Headers.Add("X-Guest-Id", guestId);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Guest_chat_is_rate_limited_per_forwarded_client_ip()
    {
        var body = new { message = "B9 ở đâu?" };
        // The client-supplied first entry is ignored: only the entry the proxy appended counts.
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/guest/chat", body: body, forwardedFor: "1.1.1.1, 198.51.100.7")).StatusCode);
        var ok = await Send(HttpMethod.Post, "/api/v1/guest/chat", body: body, forwardedFor: "2.2.2.2, 198.51.100.7");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.False(string.IsNullOrEmpty((await Body(ok)).GetProperty("data").GetProperty("reply").GetString()));

        var limited = await Send(HttpMethod.Post, "/api/v1/guest/chat", body: body, forwardedFor: "198.51.100.7");
        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        var json = await Body(limited);
        Assert.False(json.GetProperty("success").GetBoolean());
        Assert.Equal("RATE_LIMITED", json.GetProperty("errorCode").GetString());
        Assert.Equal("Bạn gửi quá nhiều yêu cầu, vui lòng thử lại sau.", json.GetProperty("message").GetString());

        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/guest/chat", body: body, forwardedFor: "198.51.100.8")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, "/api/v1/guest/chat", body: new { message = "" }, forwardedFor: "198.51.100.9")).StatusCode);
    }

    [Fact]
    public async Task Guest_logs_need_no_token_but_a_bad_token_is_401()
    {
        var log = new { eventType = "NavigationStart", sessionId = Guid.NewGuid().ToString(), buildingId = "b9", destinationName = "Tòa B9", platform = "Android" };
        var guest = await Send(HttpMethod.Post, "/api/v1/navigation/logs", body: log, guestId: GuestId.ToUpperInvariant());
        Assert.Equal(HttpStatusCode.OK, guest.StatusCode);
        var id = (await Body(guest)).GetProperty("data").GetProperty("id").GetString()!;
        Assert.Equal(GuestId, bed.NavigationLogs.Items[id].GuestId);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, "/api/v1/navigation/logs", "garbage", log)).StatusCode);
        var bad = await Send(HttpMethod.Post, "/api/v1/navigation/logs", body: new { eventType = "Fly", destinationName = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("BAD_REQUEST", (await Body(bad)).GetProperty("errorCode").GetString());

        var feedback = await Send(HttpMethod.Post, "/api/v1/feedback", body: new { rating = 5, category = "App", platform = "iOS" });
        Assert.Equal(HttpStatusCode.OK, feedback.StatusCode);
        var error = await Send(HttpMethod.Post, "/api/v1/error-logs", body: new { level = "Error", message = "NullReferenceException", platform = "Android" });
        Assert.Equal(HttpStatusCode.OK, error.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "/api/v1/events/upcoming")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, "/api/v1/events/upcoming?days=0")).StatusCode);
    }

    [Fact]
    public async Task Employee_building_writes_are_202_change_requests_and_delete_is_403()
    {
        var employee = bed.AddUser($"nv-{Guid.NewGuid():N}@hcmut.edu.vn", role: UserRoles.Employee);
        bed.Assign(employee, campusId: "lt");
        var token = TestBed.TokenFor(employee);

        var update = await Send(HttpMethod.Put, "/api/v1/buildings/b9", token, new { name = "B9 (mới)" });
        Assert.Equal(HttpStatusCode.Accepted, update.StatusCode);
        var json = await Body(update);
        Assert.Equal("Đã gửi yêu cầu thay đổi, chờ quản trị viên duyệt", json.GetProperty("message").GetString());
        var data = json.GetProperty("data");
        Assert.Equal("Update", data.GetProperty("action").GetString());
        Assert.Equal("Building", data.GetProperty("entityType").GetString());
        Assert.Equal("Pending", data.GetProperty("status").GetString());
        Assert.Equal("B9 (mới)", data.GetProperty("payload").GetProperty("name").GetString());
        Assert.False(data.GetProperty("payload").TryGetProperty("content", out _));
        Assert.Equal("B9", bed.Buildings.Items["b9"].Name);

        var create = await Send(HttpMethod.Post, "/api/v1/buildings", token, new { name = "C9", campusId = "lt" });
        Assert.Equal(HttpStatusCode.Accepted, create.StatusCode);

        var delete = await Send(HttpMethod.Delete, "/api/v1/buildings/b9", token);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal("FORBIDDEN", (await Body(delete)).GetProperty("errorCode").GetString());

        var outsider = TestBed.TokenFor(bed.AddUser($"nv-{Guid.NewGuid():N}@hcmut.edu.vn", role: UserRoles.Employee));
        var denied = await Send(HttpMethod.Post, "/api/v1/buildings/b9/floors", outsider, new { floorNumber = 9 });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("Bạn không phụ trách khu vực của tòa nhà này", (await Body(denied)).GetProperty("message").GetString());

        var areas = (await Body(await Send(HttpMethod.Get, "/api/v1/users/me/areas", token))).GetProperty("data");
        Assert.False(areas.GetProperty("isAdmin").GetBoolean());
        Assert.Equal("lt", areas.GetProperty("campusIds")[0].GetString());
        Assert.Equal(0, areas.GetProperty("buildingIds").GetArrayLength());

        var mine = (await Body(await Send(HttpMethod.Get, "/api/v1/change-requests", token))).GetProperty("data");
        Assert.Equal(2, mine.GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "/api/v1/admin/feedback", token)).StatusCode);
    }

    [Fact]
    public async Task Unexpected_errors_are_recorded_in_the_error_log()
    {
        bed.Mailer.Fail = true;
        try
        {
            var response = await client.PostAsJsonAsync("/api/v1/users/register/request-otp",
                new { email = $"smtp-{Guid.NewGuid():N}@hcmut.edu.vn" });
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        }
        finally
        {
            bed.Mailer.Fail = false;
        }

        ErrorLog? entry = null;
        for (var attempt = 0; attempt < 50 && entry == null; attempt++)
        {
            entry = bed.ErrorLogs.Snapshot()
                .FirstOrDefault(e => e.Context == "POST /api/v1/users/register/request-otp");
            if (entry == null)
                await Task.Delay(20);
        }
        Assert.NotNull(entry);
        Assert.Equal(ErrorSources.Api, entry.Source);
        Assert.Equal(ErrorLevels.Error, entry.Level);
        Assert.StartsWith("IOException", entry.Message);
    }

    [Fact]
    public async Task Swagger_document_lists_the_new_routes()
    {
        var response = await client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var paths = (await Body(response)).GetProperty("paths");
        foreach (var route in new[] { "/api/v1/navigation/logs", "/api/v1/admin/statistics/navigation", "/api/v1/events/upcoming",
                     "/api/v1/change-requests/{id}/review", "/api/v1/admin/area-assignments", "/api/v1/guest/chat",
                     "/api/v1/admin/chatbot/status" })
            Assert.True(paths.TryGetProperty(route, out _), route);
    }
}
