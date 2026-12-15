using CO4029_BE.Domain.Entities;
using Supabase.Postgrest;

namespace CO4029_BE.Infrastructure.Repository;

public interface IStaffAreaAssignmentRepository : IRepository<StaffAreaAssignment>
{
    Task<IEnumerable<StaffAreaAssignment>> GetByUserIdAsync(string userId);
}

public class StaffAreaAssignmentRepository : Repository<StaffAreaAssignment>, IStaffAreaAssignmentRepository
{
    public StaffAreaAssignmentRepository(Supabase.Client client) : base(client) { }

    public async Task<IEnumerable<StaffAreaAssignment>> GetByUserIdAsync(string userId)
    {
        var response = await Table
            .Filter("user_id", Constants.Operator.Equals, userId)
            .Get();
        return response.Models;
    }
}
