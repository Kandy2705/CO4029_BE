using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Domain.Entities;

namespace CO4029_BE.API.Contracts.Mappers;

public static class CampusMapper
{
    public static CampusResponse ToResponse(this Campus campus, int buildingCount) => new()
    {
        Id = campus.Id,
        Name = campus.Name,
        Address = campus.Address,
        OriginLatitude = campus.OriginLatitude,
        OriginLongitude = campus.OriginLongitude,
        OriginAltitude = campus.OriginAltitude,
        RadiusMeters = campus.RadiusMeters,
        BuildingCount = buildingCount
    };

    public static EntranceResponse ToResponse(this BuildingEntrance entrance) => new()
    {
        Id = entrance.Id,
        BuildingId = entrance.BuildingId,
        Name = entrance.Name,
        Latitude = entrance.Latitude,
        Longitude = entrance.Longitude,
        IsPrimary = entrance.IsPrimary,
        SortOrder = entrance.SortOrder
    };

    /// <summary>The order the API returns entrances in: sortOrder, then name.</summary>
    public static IEnumerable<BuildingEntrance> InDisplayOrder(this IEnumerable<BuildingEntrance> entrances) =>
        entrances
            .OrderBy(entrance => entrance.SortOrder)
            .ThenBy(entrance => entrance.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entrance => entrance.Id, StringComparer.Ordinal);
}
