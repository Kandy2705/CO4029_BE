using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using Supabase.Postgrest;

namespace CO4029_BE.Infrastructure.Repository;

/// <summary>FromUtc/ToUtc keep the events that overlap [from, to).</summary>
public record CampusEventFilter(string? Status, string? BuildingId, DateTime? FromUtc, DateTime? ToUtc);

public interface ICampusEventRepository : IRepository<CampusEvent>
{
    /// <summary>Latest start first.</summary>
    Task<IEnumerable<CampusEvent>> GetFilteredAsync(CampusEventFilter filter);

    /// <summary>Published events with end ≥ now and start ≤ until, earliest start first.</summary>
    Task<IEnumerable<CampusEvent>> GetUpcomingAsync(DateTime nowUtc, DateTime untilUtc, string? buildingId);
}

public class CampusEventRepository : Repository<CampusEvent>, ICampusEventRepository
{
    public CampusEventRepository(Supabase.Client client) : base(client) { }

    public async Task<IEnumerable<CampusEvent>> GetFilteredAsync(CampusEventFilter filter)
    {
        var query = Table;
        if (!string.IsNullOrEmpty(filter.Status))
            query = query.Filter("status", Constants.Operator.Equals, filter.Status);
        if (!string.IsNullOrEmpty(filter.BuildingId))
            query = query.Filter("building_id", Constants.Operator.Equals, filter.BuildingId);
        if (filter.FromUtc.HasValue)
            query = query.Filter("end_time", Constants.Operator.GreaterThan, Timestamp(filter.FromUtc.Value));
        if (filter.ToUtc.HasValue)
            query = query.Filter("start_time", Constants.Operator.LessThan, Timestamp(filter.ToUtc.Value));
        var response = await query.Order("start_time", Constants.Ordering.Descending).Get();
        return response.Models;
    }

    public async Task<IEnumerable<CampusEvent>> GetUpcomingAsync(DateTime nowUtc, DateTime untilUtc, string? buildingId)
    {
        var query = Table
            .Filter("status", Constants.Operator.Equals, CampusEventStatuses.Published)
            .Filter("end_time", Constants.Operator.GreaterThanOrEqual, Timestamp(nowUtc))
            .Filter("start_time", Constants.Operator.LessThanOrEqual, Timestamp(untilUtc));
        if (!string.IsNullOrEmpty(buildingId))
            query = query.Filter("building_id", Constants.Operator.Equals, buildingId);
        var response = await query.Order("start_time", Constants.Ordering.Ascending).Get();
        return response.Models;
    }
}
