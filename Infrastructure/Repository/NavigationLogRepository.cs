using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using Supabase.Postgrest;
using Supabase.Postgrest.Interfaces;

namespace CO4029_BE.Infrastructure.Repository;

public record NavigationLogFilter(string? UserId, string? EventType, string? BuildingId, DateTime FromUtc, DateTime ToUtc);

public interface INavigationLogRepository : IRepository<NavigationLog>
{
    /// <summary>Logs with created_at in [from, to), oldest first, at most <paramref name="maxRows"/>.</summary>
    Task<RangeFetchResult<NavigationLog>> GetInRangeAsync(DateTime fromUtc, DateTime toUtc, string? buildingId,
        string? platform, int maxRows);

    /// <summary>Newest first.</summary>
    Task<(IEnumerable<NavigationLog> Items, int TotalItems)> GetPagedAsync(int offset, int limit, NavigationLogFilter filter);

    /// <summary>The user's latest Start/Arrive/Cancel events, newest first.</summary>
    Task<IEnumerable<NavigationLog>> GetRecentTripEventsAsync(string userId, int maxRows);

    /// <summary>Clears user_id and guest_id of the user's logs; the rows stay for the statistics.</summary>
    Task DetachUserAsync(string userId);
}

public class NavigationLogRepository : Repository<NavigationLog>, INavigationLogRepository
{
    public NavigationLogRepository(Supabase.Client client) : base(client) { }

    public Task<RangeFetchResult<NavigationLog>> GetInRangeAsync(DateTime fromUtc, DateTime toUtc, string? buildingId,
        string? platform, int maxRows)
        => FetchAllPagesAsync(() =>
        {
            var query = Table
                .Filter("created_at", Constants.Operator.GreaterThanOrEqual, Timestamp(fromUtc))
                .Filter("created_at", Constants.Operator.LessThan, Timestamp(toUtc));
            if (!string.IsNullOrEmpty(buildingId))
                query = query.Filter("building_id", Constants.Operator.Equals, buildingId);
            if (!string.IsNullOrEmpty(platform))
                query = query.Filter("platform", Constants.Operator.Equals, platform);
            return query
                .Order("created_at", Constants.Ordering.Ascending)
                .Order("id", Constants.Ordering.Ascending);
        }, maxRows);

    public async Task<(IEnumerable<NavigationLog> Items, int TotalItems)> GetPagedAsync(int offset, int limit,
        NavigationLogFilter filter)
    {
        var total = await ApplyFilters(Client.Postgrest.Table<NavigationLog>(), filter).Count(Constants.CountType.Exact);
        var response = await ApplyFilters(Client.Postgrest.Table<NavigationLog>(), filter)
            .Order("created_at", Constants.Ordering.Descending)
            .Order("id", Constants.Ordering.Descending)
            .Range(offset, offset + limit - 1)
            .Get();
        return (response.Models, total);
    }

    public async Task<IEnumerable<NavigationLog>> GetRecentTripEventsAsync(string userId, int maxRows)
    {
        var response = await Table
            .Filter("user_id", Constants.Operator.Equals, userId)
            .Filter("event_type", Constants.Operator.NotEqual, NavigationEventTypes.Search)
            .Order("created_at", Constants.Ordering.Descending)
            .Range(0, maxRows - 1)
            .Get();
        return response.Models;
    }

    public async Task DetachUserAsync(string userId)
    {
        await Table
            .Filter("user_id", Constants.Operator.Equals, userId)
            .Set(log => log.UserId!, null)
            .Set(log => log.GuestId!, null)
            .Update(new QueryOptions { Returning = QueryOptions.ReturnType.Minimal });
    }

    private static IPostgrestTable<NavigationLog> ApplyFilters(IPostgrestTable<NavigationLog> query, NavigationLogFilter filter)
    {
        query = query
            .Filter("created_at", Constants.Operator.GreaterThanOrEqual, Timestamp(filter.FromUtc))
            .Filter("created_at", Constants.Operator.LessThan, Timestamp(filter.ToUtc));
        if (!string.IsNullOrEmpty(filter.UserId))
            query = query.Filter("user_id", Constants.Operator.Equals, filter.UserId);
        if (!string.IsNullOrEmpty(filter.EventType))
            query = query.Filter("event_type", Constants.Operator.Equals, filter.EventType);
        if (!string.IsNullOrEmpty(filter.BuildingId))
            query = query.Filter("building_id", Constants.Operator.Equals, filter.BuildingId);
        return query;
    }
}
