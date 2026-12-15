using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>Search/navigation events from the app, the user's route history and the admin log list.</summary>
public class NavigationLogService
{
    public const int MaxTextLength = 200;
    public const int MaxHistoryEvents = 1000;

    private readonly INavigationLogRepository logs;
    private readonly IBuildingRepository buildings;
    private readonly IRoomRepository rooms;
    private readonly IFloorRepository floors;
    private readonly IUserRepository users;
    private readonly ICurrentUserResolver currentUser;
    private readonly TimeProvider time;

    public NavigationLogService(INavigationLogRepository logs, IBuildingRepository buildings, IRoomRepository rooms,
        IFloorRepository floors, IUserRepository users, ICurrentUserResolver currentUser, TimeProvider time)
    {
        this.logs = logs;
        this.buildings = buildings;
        this.rooms = rooms;
        this.floors = floors;
        this.users = users;
        this.currentUser = currentUser;
        this.time = time;
    }

    /// <summary>Guests are stored with their X-Guest-Id; signed-in users with their user id only.</summary>
    public async Task<IdResponse> CreateAsync(NavigationLogRequest request, string? accessToken, string? guestId)
    {
        var user = await currentUser.ResolveOptionalAsync(accessToken);
        var eventType = NavigationEventTypes.Values.Normalize(request.EventType)
            ?? throw new ArgumentException("eventType không hợp lệ");
        var log = new NavigationLog
        {
            UserId = user?.id,
            GuestId = user == null ? guestId : null,
            SessionId = InputValidator.OptionalText(request.SessionId, 64, "sessionId"),
            EventType = eventType,
            DestinationName = InputValidator.RequireText(request.DestinationName, MaxTextLength, "destinationName"),
            Query = eventType == NavigationEventTypes.Search
                ? InputValidator.OptionalText(request.Query, MaxTextLength, "query")
                : null,
            Platform = ClientPlatforms.Normalize(request.Platform),
            DistanceMeters = InputValidator.OptionalNonNegative(request.DistanceMeters, "distanceMeters"),
            DurationSeconds = InputValidator.OptionalNonNegative(request.DurationSeconds, "durationSeconds"),
            CreatedAt = time.GetUtcNow()
        };

        // Logging never fails because of a stale id: unknown ids are stored as null.
        var buildingId = InputValidator.OptionalId(request.BuildingId);
        if (buildingId != null && await buildings.GetByIdAsync(buildingId) != null)
            log.BuildingId = buildingId;
        var roomId = InputValidator.OptionalId(request.RoomId);
        var room = roomId == null ? null : await rooms.GetByIdAsync(roomId);
        if (room != null)
        {
            log.RoomId = roomId;
            if (log.BuildingId == null && room.FloorId != null)
                log.BuildingId = (await floors.GetByIdAsync(room.FloorId))?.BuildingId;
        }

        var created = await logs.CreateAsync(log);
        return new IdResponse { Id = created.Id };
    }

    /// <summary>The signed-in user's trips, newest first: one per NavigationStart session.</summary>
    public async Task<IEnumerable<RouteHistoryItem>> GetHistoryAsync(string accessToken, int limit)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        if (limit is < 1 or > 100)
            throw new ArgumentException("limit phải nằm trong khoảng 1 đến 100.");
        var events = await logs.GetRecentTripEventsAsync(user.id!, MaxHistoryEvents);
        return BuildHistory(events).Take(limit).ToList();
    }

    /// <summary>Detaches the user's logs from their account; the rows stay for the statistics.</summary>
    public async Task<bool> ClearHistoryAsync(string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        await logs.DetachUserAsync(user.id!);
        return true;
    }

    public static IEnumerable<RouteHistoryItem> BuildHistory(IEnumerable<NavigationLog> events)
    {
        var list = events.ToList();
        var endsBySession = list
            .Where(e => e.SessionId != null && e.EventType is NavigationEventTypes.NavigationArrive
                or NavigationEventTypes.NavigationCancel)
            .GroupBy(e => e.SessionId!)
            .ToDictionary(group => group.Key, group => group.MaxBy(e => e.CreatedAt)!);

        var starts = list.Where(e => e.EventType == NavigationEventTypes.NavigationStart);
        // Several starts with the same session id are one trip: the first start counts.
        var trips = starts
            .GroupBy(e => e.SessionId ?? "\0" + e.Id)
            .Select(group => group.MinBy(e => e.CreatedAt)!);

        return trips
            .Select(start =>
            {
                var end = start.SessionId != null ? endsBySession.GetValueOrDefault(start.SessionId) : null;
                return new RouteHistoryItem
                {
                    SessionId = start.SessionId,
                    DestinationName = start.DestinationName,
                    BuildingId = start.BuildingId,
                    RoomId = start.RoomId,
                    StartedAt = start.CreatedAt.UtcDateTime,
                    EndedAt = end?.CreatedAt.UtcDateTime,
                    Status = end?.EventType switch
                    {
                        NavigationEventTypes.NavigationArrive => RouteStatuses.Arrived,
                        NavigationEventTypes.NavigationCancel => RouteStatuses.Cancelled,
                        _ => RouteStatuses.Started
                    },
                    DistanceMeters = end?.DistanceMeters ?? start.DistanceMeters,
                    DurationSeconds = end?.DurationSeconds ?? start.DurationSeconds
                };
            })
            .OrderByDescending(item => item.StartedAt);
    }

    /// <summary>Admin: every log with who and where.</summary>
    public async Task<PagedResponse<NavigationLogResponse>> GetLogsForAdminAsync(string accessToken, int page, int pageSize,
        string? userId, string? eventType, string? buildingId, string? from, string? to)
    {
        var admin = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireAdmin(admin);
        InputValidator.RequirePaging(page, pageSize);
        var type = eventType == null ? null
            : NavigationEventTypes.Values.Normalize(eventType) ?? throw new ArgumentException("eventType không hợp lệ");
        var period = ReportingPeriod.Resolve(from, to, time.GetUtcNow().UtcDateTime);

        var (items, total) = await logs.GetPagedAsync((page - 1) * pageSize, pageSize, new NavigationLogFilter(
            InputValidator.OptionalId(userId), type, InputValidator.OptionalId(buildingId), period.FromUtc, period.ToUtc));
        var list = items.ToList();
        var people = await users.GetMapAsync(list.Select(log => log.UserId));
        var buildingNames = await BuildingNames(list.Select(log => log.BuildingId));

        return PagedResponse<NavigationLogResponse>.Create(list.Select(log => new NavigationLogResponse
        {
            Id = log.Id,
            EventType = log.EventType,
            SessionId = log.SessionId,
            UserId = log.UserId,
            UserName = people.Find(log.UserId)?.name,
            UserEmail = people.Find(log.UserId)?.email,
            IsGuest = log.UserId == null,
            BuildingId = log.BuildingId,
            BuildingName = log.BuildingId != null ? buildingNames.GetValueOrDefault(log.BuildingId) : null,
            RoomId = log.RoomId,
            DestinationName = log.DestinationName,
            Query = log.Query,
            Platform = log.Platform,
            DistanceMeters = log.DistanceMeters,
            DurationSeconds = log.DurationSeconds,
            CreatedAt = log.CreatedAt.UtcDateTime
        }).ToList(), page, pageSize, total);
    }

    private async Task<Dictionary<string, string?>> BuildingNames(IEnumerable<string?> ids)
    {
        if (!ids.Any(id => id != null))
            return new Dictionary<string, string?>();
        return (await buildings.GetAllAsync()).Where(b => b.ID != null).ToDictionary(b => b.ID!, b => b.Name);
    }
}
