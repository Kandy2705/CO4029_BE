using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Domain.Entities;

/// <summary>A destination point (gate) of a building; the app guides to the primary one.</summary>
[Table("building_entrance")]
public class BuildingEntrance : BaseModel
{
    [PrimaryKey("id", false)]
    public string? Id { get; set; }

    [Column("building_id")]
    public string? BuildingId { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [Column("latitude")]
    public double Latitude { get; set; }

    [Column("longitude")]
    public double Longitude { get; set; }

    [Column("is_primary")]
    public bool IsPrimary { get; set; }

    [Column("sort_order")]
    public int SortOrder { get; set; }
}
