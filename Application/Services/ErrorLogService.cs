using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;
using Microsoft.Extensions.Logging;

namespace CO4029_BE.Application.Services;

/// <summary>Errors reported by the app, and the admin view of the error log.</summary>
public class ErrorLogService
{
    public const int MaxMessageLength = 1000;
    public const int MaxDetailLength = 8000;
    public const int MaxContextLength = 200;
    public const int MaxAppVersionLength = 50;
    public const int MaxNoteLength = 1000;

    private readonly IErrorLogRepository errors;
    private readonly IUserRepository users;
    private readonly ICurrentUserResolver currentUser;
    private readonly TimeProvider time;
    private readonly ILogger<ErrorLogService> logger;

    public ErrorLogService(IErrorLogRepository errors, IUserRepository users, ICurrentUserResolver currentUser,
        TimeProvider time, ILogger<ErrorLogService> logger)
    {
        this.errors = errors;
        this.users = users;
        this.currentUser = currentUser;
        this.time = time;
        this.logger = logger;
    }

    /// <summary>An error reported by the app (source is always App).</summary>
    public async Task<IdResponse> ReportAsync(ErrorReportRequest request, string? accessToken, string? guestId)
    {
        var user = await currentUser.ResolveOptionalAsync(accessToken);
        var entry = new ErrorLog
        {
            Source = ErrorSources.App,
            Level = ErrorLevels.Values.Normalize(request.Level) ?? throw new ArgumentException("level không hợp lệ"),
            Message = InputValidator.RequireText(request.Message, MaxMessageLength, "message"),
            Detail = InputValidator.OptionalText(request.Detail, MaxDetailLength, "detail"),
            Context = InputValidator.OptionalText(request.Context, MaxContextLength, "context"),
            UserId = user?.id,
            GuestId = user == null ? guestId : null,
            Platform = ClientPlatforms.Normalize(request.Platform),
            AppVersion = InputValidator.OptionalText(request.AppVersion, MaxAppVersionLength, "appVersion"),
            CreatedAt = time.GetUtcNow()
        };
        var created = await errors.CreateAsync(entry);
        return new IdResponse { Id = created.Id };
    }

    public async Task<PagedResponse<ErrorLogResponse>> GetLogsAsync(string accessToken, int page, int pageSize,
        string? source, string? level, bool? resolved, string? search, string? from, string? to)
    {
        await RequireAdmin(accessToken);
        InputValidator.RequirePaging(page, pageSize);
        var period = ReportingPeriod.Resolve(from, to, time.GetUtcNow().UtcDateTime);
        var filter = new ErrorLogFilter(
            source == null ? null : ErrorSources.Values.Normalize(source) ?? throw new ArgumentException("source không hợp lệ"),
            level == null ? null : ErrorLevels.Values.Normalize(level) ?? throw new ArgumentException("level không hợp lệ"),
            resolved,
            InputValidator.OptionalText(search, MaxContextLength, "search"),
            period.FromUtc, period.ToUtc);

        var (items, total) = await errors.GetPagedAsync((page - 1) * pageSize, pageSize, filter);
        var list = items.ToList();
        var people = await users.GetMapAsync(list.SelectMany(e => new[] { e.UserId, e.ResolvedBy }));
        return PagedResponse<ErrorLogResponse>.Create(list.Select(e => ToResponse(e, people)).ToList(), page, pageSize, total);
    }

    public async Task<ErrorLogSummaryResponse> GetSummaryAsync(string accessToken, string? from, string? to)
    {
        await RequireAdmin(accessToken);
        var period = ReportingPeriod.Resolve(from, to, time.GetUtcNow().UtcDateTime);
        var fetched = await errors.GetInRangeAsync(period.FromUtc, period.ToUtc, NavigationStatisticsService.MaxRows);
        if (fetched.Truncated)
            logger.LogWarning("Error log summary stopped at {MaxRows} rows", NavigationStatisticsService.MaxRows);
        var rows = fetched.Items;
        var byDay = rows.ToLookup(e => VietnamTime.Date(e.CreatedAt.UtcDateTime));

        return new ErrorLogSummaryResponse
        {
            Total = rows.Count,
            Unresolved = rows.Count(e => !e.Resolved),
            BySource = CountBy(rows, e => e.Source, ErrorSources.Values.All),
            ByLevel = CountBy(rows, e => e.Level, ErrorLevels.Values.All),
            ByDay = VietnamTime.Days(period.FromUtc, period.ToUtc)
                .Select(day => new DateCount { Date = VietnamTime.Format(day), Count = byDay[day].Count() })
                .ToList()
        };
    }

    /// <summary>Marks an error resolved (who and when) or open again; a given note replaces the old one.</summary>
    public async Task<ErrorLogResponse> UpdateAsync(string accessToken, string id, UpdateErrorLogRequest request)
    {
        var admin = await RequireAdmin(accessToken);
        var resolved = request.Resolved ?? throw new ArgumentException("resolved là bắt buộc");
        var note = request.AdminNote == null ? null : InputValidator.OptionalText(request.AdminNote, MaxNoteLength, "adminNote");
        var entry = await errors.GetByIdAsync(id) ?? throw new KeyNotFoundException("Không tồn tại lỗi này");

        if (resolved && !entry.Resolved)
        {
            entry.ResolvedAt = time.GetUtcNow();
            entry.ResolvedBy = admin.id;
        }
        else if (!resolved)
        {
            entry.ResolvedAt = null;
            entry.ResolvedBy = null;
        }
        entry.Resolved = resolved;
        if (request.AdminNote != null)
            entry.AdminNote = note;

        await errors.UpdateAsync(id, entry);
        var people = await users.GetMapAsync(new[] { entry.UserId, entry.ResolvedBy });
        return ToResponse(entry, people);
    }

    /// <summary>Counts per known value (zeros included), then any unknown value found in the data.</summary>
    public static List<KeyCount> CountBy<T>(IEnumerable<T> rows, Func<T, string?> key, IReadOnlyList<string> known)
    {
        var counts = rows.GroupBy(row => key(row) ?? string.Empty).ToDictionary(g => g.Key, g => g.Count());
        return known
            .Select(value => new KeyCount { Key = value, Count = counts.GetValueOrDefault(value) })
            .Concat(counts.Where(pair => !known.Contains(pair.Key))
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new KeyCount { Key = pair.Key, Count = pair.Value }))
            .ToList();
    }

    private async Task<User> RequireAdmin(string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireAdmin(user);
        return user;
    }

    private static ErrorLogResponse ToResponse(ErrorLog e, IReadOnlyDictionary<string, User> people) => new()
    {
        Id = e.Id,
        Source = e.Source,
        Level = e.Level,
        Message = e.Message,
        Detail = e.Detail,
        Context = e.Context,
        UserId = e.UserId,
        UserEmail = people.Find(e.UserId)?.email,
        Platform = e.Platform,
        AppVersion = e.AppVersion,
        Resolved = e.Resolved,
        ResolvedAt = e.ResolvedAt?.UtcDateTime,
        ResolvedByName = people.Find(e.ResolvedBy)?.name,
        AdminNote = e.AdminNote,
        CreatedAt = e.CreatedAt.UtcDateTime
    };
}
