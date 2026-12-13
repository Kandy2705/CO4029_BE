using CO4029_BE.Domain.Entities;

namespace CO4029_BE.Infrastructure.Repository;

public interface IBuildingEntranceRepository : IRepository<BuildingEntrance>
{
    Task<IEnumerable<BuildingEntrance>> GetByBuildingIdAsync(string buildingId);
}

public class BuildingEntranceRepository : Repository<BuildingEntrance>, IBuildingEntranceRepository
{
    public BuildingEntranceRepository(Supabase.Client client) : base(client) { }

    public async Task<IEnumerable<BuildingEntrance>> GetByBuildingIdAsync(string buildingId)
    {
        var response = await Table
            .Where(entrance => entrance.BuildingId == buildingId)
            .Get();
        return response.Models;
    }
}
