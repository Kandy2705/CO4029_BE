using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CO4029_BE.Tests;

/// <summary>Black-box HTTP tests of the new endpoints: real routing, binding and error mapping; fake Supabase.</summary>
public class ApiTests : IClassFixture<ApiTests.Factory>
{
    public sealed class Factory : WebApplicationFactory<Program>
    {
        public TestBed Bed { get; } = new();
        public InMemoryBuildingRepository Buildings { get; } = new();
        public InMemoryFloorRepository Floors { get; } = new();
        public InMemoryRoomRepository Rooms { get; } = new();
        public InMemoryCampusRepository Campuses { get; } = new();
        public InMemoryBuildingEntranceRepository Entrances { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Supabase:Url", "http://localhost:54321");
            builder.UseSetting("Supabase:PublishableKey", "test-key");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IUserRepository>();
                services.RemoveAll<IOtpCodeRepository>();
                services.RemoveAll<IBuildingRepository>();
                services.RemoveAll<IFloorRepository>();
                services.RemoveAll<IRoomRepository>();
                services.RemoveAll<ICampusRepository>();
                services.RemoveAll<IBuildingEntranceRepository>();
                services.RemoveAll<ICategoryRepository>();
                services.RemoveAll<IQuestionRepository>();
                services.RemoveAll<IAnswerRepository>();
                services.RemoveAll<IAuthGateway>();
                services.RemoveAll<ICurrentUserResolver>();
                services.RemoveAll<IOtpMailer>();
                services.RemoveAll<TimeProvider>();
                services.RemoveAll<IAvatarStorage>();
                services.AddSingleton<IUserRepository>(Bed.Users);
                services.AddSingleton<IOtpCodeRepository>(Bed.Otps);
                services.AddSingleton<IBuildingRepository>(Buildings);
                services.AddSingleton<IFloorRepository>(Floors);
                services.AddSingleton<IRoomRepository>(Rooms);
                services.AddSingleton<ICampusRepository>(Campuses);
                services.AddSingleton<IBuildingEntranceRepository>(Entrances);
                services.AddSingleton<ICategoryRepository>(Bed.Categories);
                services.AddSingleton<IQuestionRepository>(Bed.Questions);
                services.AddSingleton<IAnswerRepository>(Bed.Answers);
                services.AddSingleton<IAuthGateway>(Bed.Auth);
                services.AddSingleton<IOtpMailer>(Bed.Mailer);
                services.AddSingleton<TimeProvider>(Bed.Time);
                services.AddSingleton<IAvatarStorage>(Bed.Avatars);
                services.AddScoped<ICurrentUserResolver, FakeCurrentUserResolver>();
            });
        }
    }

    private readonly Factory factory;
    private readonly HttpClient client;
    private TestBed Bed => factory.Bed;

    public ApiTests(Factory factory)
    {
        this.factory = factory;
        client = factory.CreateClient();
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response)
        => await response.Content.ReadFromJsonAsync<JsonElement>();

    private static string Unique(string name) => $"{name}-{Guid.NewGuid():N}@hcmut.edu.vn";

    [Fact]
    public async Task Full_registration_flow_over_http()
    {
        var email = Unique("reg");
        var otpResponse = await client.PostAsJsonAsync("/api/v1/users/register/request-otp", new { email });
        Assert.Equal(HttpStatusCode.OK, otpResponse.StatusCode);
        var otp = Bed.Mailer.LastOtpTo(email);

        var verify = await Body(await client.PostAsJsonAsync("/api/v1/users/verify-otp",
            new { email, otpCode = otp, purpose = "register" }));
        Assert.True(verify.GetProperty("data").GetBoolean());

        var create = await client.PostAsJsonAsync("/api/v1/users/create-customer",
            new { email, password = "secret123", name = "SV", otpCode = otp });
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        Assert.Equal("Customer", (await Body(create)).GetProperty("data").GetProperty("role").GetString());

        var login = await client.PostAsJsonAsync("/api/v1/users/login", new { email, password = "secret123" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Create_customer_without_code_is_400()
    {
        var response = await client.PostAsJsonAsync("/api/v1/users/create-customer",
            new { email = Unique("nocode"), password = "secret123" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("BAD_REQUEST", (await Body(response)).GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Register_otp_for_taken_email_is_409_and_resend_too_soon_is_429()
    {
        var taken = Unique("taken");
        Bed.AddUser(taken);
        var conflict = await client.PostAsJsonAsync("/api/v1/users/register/request-otp", new { email = taken });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var email = Unique("cool");
        await client.PostAsJsonAsync("/api/v1/users/register/request-otp", new { email });
        var again = await client.PostAsJsonAsync("/api/v1/users/register/request-otp", new { email });
        Assert.Equal((HttpStatusCode)429, again.StatusCode);
        Assert.True(again.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task Forgot_password_answers_the_same_for_known_and_unknown_emails()
    {
        var known = Unique("known");
        Bed.AddUser(known, "oldpass1");
        var a = await client.PostAsJsonAsync("/api/v1/users/forgot-password", new { email = known });
        var b = await client.PostAsJsonAsync("/api/v1/users/forgot-password", new { email = Unique("ghost") });

        Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        Assert.Equal(HttpStatusCode.OK, b.StatusCode);
        Assert.Equal((await Body(a)).GetProperty("message").GetString(), (await Body(b)).GetProperty("message").GetString());

        var otp = Bed.Mailer.LastOtpTo(known);
        var bad = await client.PostAsJsonAsync("/api/v1/users/reset-password",
            new { email = known, otpCode = otp == "0000" ? "1111" : "0000", newPassword = "newpass1" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var ok = await client.PostAsJsonAsync("/api/v1/users/reset-password",
            new { email = known, otpCode = otp, newPassword = "newpass1" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.NotNull(await Bed.Auth.SignInAsync(known, "newpass1"));
    }

    [Fact]
    public async Task Email_change_over_http_requires_bearer_token()
    {
        var anonymous = await client.PostAsJsonAsync("/api/v1/users/request-email-change", new { newEmail = Unique("x") });
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var user = Bed.AddUser(Unique("old"));
        var newEmail = Unique("new");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/users/request-email-change")
        {
            Content = JsonContent.Create(new { newEmail })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TestBed.TokenFor(user));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);

        using var change = new HttpRequestMessage(HttpMethod.Post, "/api/v1/users/change-email")
        {
            Content = JsonContent.Create(new { newEmail, otpCode = Bed.Mailer.LastOtpTo(newEmail) })
        };
        change.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TestBed.TokenFor(user));
        var changed = await client.SendAsync(change);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(newEmail, (await Body(changed)).GetProperty("data").GetProperty("email").GetString());
    }

    [Fact]
    public async Task Refresh_token_endpoint()
    {
        var email = Unique("refresh");
        Bed.AddUser(email, "secret123");
        var login = await Body(await client.PostAsJsonAsync("/api/v1/users/login", new { email, password = "secret123" }));
        var refresh = login.GetProperty("data").GetProperty("refreshToken").GetString();

        var ok = await client.PostAsJsonAsync("/api/v1/users/refresh-token", new { refreshToken = refresh });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var reused = await client.PostAsJsonAsync("/api/v1/users/refresh-token", new { refreshToken = refresh });
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
    }

    [Fact]
    public async Task Campus_map_is_401_without_token_and_200_for_a_customer()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/campus/map")).StatusCode);

        await factory.Buildings.CreateAsync(new Building { ID = "b9-" + Guid.NewGuid(), Name = "B9" });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/campus/map");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TestBed.TokenFor(Bed.AddUser(Unique("map"))));
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains((await Body(response)).GetProperty("data").GetProperty("buildings").EnumerateArray(),
            b => b.GetProperty("name").GetString() == "B9");
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body != null)
            request.Content = JsonContent.Create(body);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Campus_and_entrance_endpoints_use_the_agreed_contract()
    {
        var staff = TestBed.TokenFor(Bed.AddUser(Unique("staff"), role: CO4029_BE.Domain.Constants.UserRoles.Employee));
        var name = "Cơ sở " + Guid.NewGuid();

        var bad = await Send(HttpMethod.Post, "/api/v1/campuses", staff, new { name, originLatitude = 95, originLongitude = 106.8 });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var created = await Send(HttpMethod.Post, "/api/v1/campuses", staff, new { name, originLatitude = 10.88, originLongitude = 106.8 });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var campus = (await Body(created)).GetProperty("data");
        var campusId = campus.GetProperty("id").GetString();
        foreach (var field in new[] { "name", "address", "originLatitude", "originLongitude", "originAltitude", "radiusMeters", "buildingCount" })
            Assert.True(campus.TryGetProperty(field, out _), field);
        Assert.Equal(1000, campus.GetProperty("radiusMeters").GetDouble());

        var building = await Body(await Send(HttpMethod.Post, "/api/v1/buildings", staff, new { name = "H6", campusId, latitude = 10.88, longitude = 106.8 }));
        var buildingData = building.GetProperty("data");
        Assert.Equal(campusId, buildingData.GetProperty("campusId").GetString());
        Assert.Equal(name, buildingData.GetProperty("campusName").GetString());
        var buildingId = buildingData.GetProperty("id").GetString();

        var unknownCampus = await Send(HttpMethod.Post, "/api/v1/buildings", staff, new { name = "H7", campusId = "nowhere" });
        Assert.Equal(HttpStatusCode.BadRequest, unknownCampus.StatusCode);

        var conflict = await Send(HttpMethod.Delete, $"/api/v1/campuses/{campusId}", staff);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var gate = await Body(await Send(HttpMethod.Post, $"/api/v1/buildings/{buildingId}/entrances", staff,
            new { name = "Cổng 1", latitude = 10.8801, longitude = 106.8001 }));
        var gateData = gate.GetProperty("data");
        Assert.True(gateData.GetProperty("isPrimary").GetBoolean());
        foreach (var field in new[] { "id", "buildingId", "name", "latitude", "longitude", "isPrimary", "sortOrder" })
            Assert.True(gateData.TryGetProperty(field, out _), field);

        var gateId = gateData.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, $"/api/v1/entrances/{gateId}", staff, new { sortOrder = 3 })).StatusCode);
        var list = await Body(await Send(HttpMethod.Get, $"/api/v1/buildings/{buildingId}/entrances", staff));
        Assert.Equal(3, list.GetProperty("data")[0].GetProperty("sortOrder").GetInt32());

        var map = (await Body(await Send(HttpMethod.Get, "/api/v1/campus/map", staff))).GetProperty("data");
        Assert.Contains(map.GetProperty("campuses").EnumerateArray(), c => c.GetProperty("id").GetString() == campusId);
        var mapBuilding = map.GetProperty("buildings").EnumerateArray().Single(b => b.GetProperty("id").GetString() == buildingId);
        Assert.Equal(campusId, mapBuilding.GetProperty("campusId").GetString());
        Assert.Equal(gateId, mapBuilding.GetProperty("entrances")[0].GetProperty("id").GetString());

        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Delete, $"/api/v1/entrances/{gateId}", staff)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Delete, $"/api/v1/buildings/{buildingId}", staff)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Delete, $"/api/v1/campuses/{campusId}", staff)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"/api/v1/campuses/{campusId}", staff)).StatusCode);

        var customer = TestBed.TokenFor(Bed.AddUser(Unique("sv")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/v1/campuses", customer)).StatusCode);
    }

    [Fact]
    public async Task Unexpected_errors_do_not_leak_details()
    {
        Bed.Mailer.Fail = true;
        try
        {
            var response = await client.PostAsJsonAsync("/api/v1/users/register/request-otp", new { email = Unique("smtp") });
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            var message = (await Body(response)).GetProperty("message").GetString();
            Assert.DoesNotContain("smtp", message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Bed.Mailer.Fail = false;
        }
    }

    private HttpRequestMessage AsStaff(HttpMethod method, string url, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (body != null) request.Content = JsonContent.Create(body);
        var staff = Bed.AddUser(Unique("staff"), role: UserRoles.Employee);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TestBed.TokenFor(staff));
        return request;
    }

    [Fact]
    public async Task Question_status_endpoint_saves_status_and_note_and_rejects_unknown_values()
    {
        var question = new Question { ID = "q-" + Guid.NewGuid(), Content = "Phòng H6 ở đâu?" };
        Bed.Questions.Items[question.ID] = question;

        var bad = await client.SendAsync(AsStaff(HttpMethod.Put, $"/api/v1/contacts/questions/{question.ID}/status",
            new { status = "Done" }));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("BAD_REQUEST", (await Body(bad)).GetProperty("errorCode").GetString());

        var ok = await client.SendAsync(AsStaff(HttpMethod.Put, $"/api/v1/contacts/questions/{question.ID}/status",
            new { status = "Resolved", note = "Đã trả lời qua email" }));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var data = (await Body(ok)).GetProperty("data");
        Assert.Equal("Resolved", data.GetProperty("status").GetString());
        Assert.Equal("Đã trả lời qua email", data.GetProperty("note").GetString());
    }

    [Fact]
    public async Task Bulk_delete_of_a_category_in_use_is_409_and_keeps_everything()
    {
        var free = new Category { ID = "c-" + Guid.NewGuid(), Name = "Trống" };
        var used = new Category { ID = "c-" + Guid.NewGuid(), Name = "Đang dùng" };
        Bed.Categories.Items[free.ID] = free;
        Bed.Categories.Items[used.ID] = used;
        Bed.Questions.Items["q-" + Guid.NewGuid()] = new Question { CategoryID = used.ID, Content = "?" };

        var response = await client.SendAsync(AsStaff(HttpMethod.Post, "/api/v1/contacts/categories/bulk-delete",
            new { ids = new[] { free.ID, used.ID } }));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(Bed.Categories.Items.ContainsKey(free.ID));
        Assert.True(Bed.Categories.Items.ContainsKey(used.ID));
    }

    [Fact]
    public async Task Creating_a_category_without_name_is_400_not_500()
    {
        var response = await client.SendAsync(AsStaff(HttpMethod.Post, "/api/v1/contacts/categories/", new { name = " " }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
