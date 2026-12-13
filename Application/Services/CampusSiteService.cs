using CO4029_BE.API.Contracts.Mappers;
using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>Campus (site) management for Employee/Admin, same rules as building management.</summary>
public class CampusSiteService
{
    public const double DefaultRadiusMeters = 1000;

    private readonly ICampusRepository _campuses;
    private readonly IBuildingRepository _buildings;
    private readonly ICurrentUserResolver _currentUser;

    public CampusSiteService(ICampusRepository campuses, IBuildingRepository buildings, ICurrentUserResolver currentUser)
    {
        _campuses = campuses;
        _buildings = buildings;
        _currentUser = currentUser;
    }

    private async Task EnsureManager(string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
    }

    public async Task<IEnumerable<CampusResponse>> GetCampuses(string accessToken)
    {
        await EnsureManager(accessToken);
        var campuses = await _campuses.GetAllAsync();
        var counts = CountBuildings(await _buildings.GetAllAsync());
        return campuses
            .OrderBy(campus => campus.Name, StringComparer.OrdinalIgnoreCase)
            .Select(campus => campus.ToResponse(counts.GetValueOrDefault(campus.Id ?? string.Empty)))
            .ToList();
    }

    public async Task<CampusResponse> GetCampus(string campusId, string accessToken)
    {
        await EnsureManager(accessToken);
        var campus = await _campuses.GetByIdAsync(campusId)
            ?? throw new KeyNotFoundException("Không tồn tại cơ sở");
        return campus.ToResponse((await _buildings.GetByCampusIdAsync(campusId)).Count());
    }

    public async Task<CampusResponse> CreateCampus(CampusRequest request, string accessToken)
    {
        await EnsureManager(accessToken);
        var campus = new Campus
        {
            Name = request.Name?.Trim(),
            Address = NullIfBlank(request.Address),
            OriginLatitude = request.OriginLatitude ?? throw new ArgumentException("OriginLatitude là bắt buộc"),
            OriginLongitude = request.OriginLongitude ?? throw new ArgumentException("OriginLongitude là bắt buộc"),
            OriginAltitude = request.OriginAltitude ?? 0,
            RadiusMeters = request.RadiusMeters ?? DefaultRadiusMeters
        };
        Validate(campus);
        await EnsureNameIsFree(campus.Name!, exceptId: null);
        return (await _campuses.CreateAsync(campus)).ToResponse(0);
    }

    public async Task<CampusResponse> UpdateCampus(string campusId, CampusRequest request, string accessToken)
    {
        await EnsureManager(accessToken);
        var old = await _campuses.GetByIdAsync(campusId)
            ?? throw new KeyNotFoundException("Không tồn tại cơ sở");
        var updated = new Campus
        {
            Id = campusId,
            Name = request.Name != null ? request.Name.Trim() : old.Name,
            Address = request.Address != null ? NullIfBlank(request.Address) : old.Address,
            OriginLatitude = request.OriginLatitude ?? old.OriginLatitude,
            OriginLongitude = request.OriginLongitude ?? old.OriginLongitude,
            OriginAltitude = request.OriginAltitude ?? old.OriginAltitude,
            RadiusMeters = request.RadiusMeters ?? old.RadiusMeters
        };
        Validate(updated);
        await EnsureNameIsFree(updated.Name!, exceptId: campusId);
        await _campuses.UpdateAsync(campusId, updated);
        return updated.ToResponse((await _buildings.GetByCampusIdAsync(campusId)).Count());
    }

    public async Task<bool> DeleteCampus(string campusId, string accessToken)
    {
        await EnsureManager(accessToken);
        if (await _campuses.GetByIdAsync(campusId) == null)
            throw new KeyNotFoundException("Không tồn tại cơ sở");
        var buildingCount = (await _buildings.GetByCampusIdAsync(campusId)).Count();
        if (buildingCount > 0)
            throw new InvalidOperationException(
                $"Cơ sở còn {buildingCount} tòa nhà, hãy chuyển hoặc xóa các tòa nhà trước khi xóa cơ sở");
        await _campuses.DeleteAsync(campusId);
        return true;
    }

    internal static Dictionary<string, int> CountBuildings(IEnumerable<Building> buildings) =>
        buildings
            .Where(building => !string.IsNullOrEmpty(building.CampusId))
            .GroupBy(building => building.CampusId!)
            .ToDictionary(group => group.Key, group => group.Count());

    private static void Validate(Campus campus)
    {
        if (string.IsNullOrWhiteSpace(campus.Name))
            throw new ArgumentException("Name là bắt buộc");
        if (!double.IsFinite(campus.OriginLatitude) || campus.OriginLatitude is < -90 or > 90)
            throw new ArgumentException("OriginLatitude phải nằm trong khoảng [-90, 90]");
        if (!double.IsFinite(campus.OriginLongitude) || campus.OriginLongitude is < -180 or > 180)
            throw new ArgumentException("OriginLongitude phải nằm trong khoảng [-180, 180]");
        if (!double.IsFinite(campus.OriginAltitude))
            throw new ArgumentException("OriginAltitude không hợp lệ");
        if (!double.IsFinite(campus.RadiusMeters) || campus.RadiusMeters <= 0)
            throw new ArgumentException("RadiusMeters phải lớn hơn 0");
    }

    // The column is unique; checking here turns a duplicate into 409 instead of a database error.
    private async Task EnsureNameIsFree(string name, string? exceptId)
    {
        var taken = (await _campuses.GetAllAsync()).Any(campus =>
            campus.Id != exceptId && string.Equals(campus.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase));
        if (taken)
            throw new InvalidOperationException("Tên cơ sở đã tồn tại");
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
