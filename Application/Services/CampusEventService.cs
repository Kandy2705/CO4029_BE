using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>
/// Campus events: staff write them inside their area (Draft → PendingReview), an Admin publishes or rejects,
/// and the app lists the published upcoming ones.
/// </summary>
public class CampusEventService
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 4000;
    public const int MaxLocationNoteLength = 200;
    public const int MaxNoteLength = 1000;

    private readonly ICampusEventRepository events;
    private readonly IBuildingRepository buildings;
    private readonly IFloorRepository floors;
    private readonly IRoomRepository rooms;
    private readonly IUserRepository users;
    private readonly ICurrentUserResolver currentUser;
    private readonly AreaAccessService areaAccess;
    private readonly TimeProvider time;

    public CampusEventService(ICampusEventRepository events, IBuildingRepository buildings, IFloorRepository floors,
        IRoomRepository rooms, IUserRepository users, ICurrentUserResolver currentUser, AreaAccessService areaAccess,
        TimeProvider time)
    {
        this.events = events;
        this.buildings = buildings;
        this.floors = floors;
        this.rooms = rooms;
        this.users = users;
        this.currentUser = currentUser;
        this.areaAccess = areaAccess;
        this.time = time;
    }

    private DateTimeOffset Now => time.GetUtcNow();

    public async Task<IEnumerable<CampusEventResponse>> GetAsync(string accessToken, string? status, string? buildingId,
        string? from, string? to)
    {
        await RequireStaff(accessToken);
        var filter = new CampusEventFilter(
            status == null ? null : CampusEventStatuses.Values.Normalize(status) ?? throw new ArgumentException("status không hợp lệ"),
            InputValidator.OptionalId(buildingId),
            ReportingPeriod.ParseBoundary(from, isEnd: false, "from"),
            ReportingPeriod.ParseBoundary(to, isEnd: true, "to"));
        var list = (await events.GetFilteredAsync(filter)).OrderByDescending(e => e.StartTime).ToList();
        return await ToResponses(list, includeStaff: true);
    }

    public async Task<CampusEventResponse> GetByIdAsync(string accessToken, string id)
    {
        await RequireStaff(accessToken);
        return await ToResponse(await Find(id));
    }

    /// <summary>Published events not over yet that start within <paramref name="days"/> days; open to guests.</summary>
    public async Task<IEnumerable<CampusEventResponse>> GetUpcomingAsync(string? accessToken, string? buildingId, int days)
    {
        await currentUser.ResolveOptionalAsync(accessToken);
        if (days is < 1 or > 90)
            throw new ArgumentException("days phải nằm trong khoảng 1 đến 90.");
        var now = Now.UtcDateTime;
        var list = (await events.GetUpcomingAsync(now, now.AddDays(days), InputValidator.OptionalId(buildingId)))
            .OrderBy(e => e.StartTime)
            .ToList();
        // The public list does not name the staff who wrote or reviewed the event.
        return await ToResponses(list, includeStaff: false);
    }

    /// <summary>Area rule. An Admin may publish right away; everything else starts as Draft.</summary>
    public async Task<CampusEventResponse> CreateAsync(string accessToken, CampusEventRequest request)
    {
        var user = await RequireStaff(accessToken);
        var campusEvent = new CampusEvent { CreatedBy = user.id, CreatedAt = Now };
        await Apply(campusEvent, request, user);

        if (AuthorizeHelper.AuthorizeForAdmin(user) && request.Publish == true)
            Review(campusEvent, user, CampusEventStatuses.Published, null);
        else
            campusEvent.Status = CampusEventStatuses.Draft;
        campusEvent.UpdatedAt = Now;

        return await ToResponse(await events.CreateAsync(campusEvent));
    }

    /// <summary>Area rule (old and new building). An Employee editing a Published/Rejected event sends it back to Draft.</summary>
    public async Task<CampusEventResponse> UpdateAsync(string accessToken, string id, CampusEventRequest request)
    {
        var user = await RequireStaff(accessToken);
        var campusEvent = await Find(id);
        await areaAccess.EnsureCanManageBuildingAsync(user, campusEvent.BuildingId);
        await Apply(campusEvent, request, user);

        if (AuthorizeHelper.AuthorizeForAdmin(user))
        {
            if (request.Publish == true && campusEvent.Status != CampusEventStatuses.Published)
                Review(campusEvent, user, CampusEventStatuses.Published, null);
        }
        else if (campusEvent.Status is CampusEventStatuses.Published or CampusEventStatuses.Rejected)
        {
            campusEvent.Status = CampusEventStatuses.Draft;
        }
        campusEvent.UpdatedAt = Now;

        await events.UpdateAsync(id, campusEvent);
        return await ToResponse(campusEvent);
    }

    /// <summary>Area rule; Draft or Rejected → PendingReview.</summary>
    public async Task<CampusEventResponse> SubmitAsync(string accessToken, string id)
    {
        var user = await RequireStaff(accessToken);
        var campusEvent = await Find(id);
        await areaAccess.EnsureCanManageBuildingAsync(user, campusEvent.BuildingId);
        if (campusEvent.Status is not (CampusEventStatuses.Draft or CampusEventStatuses.Rejected))
            throw new InvalidOperationException("Chỉ gửi duyệt được sự kiện ở trạng thái nháp hoặc bị từ chối");
        campusEvent.Status = CampusEventStatuses.PendingReview;
        campusEvent.UpdatedAt = Now;
        await events.UpdateAsync(id, campusEvent);
        return await ToResponse(campusEvent);
    }

    /// <summary>Admin; PendingReview → Published or Rejected (rejecting needs a note).</summary>
    public async Task<CampusEventResponse> ReviewAsync(string accessToken, string id, ReviewRequest review)
    {
        var admin = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireAdmin(admin);
        var approve = review.Approve ?? throw new ArgumentException("approve là bắt buộc");
        var note = InputValidator.OptionalText(review.Note, MaxNoteLength, "Ghi chú");
        if (!approve && note == null)
            throw new ArgumentException("Cần ghi chú lý do từ chối");

        var campusEvent = await Find(id);
        if (campusEvent.Status != CampusEventStatuses.PendingReview)
            throw new InvalidOperationException("Sự kiện không ở trạng thái chờ duyệt");
        Review(campusEvent, admin, approve ? CampusEventStatuses.Published : CampusEventStatuses.Rejected, note);
        campusEvent.UpdatedAt = Now;
        await events.UpdateAsync(id, campusEvent);
        return await ToResponse(campusEvent);
    }

    public async Task<bool> DeleteAsync(string accessToken, string id)
    {
        var user = await RequireStaff(accessToken);
        var campusEvent = await Find(id);
        await areaAccess.EnsureCanManageBuildingAsync(user, campusEvent.BuildingId);
        await events.DeleteAsync(id);
        return true;
    }

    private async Task<User> RequireStaff(string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireStaff(user);
        return user;
    }

    private async Task<CampusEvent> Find(string id) =>
        await events.GetByIdAsync(id) ?? throw new KeyNotFoundException("Không tồn tại sự kiện");

    private void Review(CampusEvent campusEvent, User admin, string status, string? note)
    {
        campusEvent.Status = status;
        campusEvent.ReviewedBy = admin.id;
        campusEvent.ReviewedAt = Now;
        campusEvent.ReviewNote = note;
    }

    /// <summary>Validates the request and copies it onto the event; the area rule covers the target building.</summary>
    private async Task Apply(CampusEvent campusEvent, CampusEventRequest request, User user)
    {
        var title = InputValidator.RequireText(request.Title, MaxTitleLength, "Tiêu đề");
        var description = InputValidator.OptionalText(request.Description, MaxDescriptionLength, "Mô tả");
        var locationNote = InputValidator.OptionalText(request.LocationNote, MaxLocationNoteLength, "Ghi chú địa điểm");
        var start = ReportingPeriod.AsUtc(request.StartTime ?? throw new ArgumentException("startTime là bắt buộc"));
        var end = ReportingPeriod.AsUtc(request.EndTime ?? throw new ArgumentException("endTime là bắt buộc"));
        if (end <= start)
            throw new ArgumentException("endTime phải sau startTime");

        var buildingId = InputValidator.OptionalId(request.BuildingId) ?? throw new ArgumentException("buildingId là bắt buộc");
        var building = await buildings.GetByIdAsync(buildingId) ?? throw new ArgumentException("Không tồn tại tòa nhà (buildingId)");
        await areaAccess.EnsureCanManageBuildingAsync(user, building);

        var roomId = InputValidator.OptionalId(request.RoomId);
        if (roomId != null)
        {
            var room = await rooms.GetByIdAsync(roomId) ?? throw new ArgumentException("Không tồn tại phòng (roomId)");
            var floor = room.FloorId == null ? null : await floors.GetByIdAsync(room.FloorId);
            if (floor?.BuildingId != buildingId)
                throw new ArgumentException("Phòng không thuộc tòa nhà đã chọn");
        }

        campusEvent.Title = title;
        campusEvent.Description = description;
        campusEvent.BuildingId = buildingId;
        campusEvent.RoomId = roomId;
        campusEvent.LocationNote = locationNote;
        campusEvent.StartTime = new DateTimeOffset(start);
        campusEvent.EndTime = new DateTimeOffset(end);
    }

    private async Task<CampusEventResponse> ToResponse(CampusEvent campusEvent) =>
        (await ToResponses(new[] { campusEvent }, includeStaff: true)).Single();

    private async Task<List<CampusEventResponse>> ToResponses(IReadOnlyList<CampusEvent> list, bool includeStaff)
    {
        if (list.Count == 0)
            return new List<CampusEventResponse>();
        var buildingNames = (await buildings.GetAllAsync()).Where(b => b.ID != null).ToDictionary(b => b.ID!, b => b.Name);
        var roomCodes = new Dictionary<string, string?>();
        foreach (var roomId in list.Select(e => e.RoomId).Where(id => id != null).Distinct())
            roomCodes[roomId!] = (await rooms.GetByIdAsync(roomId!))?.RoomCode;
        var people = includeStaff
            ? await users.GetMapAsync(list.SelectMany(e => new[] { e.CreatedBy, e.ReviewedBy }))
            : new Dictionary<string, User>();
        var now = Now;

        return list.Select(e => new CampusEventResponse
        {
            Id = e.Id,
            Title = e.Title,
            Description = e.Description,
            BuildingId = e.BuildingId,
            BuildingName = e.BuildingId != null ? buildingNames.GetValueOrDefault(e.BuildingId) : null,
            RoomId = e.RoomId,
            RoomCode = e.RoomId != null ? roomCodes.GetValueOrDefault(e.RoomId) : null,
            LocationNote = e.LocationNote,
            StartTime = e.StartTime.UtcDateTime,
            EndTime = e.EndTime.UtcDateTime,
            Status = e.Status,
            IsHappeningNow = e.StartTime <= now && now < e.EndTime,
            CreatedByName = people.Find(e.CreatedBy)?.name,
            ReviewedByName = people.Find(e.ReviewedBy)?.name,
            ReviewedAt = includeStaff ? e.ReviewedAt?.UtcDateTime : null,
            ReviewNote = includeStaff ? e.ReviewNote : null,
            CreatedAt = e.CreatedAt.UtcDateTime,
            UpdatedAt = e.UpdatedAt.UtcDateTime
        }).ToList();
    }
}
