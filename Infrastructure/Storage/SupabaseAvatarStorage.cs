using CO4029_BE.Application.Abstractions;

namespace CO4029_BE.Infrastructure.Storage;

/// <summary>
/// Profile pictures in the private Supabase Storage bucket "avatars" (created by
/// Database/Migrations/20261210_add_user_avatar.sql). The API's service-role client writes them; clients read
/// them only through signed links.
/// </summary>
public class SupabaseAvatarStorage : IAvatarStorage
{
    public const string Bucket = "avatars";

    private readonly Supabase.Client _client;

    public SupabaseAvatarStorage(Supabase.Client client) => _client = client;

    public Task UploadAsync(string path, byte[] data, string contentType)
        => _client.Storage.From(Bucket).Upload(
            data,
            path,
            new Supabase.Storage.FileOptions { ContentType = contentType, Upsert = true, CacheControl = "3600" },
            inferContentType: false);

    public Task DeleteAsync(string path)
        => _client.Storage.From(Bucket).Remove(new List<string> { path });

    public Task<string> SignedUrlAsync(string path, TimeSpan lifetime)
        => _client.Storage.From(Bucket).CreateSignedUrl(path, (int)lifetime.TotalSeconds);
}
