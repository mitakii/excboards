using Application.Auth;
using Application.Interfaces;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace Infrastructure.Security;

public class CachedUserAccessService(AppDbContext context, HybridCache cache) : IUserAccessService
{
    private static readonly HybridCacheEntryOptions EntryOptions = new()
    {
        Expiration = TimeSpan.FromMinutes(5),
        LocalCacheExpiration = TimeSpan.FromSeconds(10),
    };

    private sealed record CachedState(bool Exists, bool IsAdmin, bool IsBanned, DateTime? BannedUntil);

    private static string Key(Guid userId) => $"perm:user:{userId}";

    public async Task<UserAccessState> GetAsync(Guid userId)
    {
        var state = await cache.GetOrCreateAsync(Key(userId), (context, userId),
            static async (s, ct) => await LoadAsync(s.context, s.userId, ct), EntryOptions);

        if (!state.Exists)
            return UserAccessState.None;

        // evaluate expiry at read time so a cached temporary ban lapses on schedule
        var banned = state.IsBanned && (state.BannedUntil is null || state.BannedUntil > DateTime.UtcNow);
        return new UserAccessState(true, state.IsAdmin, banned);
    }

    public Task InvalidateAsync(Guid userId) => cache.RemoveAsync(Key(userId)).AsTask();

    private static async Task<CachedState> LoadAsync(AppDbContext context, Guid userId, CancellationToken ct)
    {
        var user = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsBanned, u.BannedUntil })
            .FirstOrDefaultAsync(ct);

        if (user is null)
            return new CachedState(false, false, false, null);

        var isAdmin = await context.UserRoles
            .Where(ur => ur.UserId == userId)
            .Join(context.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.NormalizedName)
            .AnyAsync(n => n == Roles.Admin.ToUpperInvariant(), ct);

        return new CachedState(true, isAdmin, user.IsBanned, user.BannedUntil);
    }
}
