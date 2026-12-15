using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>Admin assigns campuses or buildings to Employees; anyone signed in can read their own areas.</summary>
public class AreaAssignmentService
{
    private readonly IStaffAreaAssignmentRepository assignments;
    private readonly IUserRepository users;
    private readonly ICampusRepository campuses;
    private readonly IBuildingRepository buildings;
    private readonly ICurrentUserResolver currentUser;
    private readonly AreaAccessService areaAccess;
    private readonly TimeProvider time;

    public AreaAssignmentService(IStaffAreaAssignmentRepository assignments, IUserRepository users,
        ICampusRepository campuses, IBuildingRepository buildings, ICurrentUserResolver currentUser,
        AreaAccessService areaAccess, TimeProvider time)
    {
        this.assignments = assignments;
        this.users = users;
        this.campuses = campuses;
        this.buildings = buildings;
        this.currentUser = currentUser;
        this.areaAccess = areaAccess;
        this.time = time;
    }

    public async Task<MyAreasResponse> GetMyAreasAsync(string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        return (await areaAccess.GetScopeAsync(user)).ToResponse();
    }

    public async Task<IEnumerable<AreaAssignmentResponse>> GetAsync(string accessToken, string? userId)
    {
        await RequireAdmin(accessToken);
        var id = InputValidator.OptionalId(userId);
        var list = id != null ? await assignments.GetByUserIdAsync(id) : await assignments.GetAllAsync();
        return await ToResponses(list.OrderBy(a => a.CreatedAt).ToList());
    }

    /// <summary>Exactly one target; the user must be an active Employee; the same assignment twice is a conflict.</summary>
    public async Task<AreaAssignmentResponse> CreateAsync(string accessToken, AreaAssignmentRequest request)
    {
        var admin = await RequireAdmin(accessToken);
        var userId = InputValidator.OptionalId(request.UserId) ?? throw new ArgumentException("userId là bắt buộc");
        var campusId = InputValidator.OptionalId(request.CampusId);
        var buildingId = InputValidator.OptionalId(request.BuildingId);
        if ((campusId == null) == (buildingId == null))
            throw new ArgumentException("Chọn đúng một cơ sở (campusId) hoặc một tòa nhà (buildingId)");

        var user = await users.GetByIdAsync(userId);
        if (user == null || !user.is_active || !string.Equals(user.role, UserRoles.Employee, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Người được phân quyền phải là nhân viên (Employee) đang hoạt động");
        if (campusId != null && await campuses.GetByIdAsync(campusId) == null)
            throw new ArgumentException("Không tồn tại cơ sở (campusId)");
        if (buildingId != null && await buildings.GetByIdAsync(buildingId) == null)
            throw new ArgumentException("Không tồn tại tòa nhà (buildingId)");

        var existing = await assignments.GetByUserIdAsync(userId);
        if (existing.Any(a => a.CampusId == campusId && a.BuildingId == buildingId))
            throw new InvalidOperationException("Nhân viên đã được phân quyền khu vực này");

        var created = await assignments.CreateAsync(new StaffAreaAssignment
        {
            UserId = userId,
            CampusId = campusId,
            BuildingId = buildingId,
            CreatedBy = admin.id,
            CreatedAt = time.GetUtcNow()
        });
        return (await ToResponses(new[] { created })).Single();
    }

    public async Task<bool> DeleteAsync(string accessToken, string id)
    {
        await RequireAdmin(accessToken);
        if (await assignments.GetByIdAsync(id) == null)
            throw new KeyNotFoundException("Không tồn tại phân quyền này");
        await assignments.DeleteAsync(id);
        return true;
    }

    private async Task<User> RequireAdmin(string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        AuthorizeHelper.RequireAdmin(user);
        return user;
    }

    private async Task<List<AreaAssignmentResponse>> ToResponses(IReadOnlyList<StaffAreaAssignment> list)
    {
        if (list.Count == 0)
            return new List<AreaAssignmentResponse>();
        var people = await users.GetMapAsync(list.Select(a => a.UserId));
        var campusNames = (await campuses.GetAllAsync()).Where(c => c.Id != null).ToDictionary(c => c.Id!, c => c.Name);
        var buildingNames = (await buildings.GetAllAsync()).Where(b => b.ID != null).ToDictionary(b => b.ID!, b => b.Name);
        return list.Select(a => new AreaAssignmentResponse
        {
            Id = a.Id,
            UserId = a.UserId,
            UserName = people.Find(a.UserId)?.name,
            UserEmail = people.Find(a.UserId)?.email,
            CampusId = a.CampusId,
            CampusName = a.CampusId != null ? campusNames.GetValueOrDefault(a.CampusId) : null,
            BuildingId = a.BuildingId,
            BuildingName = a.BuildingId != null ? buildingNames.GetValueOrDefault(a.BuildingId) : null,
            CreatedAt = a.CreatedAt.UtcDateTime
        }).ToList();
    }
}
