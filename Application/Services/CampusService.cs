using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.API.Contracts.Mappers;
using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Application.Exceptions;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

/// <summary>Result of a building create/update: applied (Admin) or turned into a change request (Employee).</summary>
public record BuildingWriteResult(BuildingReponse? Building, ChangeRequestResponse? ChangeRequest)
{
    public bool IsPendingReview => ChangeRequest != null;
}

public class CampusService
{
    private readonly IBuildingRepository buildingRepository;
    private readonly ICampusRepository campusRepository;
    private readonly ICurrentUserResolver currentUser;
    private readonly ChangeRequestService changeRequests;

    public CampusService(IBuildingRepository buildingRepository,
                         ICampusRepository campusRepository,
                         ICurrentUserResolver currentUser,
                         ChangeRequestService changeRequests)
    {
        this.buildingRepository = buildingRepository;
        this.campusRepository = campusRepository;
        this.currentUser = currentUser;
        this.changeRequests = changeRequests;
    }

    private async Task<Dictionary<string, string?>> CampusNames()
    {
        var campuses = await campusRepository.GetAllAsync();
        return campuses
            .Where(campus => campus.Id != null)
            .ToDictionary(campus => campus.Id!, campus => campus.Name);
    }

    private async Task<BuildingReponse> ToReponseWithCampus(Building building)
    {
        if (string.IsNullOrEmpty(building.CampusId))
            return building.ToReponse();
        var campus = await campusRepository.GetByIdAsync(building.CampusId);
        return building.ToReponse(campus?.Name);
    }

    /// <summary>Null keeps <paramref name="current"/>, blank detaches, anything else must be an existing campus.</summary>
    private async Task<string?> ResolveCampusId(string? requested, string? current)
    {
        if (requested == null)
            return current;
        if (string.IsNullOrWhiteSpace(requested))
            return null;
        var campusId = requested.Trim();
        if (await campusRepository.GetByIdAsync(campusId) == null)
            throw new ArgumentException("Không tồn tại cơ sở (campusId)");
        return campusId;
    }

    public async Task<IEnumerable<BuildingReponse>> GetAllBuildings(string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);

        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }

        var buildings = await buildingRepository.GetAllAsync();
        var campusNames = await CampusNames();
        return buildings.Select(building => building.ToReponse(CampusName(campusNames, building)));
    }

    public async Task<BuildingReponse> GetBuildingById(string buildingId, string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);

        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }

        var building = await buildingRepository.GetByIdAsync(buildingId);
        if (building == null)
            throw new KeyNotFoundException("Không tồn tại building");
        return await ToReponseWithCampus(building);
    }

    /// <summary>Admin: creates the building. Employee: files a change request for an Admin to review.</summary>
    public async Task<BuildingWriteResult> CreateBuilding(CreateBuildingRequest request, string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);

        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }

        if (!AuthorizeHelper.AuthorizeForAdmin(user))
            return new BuildingWriteResult(null, await changeRequests.RequestCreateAsync(user, request));

        var building = new Building
        {
            Name = request.Name,
            Content = request.Content,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            UserId = user.id,
            CampusId = await ResolveCampusId(request.CampusId, null)
        };
        
        var reponse = await buildingRepository.CreateAsync(building);
        return new BuildingWriteResult(await ToReponseWithCampus(reponse), null);
    }

    public async Task<IEnumerable<BuildingReponse>> GetBuildingsByUserId(string accessToken, string UserID)
    {
        var user = await currentUser.ResolveAsync(accessToken);

        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        var buildings = await buildingRepository.GetBuildingsByUserId(UserID);
        var campusNames = await CampusNames();
        return buildings.Select(building => building.ToReponse(CampusName(campusNames, building)));
    }

    /// <summary>Admin: updates the building. Employee: files a change request (area rule applies).</summary>
    public async Task<BuildingWriteResult> UpdateBuilding(UpdateBuildingRequest request, string accessToken, string buildingId)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }

        if (!AuthorizeHelper.AuthorizeForAdmin(user))
            return new BuildingWriteResult(null, await changeRequests.RequestUpdateAsync(user, buildingId, request));

        var oldBuilding = await buildingRepository.GetByIdAsync(buildingId);
        if (oldBuilding == null) throw new KeyNotFoundException("Không tồn tại building");
        var updateModel = new Building
        {
            ID = buildingId,
            Name = request.Name ?? oldBuilding.Name,
            Content = request.Content ?? oldBuilding.Content,
            Latitude = request.Latitude ?? oldBuilding.Latitude,
            Longitude = request.Longitude ?? oldBuilding.Longitude,
            UserId = user.id,
            CampusId = await ResolveCampusId(request.CampusId, oldBuilding.CampusId)
        };
        
        await buildingRepository.UpdateAsync(buildingId, updateModel);

        return new BuildingWriteResult(await ToReponseWithCampus(updateModel), null);
    }

    public async Task<bool> DeleteBuilding(string buildingId, string accessToken)
    {
        var user = await currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        
        if (!AuthorizeHelper.AuthorizeForAdmin(user))
            throw new ForbiddenAccessException("Chỉ quản trị viên được xóa tòa nhà");

        var building = await buildingRepository.GetByIdAsync(buildingId);
        if(building == null) throw new KeyNotFoundException("Không tồn tại building");
        
        await buildingRepository.DeleteAsync(buildingId);
        
        return true;
    }

    private static string? CampusName(Dictionary<string, string?> campusNames, Building building) =>
        building.CampusId != null && campusNames.TryGetValue(building.CampusId, out var name) ? name : null;
}
