namespace CO4029_BE.API.Contracts.Responses;

public class ChatboxReponse
{
    public string? Id { get; set; }
    public string? Content {get; set;}
    public DateTime? Contact_time {get; set;}
    public string? Contact_person {get; set;}

    /// <summary>Only on a reply just written: the place the app can guide to ("Chỉ đường" button); never stored.</summary>
    public ChatNavigationResponse? Navigation { get; set; }
}

/// <summary>A destination the assistant offers: a building, or a room in it.</summary>
public class ChatNavigationResponse
{
    public string? BuildingId { get; set; }
    public string Building { get; set; } = string.Empty;
    public string? Room { get; set; }
    public string Label { get; set; } = string.Empty;
}