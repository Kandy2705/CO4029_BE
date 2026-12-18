using System.Text.Json.Serialization;

namespace CO4029_BE.API.Contracts.Responses;

public class IdResponse
{
    public string? Id { get; set; }
}

/// <summary>One trip of the signed-in user, built from its Start and Arrive/Cancel logs.</summary>
public class RouteHistoryItem
{
    public string? SessionId { get; set; }
    public string? DestinationName { get; set; }
    public string? BuildingId { get; set; }
    public string? RoomId { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    /// <summary>Arrived, Cancelled or Started.</summary>
    public string Status { get; set; } = RouteStatuses.Started;
    public double? DistanceMeters { get; set; }
    public double? DurationSeconds { get; set; }
}

public static class RouteStatuses
{
    public const string Arrived = "Arrived";
    public const string Cancelled = "Cancelled";
    public const string Started = "Started";
}

public class NavigationLogResponse
{
    public string? Id { get; set; }
    public string? EventType { get; set; }
    public string? SessionId { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string? UserEmail { get; set; }
    public bool IsGuest { get; set; }
    public string? BuildingId { get; set; }
    public string? BuildingName { get; set; }
    public string? RoomId { get; set; }
    public string? DestinationName { get; set; }
    public string? Query { get; set; }
    public string? Platform { get; set; }
    public double? DistanceMeters { get; set; }
    public double? DurationSeconds { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class NavigationStatisticsResponse
{
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public int TotalSearches { get; set; }
    public int TotalNavigations { get; set; }
    public int TotalArrivals { get; set; }
    public int TotalCancellations { get; set; }
    /// <summary>Arrivals / navigations, 0 when there is no navigation.</summary>
    public double ArrivalRate { get; set; }
    public int UniqueUsers { get; set; }
    public int GuestSessions { get; set; }
    public List<DestinationStatistic> TopDestinations { get; set; } = new();
    public List<QueryStatistic> TopQueries { get; set; } = new();
    public List<DayStatistic> ByDay { get; set; } = new();
    public List<HourStatistic> ByHour { get; set; } = new();
    public List<PlatformStatistic> ByPlatform { get; set; } = new();
}

public class DestinationStatistic
{
    public string? BuildingId { get; set; }
    public string? DestinationName { get; set; }
    public int Searches { get; set; }
    public int Navigations { get; set; }
    public int Arrivals { get; set; }
}

public class QueryStatistic
{
    public string Query { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class DayStatistic
{
    /// <summary>yyyy-MM-dd in Vietnam time.</summary>
    public string Date { get; set; } = string.Empty;
    public int Searches { get; set; }
    public int Navigations { get; set; }
    public int Arrivals { get; set; }
}

public class HourStatistic
{
    public int Hour { get; set; }
    public int Count { get; set; }
}

public class PlatformStatistic
{
    public string Platform { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class ErrorLogResponse
{
    public string? Id { get; set; }
    public string? Source { get; set; }
    public string? Level { get; set; }
    public string? Message { get; set; }
    public string? Detail { get; set; }
    public string? Context { get; set; }
    public string? UserId { get; set; }
    public string? UserEmail { get; set; }
    public string? Platform { get; set; }
    public string? AppVersion { get; set; }
    public bool Resolved { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedByName { get; set; }
    public string? AdminNote { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class KeyCount
{
    public string Key { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class DateCount
{
    /// <summary>yyyy-MM-dd in Vietnam time.</summary>
    public string Date { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class ErrorLogSummaryResponse
{
    public int Total { get; set; }
    public int Unresolved { get; set; }
    public List<KeyCount> BySource { get; set; } = new();
    public List<KeyCount> ByLevel { get; set; } = new();
    public List<DateCount> ByDay { get; set; } = new();
}

public class FeedbackResponse
{
    public string? Id { get; set; }
    public int Rating { get; set; }
    public string? Category { get; set; }
    public string? Content { get; set; }
    public string? BuildingId { get; set; }
    public string? BuildingName { get; set; }
    public string? Platform { get; set; }
    public string? Status { get; set; }
    public string? AdminNote { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string? UserEmail { get; set; }
    public bool IsGuest { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class RatingCount
{
    public int Rating { get; set; }
    public int Count { get; set; }
}

public class FeedbackSummaryResponse
{
    public int Total { get; set; }
    /// <summary>0 when there is no feedback; 2 decimals.</summary>
    public double AverageRating { get; set; }
    public int NewCount { get; set; }
    public List<RatingCount> ByRating { get; set; } = new();
    public List<KeyCount> ByCategory { get; set; } = new();
}

public class CampusEventResponse
{
    public string? Id { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? BuildingId { get; set; }
    public string? BuildingName { get; set; }
    public string? RoomId { get; set; }
    public string? RoomCode { get; set; }
    public string? LocationNote { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public string? Status { get; set; }
    public bool IsHappeningNow { get; set; }
    public string? CreatedByName { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Proposed (or previous) building values; a field that is left out is unchanged.</summary>
public class BuildingChangeValues
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Content { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Latitude { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Longitude { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CampusId { get; set; }
}

public class ChangeRequestResponse
{
    public string? Id { get; set; }
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? EntityName { get; set; }
    public string? Action { get; set; }
    public BuildingChangeValues Payload { get; set; } = new();
    public BuildingChangeValues? Previous { get; set; }
    public string? Status { get; set; }
    public string? RequestedById { get; set; }
    public string? RequestedByName { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AreaAssignmentResponse
{
    public string? Id { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string? UserEmail { get; set; }
    public string? CampusId { get; set; }
    public string? CampusName { get; set; }
    public string? BuildingId { get; set; }
    public string? BuildingName { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class MyAreasResponse
{
    public bool IsAdmin { get; set; }
    public List<string> CampusIds { get; set; } = new();
    public List<string> BuildingIds { get; set; } = new();
}

public class GuestChatResponse
{
    public string Reply { get; set; } = string.Empty;

    /// <summary>The place the app can guide to when the question asked for directions; null otherwise.</summary>
    public ChatNavigationResponse? Navigation { get; set; }
}

/// <summary>The assistant service as seen from the Backend; <see cref="Stats"/> is its GET /stats body as is.</summary>
public class ChatbotStatusResponse
{
    public bool Configured { get; set; }
    public bool Reachable { get; set; }
    public string? Error { get; set; }
    public System.Text.Json.JsonElement? Stats { get; set; }
}
