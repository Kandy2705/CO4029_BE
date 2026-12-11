using System.Text.Json.Serialization;

namespace CO4029_BE.API.Contracts.Responses;

public class UserReponse
{
    public string? Id { get; set; }
    public string? Email { get; set; }
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public DateTime? Birthday { get; set; }
    public string? Role { get; set; }
    public string? Gender { get; set; }
    public bool IsActive { get; set; }

    /// <summary>Signed link to the profile picture (valid one day), or null without one.</summary>
    public string? AvatarUrl { get; set; }

    /// <summary>Where the picture is stored; used to sign <see cref="AvatarUrl"/>, never sent to clients.</summary>
    [JsonIgnore]
    public string? AvatarPath { get; set; }
}
