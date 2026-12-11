using CO4029_BE.Application.Abstractions;

namespace CO4029_BE.Tests.Fakes;

/// <summary>Profile pictures kept in memory; links are "signed:&lt;path&gt;".</summary>
public class FakeAvatarStorage : IAvatarStorage
{
    public Dictionary<string, (byte[] Data, string ContentType)> Files { get; } = new();
    public List<string> Deleted { get; } = new();
    public bool FailSigning { get; set; }

    public Task UploadAsync(string path, byte[] data, string contentType)
    {
        Files[path] = (data, contentType);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string path)
    {
        Files.Remove(path);
        Deleted.Add(path);
        return Task.CompletedTask;
    }

    public Task<string> SignedUrlAsync(string path, TimeSpan lifetime)
    {
        if (FailSigning)
            throw new HttpRequestException("storage unavailable");
        return Task.FromResult("signed:" + path);
    }
}
