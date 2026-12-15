using CO4029_BE.API.Contracts.Mappers;
using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>
/// Entrances (gates) of a building for Employee/Admin. A building has at most one primary entrance:
/// marking one primary clears the others, the first entrance becomes primary automatically,
/// and deleting the primary entrance promotes the next one.
/// </summary>
public class BuildingEntranceService
{
    private readonly IBuildingEntranceRepository _entrances;
    private readonly IBuildingRepository _buildings;
    private readonly ICurrentUserResolver _currentUser;
    private readonly AreaAccessService _areaAccess;

    public BuildingEntranceService(IBuildingEntranceRepository entrances, IBuildingRepository buildings,
        ICurrentUserResolver currentUser, AreaAccessService areaAccess)
    {
        _entrances = entrances;
        _buildings = buildings;
        _currentUser = currentUser;
        _areaAccess = areaAccess;
    }

    private async Task<User> EnsureManager(string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        return user;
    }

    private async Task<Building> EnsureBuilding(string buildingId) =>
        await _buildings.GetByIdAsync(buildingId) ?? throw new KeyNotFoundException("Không tồn tại building");

    public async Task<IEnumerable<EntranceResponse>> GetEntrances(string buildingId, string accessToken)
    {
        await EnsureManager(accessToken);
        await EnsureBuilding(buildingId);
        var entrances = await _entrances.GetByBuildingIdAsync(buildingId);
        return entrances.InDisplayOrder().Select(entrance => entrance.ToResponse()).ToList();
    }

    public async Task<EntranceResponse> CreateEntrance(string buildingId, EntranceRequest request, string accessToken)
    {
        var user = await EnsureManager(accessToken);
        await _areaAccess.EnsureCanManageBuildingAsync(user, await EnsureBuilding(buildingId));
        var existing = (await _entrances.GetByBuildingIdAsync(buildingId)).ToList();

        var entrance = new BuildingEntrance
        {
            BuildingId = buildingId,
            Name = NullIfBlank(request.Name),
            Latitude = request.Latitude ?? throw new ArgumentException("Latitude là bắt buộc"),
            Longitude = request.Longitude ?? throw new ArgumentException("Longitude là bắt buộc"),
            IsPrimary = existing.Count == 0 || request.IsPrimary == true,
            SortOrder = request.SortOrder ?? 0
        };
        Validate(entrance);

        var created = await _entrances.CreateAsync(entrance);
        if (created.IsPrimary)
            await ClearOtherPrimaries(existing, created.Id);
        return created.ToResponse();
    }

    public async Task<EntranceResponse> UpdateEntrance(string entranceId, EntranceRequest request, string accessToken)
    {
        var user = await EnsureManager(accessToken);
        var old = await _entrances.GetByIdAsync(entranceId)
            ?? throw new KeyNotFoundException("Không tồn tại lối vào");
        await _areaAccess.EnsureCanManageBuildingAsync(user, old.BuildingId);

        var updated = new BuildingEntrance
        {
            Id = entranceId,
            BuildingId = old.BuildingId,
            Name = request.Name != null ? NullIfBlank(request.Name) : old.Name,
            Latitude = request.Latitude ?? old.Latitude,
            Longitude = request.Longitude ?? old.Longitude,
            IsPrimary = request.IsPrimary ?? old.IsPrimary,
            SortOrder = request.SortOrder ?? old.SortOrder
        };
        Validate(updated);

        await _entrances.UpdateAsync(entranceId, updated);
        if (updated.IsPrimary && updated.BuildingId != null)
            await ClearOtherPrimaries(await _entrances.GetByBuildingIdAsync(updated.BuildingId), entranceId);
        return updated.ToResponse();
    }

    public async Task<bool> DeleteEntrance(string entranceId, string accessToken)
    {
        var user = await EnsureManager(accessToken);
        var entrance = await _entrances.GetByIdAsync(entranceId)
            ?? throw new KeyNotFoundException("Không tồn tại lối vào");
        await _areaAccess.EnsureCanManageBuildingAsync(user, entrance.BuildingId);
        await _entrances.DeleteAsync(entranceId);

        if (entrance.IsPrimary && entrance.BuildingId != null)
        {
            var remaining = (await _entrances.GetByBuildingIdAsync(entrance.BuildingId)).ToList();
            var next = remaining.InDisplayOrder().FirstOrDefault();
            if (next?.Id != null && remaining.All(e => !e.IsPrimary))
            {
                next.IsPrimary = true;
                await _entrances.UpdateAsync(next.Id, next);
            }
        }
        return true;
    }

    private async Task ClearOtherPrimaries(IEnumerable<BuildingEntrance> entrances, string? keepId)
    {
        foreach (var other in entrances.Where(e => e.IsPrimary && e.Id != null && e.Id != keepId).ToList())
        {
            other.IsPrimary = false;
            await _entrances.UpdateAsync(other.Id!, other);
        }
    }

    private static void Validate(BuildingEntrance entrance)
    {
        if (!double.IsFinite(entrance.Latitude) || entrance.Latitude is < -90 or > 90)
            throw new ArgumentException("Latitude phải nằm trong khoảng [-90, 90]");
        if (!double.IsFinite(entrance.Longitude) || entrance.Longitude is < -180 or > 180)
            throw new ArgumentException("Longitude phải nằm trong khoảng [-180, 180]");
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
