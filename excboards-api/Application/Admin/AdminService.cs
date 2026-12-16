using Application.Dto;
using Application.Interfaces;
using Domain.Dto;
using Domain.Enums;
using Domain.Interfaces;
using ErrorOr;

namespace Application.Admin;

// User moderation for site admins. Callers are already authorized by the SiteAdmin policy.
public class AdminService(
    IAdminUserStore users,
    IAdminBoardRepository boards,
    IAdminAuditRepository auditRepository,
    IAdminAuditor auditor,
    IUserAccessService userAccess,
    IBoardAccessCache boardAccessCache,
    ITokenService tokenService)
{
    public const int MaxBanReasonLength = 500;

    public Task<AdminStatsDto> GetStatsAsync() => users.GetStatsAsync();

    public Task<CursorPage<AdminUserDto>> SearchUsersAsync(
        string? query, AdminUserFilter filter, PageCursor? cursor, int pageSize) =>
        users.SearchAsync(query, filter, cursor, pageSize);

    public async Task<ErrorOr<AdminUserDetailDto>> GetUserAsync(Guid userId)
    {
        var user = await users.GetDetailAsync(userId);
        return user is null ? UserNotFound() : user;
    }

    public Task<CursorPage<AdminAuditEntryDto>> GetAuditAsync(AdminAuditQuery query, TimeCursor? cursor, int pageSize) =>
        auditRepository.GetPagedAsync(query, cursor, pageSize);

    public async Task<ErrorOr<Updated>> BanAsync(Guid adminId, Guid userId, string? reason, DateTime? until)
    {
        reason = reason?.Trim() ?? "";
        if (reason.Length == 0)
            return Error.Validation("Ban.Reason", "A reason is required.");
        if (reason.Length > MaxBanReasonLength)
            return Error.Validation("Ban.Reason", $"Reason must be at most {MaxBanReasonLength} characters.");
        if (until is { } u && u <= DateTime.UtcNow)
            return Error.Validation("Ban.Until", "Ban end must be in the future.");
        if (userId == adminId)
            return Error.Validation("Ban.Self", "You can't ban yourself.");

        if (!await users.ExistsAsync(userId))
            return UserNotFound();
        if (await users.IsInAdminRoleAsync(userId))
            return Error.Conflict("Ban.Admin", "Revoke the user's admin role before banning them.");

        await users.SetBanAsync(userId, until?.ToUniversalTime(), reason, adminId);
        await tokenService.RevokeRefreshTokensForUserAsync(userId);
        await InvalidateUserAsync(userId);

        await auditor.LogAsync(adminId, AdminAction.BanUser, AuditTargetType.User, userId, reason,
            new { until });
        return Result.Updated;
    }

    public async Task<ErrorOr<Updated>> UnbanAsync(Guid adminId, Guid userId)
    {
        if (!await users.ExistsAsync(userId))
            return UserNotFound();

        await users.ClearBanAsync(userId);
        await InvalidateUserAsync(userId);

        await auditor.LogAsync(adminId, AdminAction.UnbanUser, AuditTargetType.User, userId);
        return Result.Updated;
    }

    public async Task<ErrorOr<Updated>> ForceLogoutAsync(Guid adminId, Guid userId)
    {
        if (!await users.ExistsAsync(userId))
            return UserNotFound();

        // access tokens stay valid until expiry (<= AccessTokenMinutes); refresh is what ends the session
        await tokenService.RevokeRefreshTokensForUserAsync(userId);
        await auditor.LogAsync(adminId, AdminAction.ForceLogout, AuditTargetType.User, userId);
        return Result.Updated;
    }

    public async Task<ErrorOr<Updated>> GrantAdminAsync(Guid adminId, Guid userId)
    {
        var user = await users.GetDetailAsync(userId);
        if (user is null)
            return UserNotFound();
        if (user.IsBanned)
            return Error.Conflict("Admin.Banned", "Unban the user before granting admin.");
        if (user.IsAdmin)
            return Result.Updated;

        await users.AddToAdminRoleAsync(userId);
        await userAccess.InvalidateAsync(userId);
        await auditor.LogAsync(adminId, AdminAction.GrantAdmin, AuditTargetType.User, userId);
        return Result.Updated;
    }

    public async Task<ErrorOr<Updated>> RevokeAdminAsync(Guid adminId, Guid userId)
    {
        if (userId == adminId)
            return Error.Validation("Admin.Self", "You can't revoke your own admin role.");
        if (!await users.ExistsAsync(userId))
            return UserNotFound();
        if (!await users.IsInAdminRoleAsync(userId))
            return Result.Updated;
        if (await users.CountAdminsAsync() <= 1)
            return Error.Conflict("Admin.Last", "Can't revoke the last remaining admin.");

        await users.RemoveFromAdminRoleAsync(userId);
        await userAccess.InvalidateAsync(userId);
        await auditor.LogAsync(adminId, AdminAction.RevokeAdmin, AuditTargetType.User, userId);
        return Result.Updated;
    }

    // ban state is baked into each of the user's cached board-access entries (OwnerBanned)
    private async Task InvalidateUserAsync(Guid userId)
    {
        await userAccess.InvalidateAsync(userId);
        foreach (var boardId in await boards.GetBoardIdsByOwnerAsync(userId))
            await boardAccessCache.InvalidateBoardAsync(boardId);
    }

    private static Error UserNotFound() => Error.NotFound("User.NotFound", "User not found");
}
