using Supabase.Postgrest;
using Supabase.Postgrest.Interfaces;
using Supabase.Postgrest.Models;

namespace CO4029_BE.Infrastructure.Repository
{
    public interface IRepository<T> where T : BaseModel, new()
    {
        Task<IEnumerable<T>> GetAllAsync();
        Task<T?> GetByIdAsync(string id);
        Task<T> CreateAsync(T entity);
        Task UpdateAsync(string id, T entity);
        Task DeleteAsync(string id);
        Task<int> CountAsync();
    }

    public class Repository<T> : IRepository<T> where T : BaseModel, new()
    {
        protected readonly Supabase.Client Client;
        // A fresh query builder per call: Postgrest tables accumulate filters, so reusing one instance
        // made a second query in the same request inherit the first query's filters.
        protected IPostgrestTable<T> Table => Client.Postgrest.Table<T>();

        public Repository(Supabase.Client client)
        {
            Client = client;
        }

        public async Task<IEnumerable<T>> GetAllAsync()
        {
            var response = await Table.Get();
            return response.Models;
        }

        public async Task<T?> GetByIdAsync(string id)
        {
            var model = await Table
                .Filter("id", Constants.Operator.Equals, id)
                .Get();

            return model.Models.FirstOrDefault();
        }

        public async Task<T> CreateAsync(T entity)
        {
            var response = await Table.Insert(entity);
            return response.Model!;
        }

        public async Task UpdateAsync(string id, T entity)
        {
            await Table
                .Filter("id", Constants.Operator.Equals, id)
                .Update(entity);
        }

        public async Task DeleteAsync(string id)
        {
            await Table
                .Filter("id", Constants.Operator.Equals, id)
                .Delete();
        }

        public async Task<int> CountAsync()
        {
            return await Client.Postgrest
                .Table<T>()
                .Count(Constants.CountType.Exact);
        }

        /// <summary>Every row of <paramref name="query"/> (fully ordered), page by page, up to <paramref name="maxRows"/>.</summary>
        protected static Task<RangeFetchResult<T>> FetchAllPagesAsync(Func<IPostgrestTable<T>> query, int maxRows)
            => PageReader.ReadAllAsync<T>(
                async (from, to) => (await query().Range(from, to).Get()).Models, maxRows);

        protected static string Timestamp(DateTime utc) =>
            DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("O");
    }

    public record RangeFetchResult<T>(IReadOnlyList<T> Items, bool Truncated);

    public static class PageReader
    {
        public const int PageSize = 1000;

        /// <summary>
        /// PostgREST answers at most 1000 rows per request, so a large range is read page by page with
        /// inclusive [from, to] row ranges. Stops at <paramref name="maxRows"/>; Truncated tells whether rows were left.
        /// </summary>
        public static async Task<RangeFetchResult<T>> ReadAllAsync<T>(Func<int, int, Task<List<T>>> readRange, int maxRows)
        {
            var items = new List<T>();
            while (items.Count < maxRows)
            {
                var from = items.Count;
                var to = Math.Min(from + PageSize, maxRows) - 1;
                var page = await readRange(from, to);
                // An empty page is the only reliable end: the server may return fewer rows than asked for.
                if (page.Count == 0)
                    return new RangeFetchResult<T>(items, false);
                items.AddRange(page);
            }
            var more = (await readRange(maxRows, maxRows)).Count > 0;
            return new RangeFetchResult<T>(items, more);
        }
    }
}
