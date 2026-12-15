using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Domain.Entities;

/// <summary>An error reported by the app, the assistant, the admin site or the API itself.</summary>
[Table("error_log")]
public class ErrorLog : BaseModel
{
    [PrimaryKey("id", false)]
    public string? Id { get; set; }

    [Column("source")]
    public string? Source { get; set; }

    [Column("level")]
    public string? Level { get; set; }

    [Column("message")]
    public string? Message { get; set; }

    [Column("detail")]
    public string? Detail { get; set; }

    [Column("context")]
    public string? Context { get; set; }

    [Column("user_id")]
    public string? UserId { get; set; }

    [Column("guest_id")]
    public string? GuestId { get; set; }

    [Column("platform")]
    public string? Platform { get; set; }

    [Column("app_version")]
    public string? AppVersion { get; set; }

    [Column("resolved")]
    public bool Resolved { get; set; }

    [Column("resolved_at")]
    public DateTimeOffset? ResolvedAt { get; set; }

    [Column("resolved_by")]
    public string? ResolvedBy { get; set; }

    [Column("admin_note")]
    public string? AdminNote { get; set; }

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }
}
