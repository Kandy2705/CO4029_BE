using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Domain.Entities;

/// <summary>A rating (1..5) with an optional comment sent from the app.</summary>
[Table("feedback")]
public class Feedback : BaseModel
{
    [PrimaryKey("id", false)]
    public string? Id { get; set; }

    [Column("user_id")]
    public string? UserId { get; set; }

    [Column("guest_id")]
    public string? GuestId { get; set; }

    [Column("rating")]
    public int Rating { get; set; }

    [Column("category")]
    public string? Category { get; set; }

    [Column("content")]
    public string? Content { get; set; }

    [Column("building_id")]
    public string? BuildingId { get; set; }

    [Column("platform")]
    public string? Platform { get; set; }

    [Column("status")]
    public string? Status { get; set; }

    [Column("admin_note")]
    public string? AdminNote { get; set; }

    [Column("reviewed_by")]
    public string? ReviewedBy { get; set; }

    [Column("reviewed_at")]
    public DateTimeOffset? ReviewedAt { get; set; }

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }
}
