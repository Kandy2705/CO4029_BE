using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;
using Microsoft.Extensions.Logging;

namespace CO4029_BE.Application.Services;

/// <summary>User feedback from the app and its admin review.</summary>
public class FeedbackService
{
    public const int MaxContentLength = 2000;
    public const int MaxNoteLength = 1000;

    private readonly IFeedbackRepository feedback;
    private readonly IBuildingRepository buildings;
    private readonly IUserRepository users;
    private readonly ICurrentUserResolver currentUser;
    private readonly TimeProvider time;
    private readonly ILogger<FeedbackService> logger;

    public FeedbackService(IFeedbackRepository feedback, IBuildingRepository buildings, IUserRepository users,
        ICurrentUserResolver currentUser, TimeProvider time, ILogger<FeedbackService> logger)
    {
        this.feedback = feedback;
        this.buildings = buildings;
        this.users = users;
        this.currentUser = currentUser;
        this.time = time;
        this.logger = logger;
    }

    public async Task<IdResponse> SubmitAsync(FeedbackRequest request, string? accessToken, string? guestId)
    {
        var user = await currentUser.ResolveOptionalAsync(accessToken);
        if (request.Rating is not (>= 1 and <= 5))
            throw new ArgumentException("rating phải từ 1 đến 5");
        var entry = new Feedback
        {
            UserId = user?.id,
            GuestId = user == null ? guestId : null,
            Rating = request.Rating.Value,
            Category = FeedbackCategories.Values.Normalize(request.Category)
                ?? throw new ArgumentException("category không hợp lệ"),
            Content = InputValidator.OptionalText(request.Content, MaxContentLength, "content"),
            Platform = ClientPlatforms.Normalize(request.Platform),
            Status = FeedbackStatuses.New,
            CreatedAt = time.GetUtcNow()
        };
        // Like the navigation logs, a stale building id does not make the feedback fail.
        var buildingId = InputValidator.OptionalId(request.BuildingId);
        if (buildingId != null && await buildings.GetByIdAsync(buildingId) != null)
            entry.BuildingId = buildingId;

        var created = await feedback.CreateAsync(entry);
        return new IdResponse { Id = created.Id };
    }

    public async Task<PagedResponse<FeedbackResponse>> GetAsync(string accessToken, int page, int pageSize,
        string? status, string? category, int? rating, string? from, string? to)
    {
        await RequireAdmin(accessToken);
        InputValidator.RequirePaging(page, pageSize);
        if (rating is < 1 or > 5)
            throw new ArgumentException("rating phải từ 1 đến 5");
        var period = ReportingPeriod.Resolve(from, to, time.GetUtcNow().UtcDateTime);
        var filter = new FeedbackFilter(
            status == null ? null : FeedbackStatuses.Values.Normalize(status) ?? throw new ArgumentException("status không hợp lệ"),
            category == null ? null : FeedbackCategories.Values.Normalize(category) ?? throw new ArgumentException("category không hợp lệ"),
            rating, period.FromUtc, period.ToUtc);

        var (items, total) = await feedback.GetPagedAsync((page - 1) * pageSize, pageSize, filter);
        var list = items.ToList();
        return PagedResponse<FeedbackResponse>.Create(await ToResponses(list), page, pageSize, total);
    }

    public async Task<FeedbackSummaryResponse> GetSummaryAsync(string accessToken, string? from, string? to)
    {
        await RequireAdmin(accessToken);
        var period = ReportingPeriod.Resolve(from, to, time.GetUtcNow().UtcDateTime);
        var fetched = await feedback.GetInRangeAsync(period.FromUtc, period.ToUtc, NavigationStatisticsService.MaxRows);
        if (fetched.Truncated)
            logger.LogWarning("Feedback summary stopped at {MaxRows} rows", NavigationStatisticsService.MaxRows);
        return Summarize(fetched.Items);
    }

    public static FeedbackSummaryResponse Summarize(IReadOnlyList<Feedback> rows) => new()
    {
        Total = rows.Count,
        AverageRating = rows.Count == 0 ? 0 : Math.Round(rows.Average(f => f.Rating), 2, MidpointRounding.AwayFromZero),
        NewCount = rows.Count(f => f.Status == FeedbackStatuses.New),
        ByRating = Enumerable.Range(1, 5)
            .Select(rating => new RatingCount { Rating = rating, Count = rows.Count(f => f.Rating == rating) })
            .ToList(),
        ByCategory = ErrorLogService.CountBy(rows, f => f.Category, FeedbackCategories.Values.All)
    };

    /// <summary>Sets the status (who reviewed and when); a given note replaces the old one, blank clears it.</summary>
    public async Task<FeedbackResponse> UpdateAsync(string accessToken, string id, UpdateFeedbackRequest request)
    {
        var admin = await RequireAdmin(accessToken);
        var status = FeedbackStatuses.Values.Normalize(request.Status) ?? throw new ArgumentException("status không hợp lệ");
        var note = InputValidator.OptionalText(request.AdminNote, MaxNoteLength, "adminNote");
        var entry = await feedback.GetByIdAsync(id) ?? throw new KeyNotFoundException("Không tồn tại phản hồi này");

        entry.Status = status;
        if (request.AdminNote != null)
            entry.AdminNote = note;
        entry.ReviewedBy = admin.id;
        entry.ReviewedAt = time.GetUtcNow();
        await feedback.UpdateAsync(id, entry);
        return (await ToResponses(new[] { entry })).Single();
    }

    private async Task<User> RequireAdmin(string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireAdmin(user);
        return user;
    }

    private async Task<List<FeedbackResponse>> ToResponses(IReadOnlyList<Feedback> list)
    {
        var people = await users.GetMapAsync(list.SelectMany(f => new[] { f.UserId, f.ReviewedBy }));
        var buildingNames = list.Any(f => f.BuildingId != null)
            ? (await buildings.GetAllAsync()).Where(b => b.ID != null).ToDictionary(b => b.ID!, b => b.Name)
            : new Dictionary<string, string?>();
        return list.Select(f => new FeedbackResponse
        {
            Id = f.Id,
            Rating = f.Rating,
            Category = f.Category,
            Content = f.Content,
            BuildingId = f.BuildingId,
            BuildingName = f.BuildingId != null ? buildingNames.GetValueOrDefault(f.BuildingId) : null,
            Platform = f.Platform,
            Status = f.Status,
            AdminNote = f.AdminNote,
            UserId = f.UserId,
            UserName = people.Find(f.UserId)?.name,
            UserEmail = people.Find(f.UserId)?.email,
            IsGuest = f.UserId == null,
            ReviewedByName = people.Find(f.ReviewedBy)?.name,
            ReviewedAt = f.ReviewedAt?.UtcDateTime,
            CreatedAt = f.CreatedAt.UtcDateTime
        }).ToList();
    }
}
