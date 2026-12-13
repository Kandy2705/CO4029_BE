namespace CO4029_BE.API.Contracts.Requests;

/// <summary>Body of POST api/v1/buildings/{buildingId}/entrances and PUT api/v1/entrances/{entranceId}.
/// On PUT, a missing field keeps its current value.</summary>
public class EntranceRequest
{
    public string? Name { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool? IsPrimary { get; set; }
    public int? SortOrder { get; set; }
}
