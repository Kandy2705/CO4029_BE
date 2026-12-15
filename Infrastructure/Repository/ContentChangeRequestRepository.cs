using CO4029_BE.Domain.Entities;
using Supabase.Postgrest;

namespace CO4029_BE.Infrastructure.Repository;

public interface IContentChangeRequestRepository : IRepository<ContentChangeRequest>
{
    /// <summary>Newest first; null arguments do not filter.</summary>
    Task<IEnumerable<ContentChangeRequest>> GetFilteredAsync(string? status, string? requestedBy);
}

public class ContentChangeRequestRepository : Repository<ContentChangeRequest>, IContentChangeRequestRepository
{
    public ContentChangeRequestRepository(Supabase.Client client) : base(client) { }

    public async Task<IEnumerable<ContentChangeRequest>> GetFilteredAsync(string? status, string? requestedBy)
    {
        var query = Table;
        if (!string.IsNullOrEmpty(status))
            query = query.Filter("status", Constants.Operator.Equals, status);
        if (!string.IsNullOrEmpty(requestedBy))
            query = query.Filter("requested_by", Constants.Operator.Equals, requestedBy);
        var response = await query.Order("created_at", Constants.Ordering.Descending).Get();
        return response.Models;
    }
}
