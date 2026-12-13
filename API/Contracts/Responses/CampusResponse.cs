namespace CO4029_BE.API.Contracts.Responses;

public class CampusResponse
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Address { get; set; }
    public double OriginLatitude { get; set; }
    public double OriginLongitude { get; set; }
    public double OriginAltitude { get; set; }
    public double RadiusMeters { get; set; }
    public int BuildingCount { get; set; }
}
