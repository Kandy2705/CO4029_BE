using Newtonsoft.Json;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Domain.Entities;

/// <summary>A building change proposed by an Employee; an Admin approves (applies) or rejects it.</summary>
[Table("content_change_request")]
public class ContentChangeRequest : BaseModel
{
    [PrimaryKey("id", false)]
    public string? Id { get; set; }

    [Column("entity_type")]
    public string? EntityType { get; set; }

    [Column("entity_id")]
    public string? EntityId { get; set; }

    [Column("action")]
    public string? Action { get; set; }

    [Column("payload")]
    public BuildingChangePayload Payload { get; set; } = new();

    [Column("previous")]
    public BuildingChangePayload? Previous { get; set; }

    [Column("status")]
    public string? Status { get; set; }

    [Column("requested_by")]
    public string? RequestedBy { get; set; }

    [Column("reviewed_by")]
    public string? ReviewedBy { get; set; }

    [Column("reviewed_at")]
    public DateTimeOffset? ReviewedAt { get; set; }

    [Column("review_note")]
    public string? ReviewNote { get; set; }

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Building fields stored as jsonb; an omitted field means "unchanged". CampusId "" detaches the building.</summary>
public class BuildingChangePayload
{
    [JsonProperty("name", NullValueHandling = NullValueHandling.Ignore)]
    public string? Name { get; set; }

    [JsonProperty("content", NullValueHandling = NullValueHandling.Ignore)]
    public string? Content { get; set; }

    [JsonProperty("latitude", NullValueHandling = NullValueHandling.Ignore)]
    public double? Latitude { get; set; }

    [JsonProperty("longitude", NullValueHandling = NullValueHandling.Ignore)]
    public double? Longitude { get; set; }

    [JsonProperty("campusId", NullValueHandling = NullValueHandling.Ignore)]
    public string? CampusId { get; set; }

    public bool IsEmpty() => Name == null && Content == null && Latitude == null && Longitude == null && CampusId == null;
}
