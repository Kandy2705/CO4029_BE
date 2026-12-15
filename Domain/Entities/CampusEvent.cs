using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Domain.Entities;

/// <summary>An event held in a building; only Published events are shown in the app.</summary>
[Table("campus_event")]
public class CampusEvent : BaseModel
{
    [PrimaryKey("id", false)]
    public string? Id { get; set; }

    [Column("title")]
    public string? Title { get; set; }

    [Column("description")]
    public string? Description { get; set; }

    [Column("building_id")]
    public string? BuildingId { get; set; }

    [Column("room_id")]
    public string? RoomId { get; set; }

    [Column("location_note")]
    public string? LocationNote { get; set; }

    [Column("start_time")]
    public DateTimeOffset StartTime { get; set; }

    [Column("end_time")]
    public DateTimeOffset EndTime { get; set; }

    [Column("status")]
    public string? Status { get; set; }

    [Column("created_by")]
    public string? CreatedBy { get; set; }

    [Column("reviewed_by")]
    public string? ReviewedBy { get; set; }

    [Column("reviewed_at")]
    public DateTimeOffset? ReviewedAt { get; set; }

    [Column("review_note")]
    public string? ReviewNote { get; set; }

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }

    [Column("updated_at")]
    public DateTimeOffset UpdatedAt { get; set; }
}
