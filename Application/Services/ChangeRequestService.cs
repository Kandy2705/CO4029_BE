using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Application.Exceptions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>
/// Review before publishing: an Employee's building create/update is stored as a change request and only
/// reaches the building table when an Admin approves it.
/// </summary>
public class ChangeRequestService
{
    public const string SubmittedMessage = "Đã gửi yêu cầu thay đổi, chờ quản trị viên duyệt";
    public const string BuildingDeletedNote = "Tòa nhà đã bị xóa";
    public const int MaxNoteLength = 1000;

    private readonly IContentChangeRequestRepository requests;
    private readonly IBuildingRepository buildings;
    private readonly ICampusRepository campuses;
    private readonly IUserRepository users;
    private readonly ICurrentUserResolver currentUser;
    private readonly AreaAccessService areaAccess;
    private readonly TimeProvider time;

    public ChangeRequestService(IContentChangeRequestRepository requests, IBuildingRepository buildings,
        ICampusRepository campuses, IUserRepository users, ICurrentUserResolver currentUser,
        AreaAccessService areaAccess, TimeProvider time)
    {
        this.requests = requests;
        this.buildings = buildings;
        this.campuses = campuses;
        this.users = users;
        this.currentUser = currentUser;
        this.areaAccess = areaAccess;
        this.time = time;
    }

    private DateTimeOffset Now => time.GetUtcNow();

    /// <summary>A new building proposed by an Employee; a given campus must be assigned to them.</summary>
    public async Task<ChangeRequestResponse> RequestCreateAsync(User requester, CreateBuildingRequest request)
    {
        var payload = new BuildingChangePayload
        {
            Name = InputValidator.RequireText(request.Name, 200, "Tên tòa nhà"),
            Content = InputValidator.OptionalText(request.Content, 10000, "Nội dung"),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            CampusId = InputValidator.OptionalId(request.CampusId)
        };
        ValidateCoordinates(payload);
        if (payload.CampusId != null)
        {
            if (await campuses.GetByIdAsync(payload.CampusId) == null)
                throw new ArgumentException("Không tồn tại cơ sở (campusId)");
            if (!await areaAccess.CanManageCampusAsync(requester, payload.CampusId))
                throw new ForbiddenAccessException("Bạn không phụ trách cơ sở này");
        }

        var created = await requests.CreateAsync(new ContentChangeRequest
        {
            EntityType = ChangeRequestEntityTypes.Building,
            Action = ChangeRequestActions.Create,
            Payload = payload,
            Status = ChangeRequestStatuses.Pending,
            RequestedBy = requester.id,
            CreatedAt = Now
        });
        return await ToResponseAsync(created);
    }

    /// <summary>Changes to an existing building proposed by an Employee (area rule).</summary>
    public async Task<ChangeRequestResponse> RequestUpdateAsync(User requester, string buildingId, UpdateBuildingRequest request)
    {
        var building = await buildings.GetByIdAsync(buildingId)
            ?? throw new KeyNotFoundException("Không tồn tại building");
        await areaAccess.EnsureCanManageBuildingAsync(requester, building);

        var payload = new BuildingChangePayload
        {
            Name = request.Name == null ? null : InputValidator.RequireText(request.Name, 200, "Tên tòa nhà"),
            Content = request.Content?.Trim(),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            // "" detaches the building from its campus, as in UpdateBuildingRequest.
            CampusId = request.CampusId == null ? null : request.CampusId.Trim()
        };
        ValidateCoordinates(payload);
        if (payload.IsEmpty())
            throw new ArgumentException("Yêu cầu không có thay đổi nào");
        if (!string.IsNullOrEmpty(payload.CampusId) && await campuses.GetByIdAsync(payload.CampusId) == null)
            throw new ArgumentException("Không tồn tại cơ sở (campusId)");

        var created = await requests.CreateAsync(new ContentChangeRequest
        {
            EntityType = ChangeRequestEntityTypes.Building,
            EntityId = buildingId,
            Action = ChangeRequestActions.Update,
            Payload = payload,
            Previous = Snapshot(building),
            Status = ChangeRequestStatuses.Pending,
            RequestedBy = requester.id,
            CreatedAt = Now
        });
        return await ToResponseAsync(created);
    }

    /// <summary>Admin: every request; Employee: their own.</summary>
    public async Task<IEnumerable<ChangeRequestResponse>> GetAsync(string accessToken, string? status)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireStaff(user);
        var statusFilter = status == null ? null
            : ChangeRequestStatuses.Values.Normalize(status) ?? throw new ArgumentException("status không hợp lệ");
        var requester = AuthorizeHelper.AuthorizeForAdmin(user) ? null : user.id;
        var list = (await requests.GetFilteredAsync(statusFilter, requester))
            .OrderByDescending(request => request.CreatedAt)
            .ToList();
        return await ToResponsesAsync(list);
    }

    public async Task<ChangeRequestResponse> GetByIdAsync(string accessToken, string id)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireStaff(user);
        var request = await Find(id);
        if (!AuthorizeHelper.AuthorizeForAdmin(user) && request.RequestedBy != user.id)
            throw new ForbiddenAccessException("Bạn chỉ xem được yêu cầu của chính mình");
        return await ToResponseAsync(request);
    }

    /// <summary>Admin. Approving applies the payload; rejecting needs a note.</summary>
    public async Task<ChangeRequestResponse> ReviewAsync(string accessToken, string id, ReviewRequest review)
    {
        var admin = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireAdmin(admin);
        var approve = review.Approve ?? throw new ArgumentException("approve là bắt buộc");
        var note = InputValidator.OptionalText(review.Note, MaxNoteLength, "Ghi chú");
        if (!approve && note == null)
            throw new ArgumentException("Cần ghi chú lý do từ chối");

        var request = await Find(id);
        if (request.Status != ChangeRequestStatuses.Pending)
            throw new InvalidOperationException("Yêu cầu này đã được xử lý");

        if (approve)
        {
            if (request.Action == ChangeRequestActions.Create)
            {
                var created = await buildings.CreateAsync(new Building
                {
                    Name = request.Payload.Name,
                    Content = request.Payload.Content,
                    Latitude = request.Payload.Latitude,
                    Longitude = request.Payload.Longitude,
                    UserId = request.RequestedBy,
                    CampusId = await CampusForApproval(request.Payload.CampusId, null)
                });
                request.EntityId = created.ID;
            }
            else
            {
                var building = request.EntityId == null ? null : await buildings.GetByIdAsync(request.EntityId);
                if (building == null)
                {
                    MarkReviewed(request, admin, ChangeRequestStatuses.Rejected, BuildingDeletedNote);
                    await requests.UpdateAsync(request.Id!, request);
                    throw new InvalidOperationException(BuildingDeletedNote);
                }
                var updated = new Building
                {
                    ID = building.ID,
                    Name = request.Payload.Name ?? building.Name,
                    Content = request.Payload.Content ?? building.Content,
                    Latitude = request.Payload.Latitude ?? building.Latitude,
                    Longitude = request.Payload.Longitude ?? building.Longitude,
                    UserId = building.UserId,
                    CampusId = await CampusForApproval(request.Payload.CampusId, building.CampusId)
                };
                await buildings.UpdateAsync(building.ID!, updated);
            }
        }

        MarkReviewed(request, admin, approve ? ChangeRequestStatuses.Approved : ChangeRequestStatuses.Rejected, note);
        await requests.UpdateAsync(request.Id!, request);
        return await ToResponseAsync(request);
    }

    /// <summary>The requester withdraws a pending request.</summary>
    public async Task<ChangeRequestResponse> CancelAsync(string accessToken, string id)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        var request = await Find(id);
        if (request.RequestedBy != user.id)
            throw new ForbiddenAccessException("Bạn chỉ hủy được yêu cầu của chính mình");
        if (request.Status != ChangeRequestStatuses.Pending)
            throw new InvalidOperationException("Chỉ hủy được yêu cầu đang chờ duyệt");
        request.Status = ChangeRequestStatuses.Cancelled;
        await requests.UpdateAsync(request.Id!, request);
        return await ToResponseAsync(request);
    }

    private async Task<ContentChangeRequest> Find(string id) =>
        await requests.GetByIdAsync(id) ?? throw new KeyNotFoundException("Không tồn tại yêu cầu thay đổi");

    private void MarkReviewed(ContentChangeRequest request, User admin, string status, string? note)
    {
        request.Status = status;
        request.ReviewedBy = admin.id;
        request.ReviewedAt = Now;
        request.ReviewNote = note;
    }

    /// <summary>Null keeps <paramref name="current"/>, "" detaches; a campus deleted since the request is a conflict.</summary>
    private async Task<string?> CampusForApproval(string? requested, string? current)
    {
        if (requested == null)
            return current;
        if (requested.Length == 0)
            return null;
        if (await campuses.GetByIdAsync(requested) == null)
            throw new InvalidOperationException("Cơ sở trong yêu cầu không còn tồn tại");
        return requested;
    }

    private static void ValidateCoordinates(BuildingChangePayload payload)
    {
        if (payload.Latitude is { } lat && (!double.IsFinite(lat) || lat is < -90 or > 90))
            throw new ArgumentException("Latitude phải nằm trong khoảng [-90, 90]");
        if (payload.Longitude is { } lon && (!double.IsFinite(lon) || lon is < -180 or > 180))
            throw new ArgumentException("Longitude phải nằm trong khoảng [-180, 180]");
    }

    private static BuildingChangePayload Snapshot(Building building) => new()
    {
        Name = building.Name,
        Content = building.Content,
        Latitude = building.Latitude,
        Longitude = building.Longitude,
        CampusId = building.CampusId
    };

    private static BuildingChangeValues ToValues(BuildingChangePayload payload) => new()
    {
        Name = payload.Name,
        Content = payload.Content,
        Latitude = payload.Latitude,
        Longitude = payload.Longitude,
        CampusId = payload.CampusId
    };

    private async Task<ChangeRequestResponse> ToResponseAsync(ContentChangeRequest request) =>
        (await ToResponsesAsync(new[] { request })).Single();

    private async Task<List<ChangeRequestResponse>> ToResponsesAsync(IReadOnlyList<ContentChangeRequest> list)
    {
        var people = await users.GetMapAsync(list.SelectMany(r => new[] { r.RequestedBy, r.ReviewedBy }));
        var buildingNames = list.Any(r => r.EntityId != null)
            ? (await buildings.GetAllAsync()).Where(b => b.ID != null).ToDictionary(b => b.ID!, b => b.Name)
            : new Dictionary<string, string?>();

        return list.Select(request => new ChangeRequestResponse
        {
            Id = request.Id,
            EntityType = request.EntityType,
            EntityId = request.EntityId,
            EntityName = (request.EntityId != null ? buildingNames.GetValueOrDefault(request.EntityId) : null)
                         ?? request.Previous?.Name ?? request.Payload.Name,
            Action = request.Action,
            Payload = ToValues(request.Payload),
            Previous = request.Previous == null ? null : ToValues(request.Previous),
            Status = request.Status,
            RequestedById = request.RequestedBy,
            RequestedByName = people.Find(request.RequestedBy)?.name,
            ReviewedByName = people.Find(request.ReviewedBy)?.name,
            ReviewedAt = request.ReviewedAt?.UtcDateTime,
            ReviewNote = request.ReviewNote,
            CreatedAt = request.CreatedAt.UtcDateTime
        }).ToList();
    }
}
