using CO4029_BE.API.Contracts.Mappers;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Infrastructure.Repository;

namespace CO4029_BE.Application.Services;

/// <summary>
/// The signed-in user's profile picture: upload (JPEG or PNG, at most 2 MB, checked by its bytes, not by the
/// declared type), remove, and the signed link that goes with every profile the mobile app reads.
/// Each upload gets a new file name, so a cached old link never shows the new picture by mistake.
/// </summary>
public class AvatarService
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromDays(1);

    public const string EmptyMessage = "Vui lòng chọn ảnh đại diện.";
    public const string NotAnImageMessage = "Ảnh đại diện phải là tệp JPEG hoặc PNG.";
    public const string TooLargeMessage = "Ảnh đại diện tối đa 2 MB.";

    private readonly IUserRepository _users;
    private readonly ICurrentUserResolver _currentUser;
    private readonly IAvatarStorage _storage;
    private readonly ILogger<AvatarService>? _logger;

    public AvatarService(IUserRepository users, ICurrentUserResolver currentUser, IAvatarStorage storage,
        ILogger<AvatarService>? logger = null)
    {
        _users = users;
        _currentUser = currentUser;
        _storage = storage;
        _logger = logger;
    }

    public async Task<UserReponse> UploadAsync(string accessToken, byte[]? data)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (data == null || data.Length == 0)
            throw new ArgumentException(EmptyMessage);
        if (data.Length > MaxBytes)
            throw new ArgumentException(TooLargeMessage);
        var format = Detect(data) ?? throw new ArgumentException(NotAnImageMessage);

        var path = $"{user.id}/{Guid.NewGuid():N}.{format.Extension}";
        await _storage.UploadAsync(path, data, format.ContentType);

        var previous = user.avatar_path;
        user.avatar_path = path;
        await _users.UpdateAsync(user.id!, user);
        await DeleteQuietlyAsync(previous);
        return await WithAvatarUrlAsync(user.ToResponse());
    }

    public async Task<UserReponse> RemoveAsync(string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        var previous = user.avatar_path;
        if (!string.IsNullOrEmpty(previous))
        {
            user.avatar_path = null;
            await _users.UpdateAsync(user.id!, user);
            await DeleteQuietlyAsync(previous);
        }

        return user.ToResponse();
    }

    /// <summary>Fills <see cref="UserReponse.AvatarUrl"/>. A storage failure leaves it empty rather than failing the profile.</summary>
    public async Task<UserReponse> WithAvatarUrlAsync(UserReponse response)
    {
        response.AvatarUrl = null;
        if (string.IsNullOrEmpty(response.AvatarPath))
            return response;

        try
        {
            response.AvatarUrl = await _storage.SignedUrlAsync(response.AvatarPath, LinkLifetime);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not sign the avatar link for user {UserId}", response.Id);
        }

        return response;
    }

    /// <summary>
    /// Fills <see cref="UserReponse.AvatarUrl"/> for every user on an admin page, signing the links in parallel
    /// (a page holds at most 100 users).
    /// </summary>
    public async Task<PagedResponse<UserReponse>> WithAvatarUrlsAsync(PagedResponse<UserReponse> page)
    {
        var items = page.Items.ToList();
        await Task.WhenAll(items.Select(WithAvatarUrlAsync));
        page.Items = items;
        return page;
    }

    public sealed record ImageFormat(string ContentType, string Extension);

    /// <summary>JPEG (FF D8 FF) or PNG (89 50 4E 47 0D 0A 1A 0A) by magic number; null for anything else.</summary>
    public static ImageFormat? Detect(byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return new ImageFormat("image/jpeg", "jpg");
        byte[] png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        if (data.Length >= png.Length && data.Take(png.Length).SequenceEqual(png))
            return new ImageFormat("image/png", "png");
        return null;
    }

    private async Task DeleteQuietlyAsync(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return;
        try
        {
            await _storage.DeleteAsync(path);
        }
        catch (Exception ex)
        {
            // The profile already points at the new picture; an orphaned old file is only wasted space.
            _logger?.LogWarning(ex, "Could not delete the old avatar {Path}", path);
        }
    }
}
