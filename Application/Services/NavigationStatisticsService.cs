using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;
using Microsoft.Extensions.Logging;

namespace CO4029_BE.Application.Services;

/// <summary>Access statistics, aggregated in memory from the logs of the period.</summary>
public class NavigationStatisticsService
{
    /// <summary>Upper bound of rows read for one report; above it the report is computed on the first rows.</summary>
    public const int MaxRows = 100_000;
    private const int TopCount = 10;

    private readonly INavigationLogRepository logs;
    private readonly IBuildingRepository buildings;
    private readonly ICurrentUserResolver currentUser;
    private readonly TimeProvider time;
    private readonly ILogger<NavigationStatisticsService> logger;

    public NavigationStatisticsService(INavigationLogRepository logs, IBuildingRepository buildings,
        ICurrentUserResolver currentUser, TimeProvider time, ILogger<NavigationStatisticsService> logger)
    {
        this.logs = logs;
        this.buildings = buildings;
        this.currentUser = currentUser;
        this.time = time;
        this.logger = logger;
    }

    public async Task<NavigationStatisticsResponse> GetAsync(string accessToken, string? from, string? to,
        string? campusId, string? buildingId, string? platform)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireStaff(user);
        var period = ReportingPeriod.Resolve(from, to, time.GetUtcNow().UtcDateTime);
        var platformFilter = platform == null ? null
            : ClientPlatforms.Values.Normalize(platform) ?? throw new ArgumentException("platform không hợp lệ");

        var fetched = await logs.GetInRangeAsync(period.FromUtc, period.ToUtc, InputValidator.OptionalId(buildingId),
            platformFilter, MaxRows);
        if (fetched.Truncated)
            logger.LogWarning("Navigation statistics for {From:o}..{To:o} stopped at {MaxRows} rows", period.FromUtc,
                period.ToUtc, MaxRows);

        var allBuildings = (await buildings.GetAllAsync()).Where(b => b.ID != null).ToList();
        IEnumerable<NavigationLog> rows = fetched.Items;
        var campus = InputValidator.OptionalId(campusId);
        if (campus != null)
        {
            var inCampus = allBuildings.Where(b => b.CampusId == campus).Select(b => b.ID!).ToHashSet();
            rows = rows.Where(log => log.BuildingId != null && inCampus.Contains(log.BuildingId));
        }
        var buildingNames = allBuildings.ToDictionary(b => b.ID!, b => b.Name);
        return Aggregate(rows.ToList(), period, buildingNames);
    }

    public static NavigationStatisticsResponse Aggregate(IReadOnlyList<NavigationLog> rows, ReportingPeriod period,
        IReadOnlyDictionary<string, string?> buildingNames)
    {
        int Count(string type) => rows.Count(log => log.EventType == type);
        var navigations = Count(NavigationEventTypes.NavigationStart);
        var arrivals = Count(NavigationEventTypes.NavigationArrive);

        var guestRows = rows.Where(log => log.UserId == null).ToList();
        var guestKeys = guestRows
            .Select(log => log.GuestId ?? (log.SessionId != null ? "session:" + log.SessionId : null))
            .Where(key => key != null)
            .Distinct()
            .Count();

        var topDestinations = rows
            .GroupBy(log => log.BuildingId != null
                ? "building:" + log.BuildingId
                : "name:" + (log.DestinationName ?? string.Empty).Trim().ToLowerInvariant())
            .Select(group =>
            {
                var first = group.First();
                var name = first.BuildingId != null ? buildingNames.GetValueOrDefault(first.BuildingId) : null;
                return new DestinationStatistic
                {
                    BuildingId = first.BuildingId,
                    // A logged name may be spelled several ways: show the most common spelling.
                    DestinationName = name ?? group
                        .GroupBy(log => log.DestinationName?.Trim())
                        .OrderByDescending(spelling => spelling.Count())
                        .ThenBy(spelling => spelling.Key, StringComparer.Ordinal)
                        .First().Key,
                    Searches = group.Count(log => log.EventType == NavigationEventTypes.Search),
                    Navigations = group.Count(log => log.EventType == NavigationEventTypes.NavigationStart),
                    Arrivals = group.Count(log => log.EventType == NavigationEventTypes.NavigationArrive)
                };
            })
            .Where(stat => stat.Searches + stat.Navigations + stat.Arrivals > 0)
            .OrderByDescending(stat => stat.Navigations)
            .ThenByDescending(stat => stat.Searches)
            .ThenBy(stat => stat.DestinationName, StringComparer.OrdinalIgnoreCase)
            .Take(TopCount)
            .ToList();

        var topQueries = rows
            .Where(log => log.EventType == NavigationEventTypes.Search && !string.IsNullOrWhiteSpace(log.Query))
            .GroupBy(log => log.Query!.Trim().ToLowerInvariant())
            .Select(group => new QueryStatistic { Query = group.Key, Count = group.Count() })
            .OrderByDescending(stat => stat.Count)
            .ThenBy(stat => stat.Query, StringComparer.Ordinal)
            .Take(TopCount)
            .ToList();

        var rowsByDay = rows.ToLookup(log => VietnamTime.Date(log.CreatedAt.UtcDateTime));
        var byDay = VietnamTime.Days(period.FromUtc, period.ToUtc)
            .Select(day => new DayStatistic
            {
                Date = VietnamTime.Format(day),
                Searches = rowsByDay[day].Count(log => log.EventType == NavigationEventTypes.Search),
                Navigations = rowsByDay[day].Count(log => log.EventType == NavigationEventTypes.NavigationStart),
                Arrivals = rowsByDay[day].Count(log => log.EventType == NavigationEventTypes.NavigationArrive)
            })
            .ToList();

        var startsByHour = rows
            .Where(log => log.EventType == NavigationEventTypes.NavigationStart)
            .ToLookup(log => VietnamTime.FromUtc(log.CreatedAt.UtcDateTime).Hour);
        var byHour = Enumerable.Range(0, 24)
            .Select(hour => new HourStatistic { Hour = hour, Count = startsByHour[hour].Count() })
            .ToList();

        var byPlatform = rows
            .GroupBy(log => log.Platform ?? ClientPlatforms.Other)
            .Select(group => new PlatformStatistic { Platform = group.Key, Count = group.Count() })
            .OrderByDescending(stat => stat.Count)
            .ThenBy(stat => stat.Platform, StringComparer.Ordinal)
            .ToList();

        return new NavigationStatisticsResponse
        {
            From = period.FromUtc,
            To = period.ToUtc,
            TotalSearches = Count(NavigationEventTypes.Search),
            TotalNavigations = navigations,
            TotalArrivals = arrivals,
            TotalCancellations = Count(NavigationEventTypes.NavigationCancel),
            ArrivalRate = navigations == 0 ? 0 : Math.Round(arrivals / (double)navigations, 4),
            UniqueUsers = rows.Where(log => log.UserId != null).Select(log => log.UserId).Distinct().Count(),
            GuestSessions = guestKeys,
            TopDestinations = topDestinations,
            TopQueries = topQueries,
            ByDay = byDay,
            ByHour = byHour,
            ByPlatform = byPlatform
        };
    }
}
