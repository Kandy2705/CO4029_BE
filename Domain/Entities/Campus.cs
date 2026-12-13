using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Domain.Entities;

/// <summary>A university site. Its origin is the ENU origin the mobile app uses for ECEF→ENU conversion.</summary>
[Table("campus")]
public class Campus : BaseModel
{
    [PrimaryKey("id", false)]
    public string? Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [Column("address")]
    public string? Address { get; set; }

    [Column("origin_latitude")]
    public double OriginLatitude { get; set; }

    [Column("origin_longitude")]
    public double OriginLongitude { get; set; }

    [Column("origin_altitude")]
    public double OriginAltitude { get; set; }

    [Column("radius_meters")]
    public double RadiusMeters { get; set; }
}
