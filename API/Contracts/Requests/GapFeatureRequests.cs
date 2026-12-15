namespace CO4029_BE.API.Contracts.Requests;

/// <summary>POST /navigation/logs. Unknown buildingId/roomId are stored as null.</summary>
public class NavigationLogRequest
{
    public string? EventType { get; set; }
    public string? SessionId { get; set; }
    public string? BuildingId { get; set; }
    public string? RoomId { get; set; }
    public string? DestinationName { get; set; }
    /// <summary>Only kept for Search events.</summary>
    public string? Query { get; set; }
    public string? Platform { get; set; }
    public double? DistanceMeters { get; set; }
    public double? DurationSeconds { get; set; }
}

/// <summary>POST /feedback.</summary>
public class FeedbackRequest
{
    public int? Rating { get; set; }
    public string? Category { get; set; }
    public string? Content { get; set; }
    public string? BuildingId { get; set; }
    public string? Platform { get; set; }
}

/// <summary>PATCH /admin/feedback/{id}.</summary>
public class UpdateFeedbackRequest
{
    public string? Status { get; set; }
    /// <summary>Null keeps the current note, blank clears it.</summary>
    public string? AdminNote { get; set; }
}

/// <summary>POST /error-logs; the source is always stored as App.</summary>
public class ErrorReportRequest
{
    public string? Level { get; set; }
    public string? Message { get; set; }
    public string? Detail { get; set; }
    public string? Context { get; set; }
    public string? Platform { get; set; }
    public string? AppVersion { get; set; }
}

/// <summary>PATCH /admin/error-logs/{id}.</summary>
public class UpdateErrorLogRequest
{
    public bool? Resolved { get; set; }
    /// <summary>Null keeps the current note, blank clears it.</summary>
    public string? AdminNote { get; set; }
}

/// <summary>POST/PUT /events.</summary>
public class CampusEventRequest
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? BuildingId { get; set; }
    public string? RoomId { get; set; }
    public string? LocationNote { get; set; }
    public DateTime? StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    /// <summary>Admin only: publish right away. Ignored for Employees.</summary>
    public bool? Publish { get; set; }
}

/// <summary>Admin decision on an event or a change request; rejecting needs a note.</summary>
public class ReviewRequest
{
    public bool? Approve { get; set; }
    public string? Note { get; set; }
}

/// <summary>POST /admin/area-assignments: exactly one of CampusId / BuildingId.</summary>
public class AreaAssignmentRequest
{
    public string? UserId { get; set; }
    public string? CampusId { get; set; }
    public string? BuildingId { get; set; }
}

/// <summary>POST /guest/chat.</summary>
public class GuestChatRequest
{
    public string? Message { get; set; }
}
