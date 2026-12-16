using Application.Auth;
using Application.Dto;
using Application.Interfaces;
using Domain.Dto;
using Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Identity.Services;

public class AdminUserStore(AppDbContext context, UserManager<User> userManager) : IAdminUserStore
{
    private static readonly string AdminRoleNormalized = Roles.Admin.ToUpperInvariant();

    private IQueryable<Guid> AdminUserIds() =>
        context.UserRoles
            .Join(context.Roles.Where(r => r.NormalizedName == AdminRoleNormalized),
                ur => ur.RoleId, r => r.Id, (ur, _) => ur.UserId);

    public async Task<CursorPage<AdminUserDto>> SearchAsync(
        string? query, AdminUserFilter filter, PageCursor? cursor, int pageSize)
    {
        var now = DateTime.UtcNow;
        var adminIds = AdminUserIds();
        var q = context.Users.AsNoTracking();

        q = filter switch
        {
            AdminUserFilter.Banned => q.Where(UserBanFilters.IsActivelyBanned(now)),
            AdminUserFilter.Admins => q.Where(u => adminIds.Contains(u.Id)),
            _ => q,
        };

        if (!string.IsNullOrWhiteSpace(query))
        {
            var pattern = $"%{query.Trim()}%";
            q = q.Where(u => EF.Functions.ILike(u.UserName!, pattern) || EF.Functions.ILike(u.Email!, pattern));
        }

        int? total = cursor is null ? await q.CountAsync() : null;

        if (cursor is { } c)
            q = q.Where(u => EF.Functions.GreaterThan(
                ValueTuple.Create(u.UserName, u.Id), ValueTuple.Create(c.Key, c.Id)));

        var rows = await q
            .OrderBy(u => u.UserName)
            .ThenBy(u => u.Id)
            .Take(pageSize + 1)
            .Select(u => new AdminUserDto
            {
                UserId = u.Id,
                Username = u.UserName!,
                Email = u.Email ?? "",
                ProfilePictureUrl = u.ProfilePictureUrl,
                CreatedAtUtc = u.CreatedAtUtc,
                IsAdmin = adminIds.Contains(u.Id),
                IsBanned = u.IsBanned && (u.BannedUntil == null || u.BannedUntil > now),
                BannedAt = u.BannedAt,
                BannedUntil = u.BannedUntil,
                BanReason = u.BanReason,
                BoardCount = context.UserBoards.Count(b => b.UserId == u.Id),
            })
            .ToListAsync();

        return CursorPaging.Build(rows, pageSize, total, u => new PageCursor(u.Username, u.UserId).ToString());
    }

    public Task<AdminUserDetailDto?> GetDetailAsync(Guid userId)
    {
        var now = DateTime.UtcNow;
        var adminIds = AdminUserIds();
        return context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new AdminUserDetailDto
            {
                UserId = u.Id,
                Username = u.UserName!,
                Email = u.Email ?? "",
                ProfilePictureUrl = u.ProfilePictureUrl,
                CreatedAtUtc = u.CreatedAtUtc,
                IsAdmin = adminIds.Contains(u.Id),
                IsBanned = u.IsBanned && (u.BannedUntil == null || u.BannedUntil > now),
                BannedAt = u.BannedAt,
                BannedUntil = u.BannedUntil,
                BanReason = u.BanReason,
                BannedById = u.BannedById,
                BoardCount = context.UserBoards.Count(b => b.UserId == u.Id),
                ActiveSessions = context.RefreshTokens
                    .Where(t => t.UserId == u.Id && !t.IsUsed && t.Expires > now)
                    .Select(t => t.SessionId)
                    .Distinct()
                    .Count(),
            })
            .FirstOrDefaultAsync();
    }

    public Task<bool> ExistsAsync(Guid userId) => context.Users.AnyAsync(u => u.Id == userId);

    public async Task SetBanAsync(Guid userId, DateTime? until, string reason, Guid adminId)
    {
        await context.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.IsBanned, true)
                .SetProperty(u => u.BannedAt, DateTime.UtcNow)
                .SetProperty(u => u.BannedUntil, until)
                .SetProperty(u => u.BanReason, reason)
                .SetProperty(u => u.BannedById, adminId));
    }

    public async Task ClearBanAsync(Guid userId)
    {
        await context.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.IsBanned, false)
                .SetProperty(u => u.BannedAt, (DateTime?)null)
                .SetProperty(u => u.BannedUntil, (DateTime?)null)
                .SetProperty(u => u.BanReason, (string?)null)
                .SetProperty(u => u.BannedById, (Guid?)null));
    }

    public Task<bool> IsInAdminRoleAsync(Guid userId) => AdminUserIds().AnyAsync(id => id == userId);

    public async Task AddToAdminRoleAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not null && !await userManager.IsInRoleAsync(user, Roles.Admin))
            await userManager.AddToRoleAsync(user, Roles.Admin);
    }

    public async Task RemoveFromAdminRoleAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not null && await userManager.IsInRoleAsync(user, Roles.Admin))
            await userManager.RemoveFromRoleAsync(user, Roles.Admin);
    }

    public Task<int> CountAdminsAsync() => AdminUserIds().Distinct().CountAsync();

    public async Task<AdminStatsDto> GetStatsAsync()
    {
        var now = DateTime.UtcNow;
        var d7 = now.AddDays(-7);
        var d30 = now.AddDays(-30);
        var boards = context.UserBoards.AsNoTracking();

        // sequential: one DbContext can't run queries in parallel
        return new AdminStatsDto
        {
            TotalUsers = await context.Users.CountAsync(),
            BannedUsers = await context.Users.CountAsync(UserBanFilters.IsActivelyBanned(now)),
            Admins = await CountAdminsAsync(),
            NewUsers7d = await context.Users.CountAsync(u => u.CreatedAtUtc >= d7),
            NewUsers30d = await context.Users.CountAsync(u => u.CreatedAtUtc >= d30),
            TotalBoards = await boards.CountAsync(),
            PublishedBoards = await boards.CountAsync(b => b.IsPublished),
            DeletedBoardsPendingPurge = await context.UserBoards.IgnoreQueryFilters().CountAsync(b => b.DeletedAt != null),
            NewBoards7d = await boards.CountAsync(b => b.Created >= d7),
            NewBoards30d = await boards.CountAsync(b => b.Created >= d30),
            ActiveSessions = await context.RefreshTokens
                .Where(t => !t.IsUsed && t.Expires > now)
                .Select(t => new { t.UserId, t.SessionId })
                .Distinct()
                .CountAsync(),
        };
    }
}
