namespace CO4029_BE.API.Contracts.Requests;

/// <summary>Body of POST/PUT api/v1/campuses. On PUT, a missing field keeps its current value.</summary>
public class CampusRequest
{
    public string? Name { get; set; }
    public string? Address { get; set; }
    public double? OriginLatitude { get; set; }
    public double? OriginLongitude { get; set; }
    public double? OriginAltitude { get; set; }
    public double? RadiusMeters { get; set; }
}
