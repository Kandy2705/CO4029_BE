using CO4029_BE.Domain.Entities;
using Supabase.Postgrest;
using Supabase.Postgrest.Interfaces;

namespace CO4029_BE.Infrastructure.Repository;

public record ErrorLogFilter(string? Source, string? Level, bool? Resolved, string? Search, DateTime FromUtc, DateTime ToUtc);

public interface IErrorLogRepository : IRepository<ErrorLog>
{
    Task<RangeFetchResult<ErrorLog>> GetInRangeAsync(DateTime fromUtc, DateTime toUtc, int maxRows);

    /// <summary>Newest first.</summary>
    Task<(IEnumerable<ErrorLog> Items, int TotalItems)> GetPagedAsync(int offset, int limit, ErrorLogFilter filter);
}

public class ErrorLogRepository : Repository<ErrorLog>, IErrorLogRepository
{
    public ErrorLogRepository(Supabase.Client client) : base(client) { }

    public Task<RangeFetchResult<ErrorLog>> GetInRangeAsync(DateTime fromUtc, DateTime toUtc, int maxRows)
        => FetchAllPagesAsync(() => Table
            .Filter("created_at", Constants.Operator.GreaterThanOrEqual, Timestamp(fromUtc))
            .Filter("created_at", Constants.Operator.LessThan, Timestamp(toUtc))
            .Order("created_at", Constants.Ordering.Ascending)
            .Order("id", Constants.Ordering.Ascending), maxRows);

    public async Task<(IEnumerable<ErrorLog> Items, int TotalItems)> GetPagedAsync(int offset, int limit, ErrorLogFilter filter)
    {
        var total = await ApplyFilters(Client.Postgrest.Table<ErrorLog>(), filter).Count(Constants.CountType.Exact);
        var response = await ApplyFilters(Client.Postgrest.Table<ErrorLog>(), filter)
            .Order("created_at", Constants.Ordering.Descending)
            .Order("id", Constants.Ordering.Descending)
            .Range(offset, offset + limit - 1)
            .Get();
        return (response.Models, total);
    }

    private static IPostgrestTable<ErrorLog> ApplyFilters(IPostgrestTable<ErrorLog> query, ErrorLogFilter filter)
    {
        query = query
            .Filter("created_at", Constants.Operator.GreaterThanOrEqual, Timestamp(filter.FromUtc))
            .Filter("created_at", Constants.Operator.LessThan, Timestamp(filter.ToUtc));
        if (!string.IsNullOrEmpty(filter.Source))
            query = query.Filter("source", Constants.Operator.Equals, filter.Source);
        if (!string.IsNullOrEmpty(filter.Level))
            query = query.Filter("level", Constants.Operator.Equals, filter.Level);
        if (filter.Resolved.HasValue)
            query = query.Filter("resolved", Constants.Operator.Equals, filter.Resolved.Value ? "true" : "false");
        if (!string.IsNullOrEmpty(filter.Search))
            query = query.Filter("message", Constants.Operator.ILike, $"%{filter.Search}%");
        return query;
    }
}
