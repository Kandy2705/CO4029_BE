using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CO4029_BE.API.Contracts.Mappers;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Services;
using CO4029_BE.Tests.Fakes;

namespace CO4029_BE.Tests;

public class AvatarServiceTests
{
    private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46 };
    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 };

    [Fact]
    public async Task Upload_WhenTheFileIsAJpeg_StoresItUnderTheUserAndReturnsASignedLink()
    {
        var bed = new TestBed();
        var user = bed.AddUser("a@example.com");

        var response = await bed.Avatar.UploadAsync(TestBed.TokenFor(user), Jpeg);

        var path = Assert.Single(bed.Avatars.Files.Keys);
        Assert.StartsWith(user.id + "/", path);
        Assert.EndsWith(".jpg", path);
        Assert.Equal("image/jpeg", bed.Avatars.Files[path].ContentType);
        Assert.Equal(path, bed.Users.Items[user.id!].avatar_path);
        Assert.Equal("signed:" + path, response.AvatarUrl);
    }

    [Fact]
    public async Task Upload_WhenAPictureExists_ReplacesItAndDeletesTheOldFile()
    {
        var bed = new TestBed();
        var user = bed.AddUser("a@example.com");
        await bed.Avatar.UploadAsync(TestBed.TokenFor(user), Jpeg);
        var first = bed.Users.Items[user.id!].avatar_path!;

        await bed.Avatar.UploadAsync(TestBed.TokenFor(user), Png);

        var second = bed.Users.Items[user.id!].avatar_path!;
        Assert.NotEqual(first, second);
        Assert.EndsWith(".png", second);
        Assert.Contains(first, bed.Avatars.Deleted);
        Assert.Single(bed.Avatars.Files);
    }

    [Theory]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38 })] // GIF
    [InlineData(new byte[] { 0x3C, 0x73, 0x76, 0x67 })] // "<svg"
    public async Task Upload_WhenTheBytesAreNotJpegOrPng_RefusesIt(byte[] data)
    {
        var bed = new TestBed();
        var user = bed.AddUser("a@example.com");

        var error = await Assert.ThrowsAsync<ArgumentException>(() => bed.Avatar.UploadAsync(TestBed.TokenFor(user), data));

        Assert.Equal(AvatarService.NotAnImageMessage, error.Message);
        Assert.Empty(bed.Avatars.Files);
    }

    [Fact]
    public async Task Upload_WhenTheFileIsTooLargeOrEmpty_RefusesIt()
    {
        var bed = new TestBed();
        var user = bed.AddUser("a@example.com");
        var big = new byte[AvatarService.MaxBytes + 1];
        Jpeg.CopyTo(big, 0);

        var tooLarge = await Assert.ThrowsAsync<ArgumentException>(() => bed.Avatar.UploadAsync(TestBed.TokenFor(user), big));
        var empty = await Assert.ThrowsAsync<ArgumentException>(() => bed.Avatar.UploadAsync(TestBed.TokenFor(user), Array.Empty<byte>()));

        Assert.Equal(AvatarService.TooLargeMessage, tooLarge.Message);
        Assert.Equal(AvatarService.EmptyMessage, empty.Message);
    }

    [Fact]
    public async Task Upload_WithoutAValidToken_IsUnauthorized()
    {
        var bed = new TestBed();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => bed.Avatar.UploadAsync("bad", Jpeg));
    }

    [Fact]
    public async Task Remove_WhenAPictureExists_ClearsTheProfileAndDeletesTheFile()
    {
        var bed = new TestBed();
        var user = bed.AddUser("a@example.com");
        await bed.Avatar.UploadAsync(TestBed.TokenFor(user), Jpeg);
        var path = bed.Users.Items[user.id!].avatar_path!;

        var response = await bed.Avatar.RemoveAsync(TestBed.TokenFor(user));

        Assert.Null(bed.Users.Items[user.id!].avatar_path);
        Assert.Contains(path, bed.Avatars.Deleted);
        Assert.Null(response.AvatarUrl);
    }

    [Fact]
    public async Task WithAvatarUrl_WhenSigningFails_KeepsTheProfileWithoutALink()
    {
        var bed = new TestBed();
        var user = bed.AddUser("a@example.com");
        await bed.Avatar.UploadAsync(TestBed.TokenFor(user), Jpeg);
        bed.Avatars.FailSigning = true;

        var response = await bed.Avatar.WithAvatarUrlAsync(
            CO4029_BE.API.Contracts.Mappers.UserMapper.ToResponse(bed.Users.Items[user.id!]));

        Assert.Null(response.AvatarUrl);
    }

    [Fact]
    public async Task WithAvatarUrls_SignsEveryUserOnTheAdminPage_AndLeavesOthersEmpty()
    {
        var bed = new TestBed();
        var withPicture = bed.AddUser("a@example.com");
        var without = bed.AddUser("b@example.com");
        await bed.Avatar.UploadAsync(TestBed.TokenFor(withPicture), Jpeg);
        var path = bed.Users.Items[withPicture.id!].avatar_path!;

        var page = PagedResponse<UserReponse>.Create(
            bed.Users.Items.Values.Select(user => user.ToResponse()), 1, 20, 2);
        var result = await bed.Avatar.WithAvatarUrlsAsync(page);

        var items = result.Items.ToList();
        Assert.Equal("signed:" + path, items.Single(u => u.Id == withPicture.id).AvatarUrl);
        Assert.Null(items.Single(u => u.Id == without.id).AvatarUrl);
    }

    [Fact]
    public async Task WithAvatarUrls_WhenStorageFails_StillReturnsThePage()
    {
        var bed = new TestBed();
        var user = bed.AddUser("a@example.com");
        await bed.Avatar.UploadAsync(TestBed.TokenFor(user), Jpeg);
        bed.Avatars.FailSigning = true;

        var page = PagedResponse<UserReponse>.Create(new[] { bed.Users.Items[user.id!].ToResponse() }, 1, 20, 1);
        var result = await bed.Avatar.WithAvatarUrlsAsync(page);

        Assert.Null(Assert.Single(result.Items).AvatarUrl);
    }
}

/// <summary>The avatar endpoints over HTTP: multipart binding, error mapping and the link in GET /users/me.</summary>
public class AvatarApiTests : IClassFixture<ApiTests.Factory>
{
    private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46 };
    private readonly ApiTests.Factory factory;

    public AvatarApiTests(ApiTests.Factory factory) => this.factory = factory;

    [Fact]
    public async Task PutAvatar_ThenGetMe_ReturnsTheSignedLinkButNotThePath()
    {
        var user = factory.Bed.AddUser("avatar-" + Guid.NewGuid().ToString("N") + "@example.com");
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestBed.TokenFor(user));

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Jpeg);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", "me.jpg");
        var put = await client.PutAsync("/api/v1/users/avatar", form);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var me = await client.GetAsync("/api/v1/users/me");
        var json = await me.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data");
        Assert.StartsWith("signed:" + user.id + "/", data.GetProperty("avatarUrl").GetString());
        Assert.False(data.TryGetProperty("avatarPath", out _), "the storage path stays on the server");
    }

    [Fact]
    public async Task PutAvatar_WhenTheFileIsNotAnImage_Returns400WithTheMessage()
    {
        var user = factory.Bed.AddUser("avatar-" + Guid.NewGuid().ToString("N") + "@example.com");
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestBed.TokenFor(user));

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(new byte[] { 1, 2, 3, 4 }), "file", "x.jpg");
        var put = await client.PutAsync("/api/v1/users/avatar", form);

        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        Assert.Contains("JPEG", await put.Content.ReadAsStringAsync());
    }
}
