using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Tests.Fakes;

/// <summary>Dictionary-backed repository; ids are generated like the database default.</summary>
public class InMemoryRepository<T> : IRepository<T> where T : BaseModel, new()
{
    private readonly Func<T, string?> _getId;
    private readonly Action<T, string> _setId;
    public Dictionary<string, T> Items { get; } = new();

    public InMemoryRepository(Func<T, string?> getId, Action<T, string> setId)
    {
        _getId = getId;
        _setId = setId;
    }

    public Task<IEnumerable<T>> GetAllAsync() => Task.FromResult<IEnumerable<T>>(Items.Values.ToList());

    public Task<T?> GetByIdAsync(string id) => Task.FromResult(Items.GetValueOrDefault(id));

    public virtual Task<T> CreateAsync(T entity)
    {
        var id = _getId(entity);
        if (string.IsNullOrEmpty(id))
        {
            id = Guid.NewGuid().ToString();
            _setId(entity, id);
        }
        Items[id] = entity;
        return Task.FromResult(entity);
    }

    public Task UpdateAsync(string id, T entity)
    {
        if (Items.ContainsKey(id))
            Items[id] = entity;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string id)
    {
        Items.Remove(id);
        return Task.CompletedTask;
    }

    public Task<int> CountAsync() => Task.FromResult(Items.Count);
}

public class InMemoryOtpRepository : InMemoryRepository<OtpCode>, IOtpCodeRepository
{
    public InMemoryOtpRepository() : base(o => o.id, (o, id) => o.id = id) { }

    public Task<IEnumerable<OtpCode>> GetByKeyAsync(string key)
        => Task.FromResult<IEnumerable<OtpCode>>(Items.Values.Where(o => o.email == key).ToList());
}

public class InMemoryUserRepository : InMemoryRepository<User>, IUserRepository
{
    public InMemoryUserRepository() : base(u => u.id, (u, id) => u.id = id) { }

    public Task<User?> GetByEmailAsync(string email)
        => Task.FromResult(Items.Values.FirstOrDefault(u => u.email == email));

    public Task<(IEnumerable<User> Items, int TotalItems)> GetPagedAsync(
        int offset, int limit, string? search, string? role, bool? isActive)
    {
        var all = Items.Values.ToList();
        return Task.FromResult<(IEnumerable<User>, int)>((all.Skip(offset).Take(limit), all.Count));
    }

    public Task<int> CountByActiveAsync(bool isActive)
        => Task.FromResult(Items.Values.Count(u => u.is_active == isActive));

    public Task<IEnumerable<User>> GetByIdsAsync(IEnumerable<string> ids)
    {
        var wanted = ids.ToHashSet();
        return Task.FromResult<IEnumerable<User>>(Items.Values.Where(u => u.id != null && wanted.Contains(u.id)).ToList());
    }
}

public class InMemoryBuildingRepository : InMemoryRepository<Building>, IBuildingRepository
{
    public InMemoryBuildingRepository() : base(b => b.ID, (b, id) => b.ID = id) { }

    public Task<IEnumerable<Building>> GetBuildingsByUserId(string userID)
        => Task.FromResult<IEnumerable<Building>>(Items.Values.Where(b => b.UserId == userID).ToList());

    public Task<IEnumerable<Building>> GetByCampusIdAsync(string campusId)
        => Task.FromResult<IEnumerable<Building>>(Items.Values.Where(b => b.CampusId == campusId).ToList());
}

public class InMemoryCampusRepository : InMemoryRepository<Campus>, ICampusRepository
{
    public InMemoryCampusRepository() : base(c => c.Id, (c, id) => c.Id = id) { }
}

public class InMemoryBuildingEntranceRepository : InMemoryRepository<BuildingEntrance>, IBuildingEntranceRepository
{
    public InMemoryBuildingEntranceRepository() : base(e => e.Id, (e, id) => e.Id = id) { }

    public Task<IEnumerable<BuildingEntrance>> GetByBuildingIdAsync(string buildingId)
        => Task.FromResult<IEnumerable<BuildingEntrance>>(Items.Values.Where(e => e.BuildingId == buildingId).ToList());
}

public class InMemoryFloorRepository : InMemoryRepository<Floor>, IFloorRepository
{
    public InMemoryFloorRepository() : base(f => f.Id, (f, id) => f.Id = id) { }

    public Task<IEnumerable<Floor>> GetByBuildingIdAsync(string buildingId)
        => Task.FromResult<IEnumerable<Floor>>(Items.Values.Where(f => f.BuildingId == buildingId).ToList());
}

public class InMemoryRoomRepository : InMemoryRepository<Room>, IRoomRepository
{
    public InMemoryRoomRepository() : base(r => r.Id, (r, id) => r.Id = id) { }

    public Task<IEnumerable<Room>> GetByFloorIdAsync(string floorId)
        => Task.FromResult<IEnumerable<Room>>(Items.Values.Where(r => r.FloorId == floorId).ToList());
}

public class InMemoryCategoryRepository : InMemoryRepository<Category>, ICategoryRepository
{
    public InMemoryCategoryRepository() : base(c => c.ID, (c, id) => c.ID = id) { }
}

public class InMemoryQuestionRepository : InMemoryRepository<Question>, IQuestionRepository
{
    public InMemoryQuestionRepository() : base(q => q.ID, (q, id) => q.ID = id) { }

    public Task<IEnumerable<Question>> GetQuestionsByCategory(string categoryId)
        => Task.FromResult<IEnumerable<Question>>(Items.Values.Where(q => q.CategoryID == categoryId).ToList());

    public Task<IEnumerable<Question>> GetQuestionsByUser(string userId)
        => Task.FromResult<IEnumerable<Question>>(Items.Values.Where(q => q.UserID == userId).ToList());
}

public class InMemoryAnswerRepository : InMemoryRepository<Answer>, IAnswerRepository
{
    public InMemoryAnswerRepository() : base(a => a.ID, (a, id) => a.ID = id) { }

    public Task<IEnumerable<Answer>> GetAnswersByUser(string userId)
        => Task.FromResult<IEnumerable<Answer>>(Items.Values.Where(a => a.UserID == userId).ToList());

    public Task<IEnumerable<Answer>> GetAnswersByQuestion(string questionId)
        => Task.FromResult<IEnumerable<Answer>>(Items.Values.Where(a => a.QuestionID == questionId).ToList());
}

public class InMemoryNavigationLogRepository : InMemoryRepository<NavigationLog>, INavigationLogRepository
{
    public InMemoryNavigationLogRepository() : base(l => l.Id, (l, id) => l.Id = id) { }

    public Task<RangeFetchResult<NavigationLog>> GetInRangeAsync(DateTime fromUtc, DateTime toUtc, string? buildingId,
        string? platform, int maxRows)
    {
        var all = Items.Values
            .Where(l => l.CreatedAt.UtcDateTime >= fromUtc && l.CreatedAt.UtcDateTime < toUtc)
            .Where(l => buildingId == null || l.BuildingId == buildingId)
            .Where(l => platform == null || l.Platform == platform)
            .OrderBy(l => l.CreatedAt).ThenBy(l => l.Id)
            .ToList();
        return Task.FromResult(new RangeFetchResult<NavigationLog>(all.Take(maxRows).ToList(), all.Count > maxRows));
    }

    public Task<(IEnumerable<NavigationLog> Items, int TotalItems)> GetPagedAsync(int offset, int limit, NavigationLogFilter filter)
    {
        var all = Items.Values
            .Where(l => l.CreatedAt.UtcDateTime >= filter.FromUtc && l.CreatedAt.UtcDateTime < filter.ToUtc)
            .Where(l => filter.UserId == null || l.UserId == filter.UserId)
            .Where(l => filter.EventType == null || l.EventType == filter.EventType)
            .Where(l => filter.BuildingId == null || l.BuildingId == filter.BuildingId)
            .OrderByDescending(l => l.CreatedAt)
            .ToList();
        return Task.FromResult<(IEnumerable<NavigationLog>, int)>((all.Skip(offset).Take(limit).ToList(), all.Count));
    }

    public Task<IEnumerable<NavigationLog>> GetRecentTripEventsAsync(string userId, int maxRows)
        => Task.FromResult<IEnumerable<NavigationLog>>(Items.Values
            .Where(l => l.UserId == userId && l.EventType != NavigationEventTypes.Search)
            .OrderByDescending(l => l.CreatedAt)
            .Take(maxRows)
            .ToList());

    public Task DetachUserAsync(string userId)
    {
        foreach (var log in Items.Values.Where(l => l.UserId == userId))
        {
            log.UserId = null;
            log.GuestId = null;
        }
        return Task.CompletedTask;
    }
}

public class InMemoryErrorLogRepository : InMemoryRepository<ErrorLog>, IErrorLogRepository
{
    public InMemoryErrorLogRepository() : base(e => e.Id, (e, id) => e.Id = id) { }

    public bool Fail { get; set; }

    // The API writes its own errors from a background task.
    public override Task<ErrorLog> CreateAsync(ErrorLog entity)
    {
        if (Fail)
            throw new HttpRequestException("database unavailable");
        lock (Items)
            return base.CreateAsync(entity);
    }

    public List<ErrorLog> Snapshot()
    {
        lock (Items)
            return Items.Values.ToList();
    }

    public Task<RangeFetchResult<ErrorLog>> GetInRangeAsync(DateTime fromUtc, DateTime toUtc, int maxRows)
    {
        var all = Items.Values.Where(e => e.CreatedAt.UtcDateTime >= fromUtc && e.CreatedAt.UtcDateTime < toUtc).ToList();
        return Task.FromResult(new RangeFetchResult<ErrorLog>(all.Take(maxRows).ToList(), all.Count > maxRows));
    }

    public Task<(IEnumerable<ErrorLog> Items, int TotalItems)> GetPagedAsync(int offset, int limit, ErrorLogFilter filter)
    {
        var all = Items.Values
            .Where(e => e.CreatedAt.UtcDateTime >= filter.FromUtc && e.CreatedAt.UtcDateTime < filter.ToUtc)
            .Where(e => filter.Source == null || e.Source == filter.Source)
            .Where(e => filter.Level == null || e.Level == filter.Level)
            .Where(e => filter.Resolved == null || e.Resolved == filter.Resolved)
            .Where(e => filter.Search == null || (e.Message ?? "").Contains(filter.Search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.CreatedAt)
            .ToList();
        return Task.FromResult<(IEnumerable<ErrorLog>, int)>((all.Skip(offset).Take(limit).ToList(), all.Count));
    }
}

public class InMemoryFeedbackRepository : InMemoryRepository<Feedback>, IFeedbackRepository
{
    public InMemoryFeedbackRepository() : base(f => f.Id, (f, id) => f.Id = id) { }

    public Task<RangeFetchResult<Feedback>> GetInRangeAsync(DateTime fromUtc, DateTime toUtc, int maxRows)
    {
        var all = Items.Values.Where(f => f.CreatedAt.UtcDateTime >= fromUtc && f.CreatedAt.UtcDateTime < toUtc).ToList();
        return Task.FromResult(new RangeFetchResult<Feedback>(all.Take(maxRows).ToList(), all.Count > maxRows));
    }

    public Task<(IEnumerable<Feedback> Items, int TotalItems)> GetPagedAsync(int offset, int limit, FeedbackFilter filter)
    {
        var all = Items.Values
            .Where(f => f.CreatedAt.UtcDateTime >= filter.FromUtc && f.CreatedAt.UtcDateTime < filter.ToUtc)
            .Where(f => filter.Status == null || f.Status == filter.Status)
            .Where(f => filter.Category == null || f.Category == filter.Category)
            .Where(f => filter.Rating == null || f.Rating == filter.Rating)
            .OrderByDescending(f => f.CreatedAt)
            .ToList();
        return Task.FromResult<(IEnumerable<Feedback>, int)>((all.Skip(offset).Take(limit).ToList(), all.Count));
    }
}

public class InMemoryCampusEventRepository : InMemoryRepository<CampusEvent>, ICampusEventRepository
{
    public InMemoryCampusEventRepository() : base(e => e.Id, (e, id) => e.Id = id) { }

    public Task<IEnumerable<CampusEvent>> GetFilteredAsync(CampusEventFilter filter)
        => Task.FromResult<IEnumerable<CampusEvent>>(Items.Values
            .Where(e => filter.Status == null || e.Status == filter.Status)
            .Where(e => filter.BuildingId == null || e.BuildingId == filter.BuildingId)
            .Where(e => filter.FromUtc == null || e.EndTime.UtcDateTime > filter.FromUtc)
            .Where(e => filter.ToUtc == null || e.StartTime.UtcDateTime < filter.ToUtc)
            .OrderByDescending(e => e.StartTime)
            .ToList());

    public Task<IEnumerable<CampusEvent>> GetUpcomingAsync(DateTime nowUtc, DateTime untilUtc, string? buildingId)
        => Task.FromResult<IEnumerable<CampusEvent>>(Items.Values
            .Where(e => e.Status == CampusEventStatuses.Published)
            .Where(e => e.EndTime.UtcDateTime >= nowUtc && e.StartTime.UtcDateTime <= untilUtc)
            .Where(e => buildingId == null || e.BuildingId == buildingId)
            .OrderBy(e => e.StartTime)
            .ToList());
}

public class InMemoryContentChangeRequestRepository : InMemoryRepository<ContentChangeRequest>, IContentChangeRequestRepository
{
    public InMemoryContentChangeRequestRepository() : base(r => r.Id, (r, id) => r.Id = id) { }

    public Task<IEnumerable<ContentChangeRequest>> GetFilteredAsync(string? status, string? requestedBy)
        => Task.FromResult<IEnumerable<ContentChangeRequest>>(Items.Values
            .Where(r => status == null || r.Status == status)
            .Where(r => requestedBy == null || r.RequestedBy == requestedBy)
            .OrderByDescending(r => r.CreatedAt)
            .ToList());
}

public class InMemoryStaffAreaAssignmentRepository : InMemoryRepository<StaffAreaAssignment>, IStaffAreaAssignmentRepository
{
    public InMemoryStaffAreaAssignmentRepository() : base(a => a.Id, (a, id) => a.Id = id) { }

    public Task<IEnumerable<StaffAreaAssignment>> GetByUserIdAsync(string userId)
        => Task.FromResult<IEnumerable<StaffAreaAssignment>>(Items.Values.Where(a => a.UserId == userId).ToList());
}
