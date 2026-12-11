namespace CO4029_BE.Application.Abstractions;

/// <summary>Where profile pictures are kept (Supabase Storage, private bucket "avatars").</summary>
public interface IAvatarStorage
{
    Task UploadAsync(string path, byte[] data, string contentType);

    Task DeleteAsync(string path);

    /// <summary>A time-limited link to read the picture at <paramref name="path"/>.</summary>
    Task<string> SignedUrlAsync(string path, TimeSpan lifetime);
}
