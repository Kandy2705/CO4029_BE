namespace CO4029_BE.API.Contracts.Responses;

public class EntranceResponse
{
    public string? Id { get; set; }
    public string? BuildingId { get; set; }
    public string? Name { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public bool IsPrimary { get; set; }
    public int SortOrder { get; set; }
}
