using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;

namespace CO4029_BE.Application.Services;

public static class UserLookup
{
    /// <summary>The users with these ids in one query, keyed by id (unknown ids are left out).</summary>
    public static async Task<Dictionary<string, User>> GetMapAsync(this IUserRepository users, IEnumerable<string?> ids)
    {
        var list = ids.Where(id => !string.IsNullOrEmpty(id)).Select(id => id!).Distinct().ToList();
        if (list.Count == 0)
            return new Dictionary<string, User>();
        return (await users.GetByIdsAsync(list))
            .Where(user => user.id != null)
            .GroupBy(user => user.id!)
            .ToDictionary(group => group.Key, group => group.First());
    }

    public static User? Find(this IReadOnlyDictionary<string, User> users, string? id) =>
        id != null && users.TryGetValue(id, out var user) ? user : null;
}

public static class CurrentUserResolverExtensions
{
    /// <summary>Null (guest) without a token; a token that is given must be valid (401 otherwise).</summary>
    public static async Task<User?> ResolveOptionalAsync(this CO4029_BE.Application.Abstractions.ICurrentUserResolver resolver,
        string? accessToken)
        => accessToken == null ? null : await resolver.ResolveAsync(accessToken);
}
