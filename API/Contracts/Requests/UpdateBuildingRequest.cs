namespace CO4029_BE.API.Contracts.Requests;

public class UpdateBuildingRequest
{
    public string? Name { get; set; }
    public string? Content { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Optional; null keeps the current campus, "" detaches the building, anything else must be an existing campus.</summary>
    public string? CampusId { get; set; }
}