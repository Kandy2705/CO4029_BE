using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Domain.Entities;

/// <summary>Gives an Employee one campus (all of its buildings) or one building to manage.</summary>
[Table("staff_area_assignment")]
public class StaffAreaAssignment : BaseModel
{
    [PrimaryKey("id", false)]
    public string? Id { get; set; }

    [Column("user_id")]
    public string? UserId { get; set; }

    [Column("campus_id")]
    public string? CampusId { get; set; }

    [Column("building_id")]
    public string? BuildingId { get; set; }

    [Column("created_by")]
    public string? CreatedBy { get; set; }

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }
}
