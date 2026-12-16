using System.Linq.Expressions;

namespace Infrastructure.Identity;

public static class UserBanFilters
{
    // Translatable form of User.IsActivelyBanned. An expired temporary ban stops matching
    // on its own, so no job is needed to lift it.
    public static Expression<Func<User, bool>> IsActivelyBanned(DateTime now) =>
        u => u.IsBanned && (u.BannedUntil == null || u.BannedUntil > now);

    // Users whose content is hidden right now; compose into board queries as a subquery
    public static IQueryable<User> ActivelyBanned(this IQueryable<User> users, DateTime now) =>
        users.Where(IsActivelyBanned(now));
}
