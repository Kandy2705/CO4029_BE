using CO4029_BE.Domain.Entities;

namespace CO4029_BE.Infrastructure.Repository;

public interface ICampusRepository : IRepository<Campus>
{
}

public class CampusRepository : Repository<Campus>, ICampusRepository
{
    public CampusRepository(Supabase.Client client) : base(client) { }
}
