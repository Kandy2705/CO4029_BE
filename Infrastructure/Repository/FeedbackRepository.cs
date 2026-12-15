using CO4029_BE.Domain.Entities;
using Supabase.Postgrest;
using Supabase.Postgrest.Interfaces;

namespace CO4029_BE.Infrastructure.Repository;

public record FeedbackFilter(string? Status, string? Category, int? Rating, DateTime FromUtc, DateTime ToUtc);

public interface IFeedbackRepository : IRepository<Feedback>
{
    Task<RangeFetchResult<Feedback>> GetInRangeAsync(DateTime fromUtc, DateTime toUtc, int maxRows);

    /// <summary>Newest first.</summary>
    Task<(IEnumerable<Feedback> Items, int TotalItems)> GetPagedAsync(int offset, int limit, FeedbackFilter filter);
}

public class FeedbackRepository : Repository<Feedback>, IFeedbackRepository
{
    public FeedbackRepository(Supabase.Client client) : base(client) { }

    public Task<RangeFetchResult<Feedback>> GetInRangeAsync(DateTime fromUtc, DateTime toUtc, int maxRows)
        => FetchAllPagesAsync(() => Table
            .Filter("created_at", Constants.Operator.GreaterThanOrEqual, Timestamp(fromUtc))
            .Filter("created_at", Constants.Operator.LessThan, Timestamp(toUtc))
            .Order("created_at", Constants.Ordering.Ascending)
            .Order("id", Constants.Ordering.Ascending), maxRows);

    public async Task<(IEnumerable<Feedback> Items, int TotalItems)> GetPagedAsync(int offset, int limit, FeedbackFilter filter)
    {
        var total = await ApplyFilters(Client.Postgrest.Table<Feedback>(), filter).Count(Constants.CountType.Exact);
        var response = await ApplyFilters(Client.Postgrest.Table<Feedback>(), filter)
            .Order("created_at", Constants.Ordering.Descending)
            .Order("id", Constants.Ordering.Descending)
            .Range(offset, offset + limit - 1)
            .Get();
        return (response.Models, total);
    }

    private static IPostgrestTable<Feedback> ApplyFilters(IPostgrestTable<Feedback> query, FeedbackFilter filter)
    {
        query = query
            .Filter("created_at", Constants.Operator.GreaterThanOrEqual, Timestamp(filter.FromUtc))
            .Filter("created_at", Constants.Operator.LessThan, Timestamp(filter.ToUtc));
        if (!string.IsNullOrEmpty(filter.Status))
            query = query.Filter("status", Constants.Operator.Equals, filter.Status);
        if (!string.IsNullOrEmpty(filter.Category))
            query = query.Filter("category", Constants.Operator.Equals, filter.Category);
        if (filter.Rating.HasValue)
            query = query.Filter("rating", Constants.Operator.Equals, filter.Rating.Value.ToString());
        return query;
    }
}
