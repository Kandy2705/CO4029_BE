using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Domain.Entities;

/// <summary>One search or navigation event sent by the app; user_id is null for guests.</summary>
[Table("navigation_log")]
public class NavigationLog : BaseModel
{
    [PrimaryKey("id", false)]
    public string? Id { get; set; }

    [Column("user_id")]
    public string? UserId { get; set; }

    [Column("guest_id")]
    public string? GuestId { get; set; }

    [Column("session_id")]
    public string? SessionId { get; set; }

    [Column("event_type")]
    public string? EventType { get; set; }

    [Column("building_id")]
    public string? BuildingId { get; set; }

    [Column("room_id")]
    public string? RoomId { get; set; }

    [Column("destination_name")]
    public string? DestinationName { get; set; }

    [Column("query")]
    public string? Query { get; set; }

    [Column("platform")]
    public string? Platform { get; set; }

    [Column("distance_meters")]
    public double? DistanceMeters { get; set; }

    [Column("duration_seconds")]
    public double? DurationSeconds { get; set; }

    // DateTimeOffset, not DateTime: the Postgrest converter turns timestamptz into local time without a kind.
    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }
}
