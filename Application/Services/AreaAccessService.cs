using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Exceptions;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>The buildings and campuses a user may manage.</summary>
public record AreaScope(bool IsAdmin, IReadOnlyList<string> CampusIds, IReadOnlyList<string> BuildingIds)
{
    public bool Covers(Building building) =>
        IsAdmin
        || (building.ID != null && BuildingIds.Contains(building.ID))
        || (building.CampusId != null && CampusIds.Contains(building.CampusId));

    public MyAreasResponse ToResponse() => new()
    {
        IsAdmin = IsAdmin,
        CampusIds = CampusIds.ToList(),
        BuildingIds = BuildingIds.ToList()
    };
}

/// <summary>
/// The area rule: an Admin manages everything; an Employee manages a building only when that building,
/// or the campus it belongs to, is assigned to them; nobody else manages anything.
/// </summary>
public class AreaAccessService
{
    public const string OutsideAreaMessage = "Bạn không phụ trách khu vực của tòa nhà này";

    private readonly IStaffAreaAssignmentRepository assignments;
    private readonly IBuildingRepository buildings;

    public AreaAccessService(IStaffAreaAssignmentRepository assignments, IBuildingRepository buildings)
    {
        this.assignments = assignments;
        this.buildings = buildings;
    }

    public async Task<AreaScope> GetScopeAsync(User user)
    {
        if (AuthorizeHelper.AuthorizeForAdmin(user))
            return new AreaScope(true, Array.Empty<string>(), Array.Empty<string>());
        if (!AuthorizeHelper.AuthorizeForEmployee(user) || user.id == null)
            return new AreaScope(false, Array.Empty<string>(), Array.Empty<string>());

        var rows = (await assignments.GetByUserIdAsync(user.id)).ToList();
        return new AreaScope(false,
            rows.Where(row => row.CampusId != null).Select(row => row.CampusId!).Distinct().Order().ToList(),
            rows.Where(row => row.BuildingId != null).Select(row => row.BuildingId!).Distinct().Order().ToList());
    }

    public async Task<bool> CanManageBuildingAsync(User user, Building? building)
    {
        if (AuthorizeHelper.AuthorizeForAdmin(user))
            return true;
        if (building == null || !AuthorizeHelper.AuthorizeForEmployee(user))
            return false;
        return (await GetScopeAsync(user)).Covers(building);
    }

    /// <exception cref="ForbiddenAccessException">The user may not manage this building.</exception>
    public async Task EnsureCanManageBuildingAsync(User user, Building? building)
    {
        if (!await CanManageBuildingAsync(user, building))
            throw new ForbiddenAccessException(OutsideAreaMessage);
    }

    /// <summary>Looks the building up first; a missing building can only be managed by an Admin.</summary>
    public async Task EnsureCanManageBuildingAsync(User user, string? buildingId)
    {
        if (AuthorizeHelper.AuthorizeForAdmin(user))
            return;
        var building = string.IsNullOrEmpty(buildingId) ? null : await buildings.GetByIdAsync(buildingId);
        await EnsureCanManageBuildingAsync(user, building);
    }

    public async Task<bool> CanManageCampusAsync(User user, string campusId)
    {
        if (AuthorizeHelper.AuthorizeForAdmin(user))
            return true;
        return (await GetScopeAsync(user)).CampusIds.Contains(campusId);
    }
}
