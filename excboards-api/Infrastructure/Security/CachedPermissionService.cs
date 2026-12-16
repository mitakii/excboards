using Application.Interfaces;
using Domain.Entities;
using ErrorOr;
using Microsoft.Extensions.Caching.Hybrid;

namespace Infrastructure.Security;

public class CachedPermissionService(PermissionService inner, HybridCache cache, IUserAccessService userAccess)
    : IPermissionService, IBoardAccessCache
{
    private static string BoardKey(Guid boardId) => $"perm:board:{boardId}";
    private static string WorldBoardKey(Guid boardId) => $"perm:wb:{boardId}";

    private ValueTask<BoardAccess?> GetBoardAccessAsync(Guid boardId) =>
        cache.GetOrCreateAsync(BoardKey(boardId), (inner, boardId),
            static async (s,ct) => await s.inner.LoadBoardAccessAsync(s.boardId));

    private ValueTask<WorldBoard?> GetWorldBoardAsync(Guid boardId) =>
        cache.GetOrCreateAsync(WorldBoardKey(boardId), (inner, boardId),
            static async (s, ct) => await s.inner.LoadWorldBoardAsync(s.boardId));

    private async Task<UserAccessState> UserAsync(Guid? userId) =>
        userId is { } id ? await userAccess.GetAsync(id) : UserAccessState.None;

    public async Task<bool> IsSiteAdminAsync(Guid userId) => (await UserAsync(userId)) is { IsAdmin: true, IsBanned: false };

    public async Task<bool> UserWorldBoardIsBannedAsync(Guid userId) =>
        (await userAccess.GetAsync(userId)).IsBanned;

    public async Task<bool> WorldBoardExistsAsync(Guid boardId) =>
        await GetWorldBoardAsync(boardId) is not null;

    public async Task<bool> CanEditWorldBoardAsync(Guid userId, Guid boardId)
    {
        var board = await GetWorldBoardAsync(boardId);
        if (board is null || board.IsArchived(DateTime.UtcNow))
            return false;
        return !await UserWorldBoardIsBannedAsync(userId);
    }

    public async Task<bool> CanViewAsync(Guid? userId, Guid boardId)
    {
        var access = await GetBoardAccessAsync(boardId);
        if (access is null) return false;
        if (access.CanView(userId)) return true;
        return userId is { } id && await IsSiteAdminAsync(id);
    }

    public async Task<Dictionary<Guid, bool>?> CanViewAsync(Guid? userId, List<Guid> boardIds)
    {
        var result = await inner.GetViewAccessAsync(userId, boardIds);
        if (userId is { } id && await IsSiteAdminAsync(id))
            foreach (var key in result.Keys.ToList())
                result[key] = true;
        return result;
    }

    public async Task<bool> CanEditAsync(Guid userId, Guid boardId)
    {
        var user = await userAccess.GetAsync(userId);
        if (user.IsBanned) return false;

        var access = await GetBoardAccessAsync(boardId);
        return access is not null && (user.IsAdmin || access.CanEdit(userId));
    }

    public async Task<bool> IsOwnerAsync(Guid userId, Guid boardId) =>
        await GetBoardAccessAsync(boardId) is { } access && access.IsOwner(userId);

    public async Task<bool> IsAdminAsync(Guid userId, Guid boardId)
    {
        var user = await userAccess.GetAsync(userId);
        if (user.IsBanned) return false;

        var access = await GetBoardAccessAsync(boardId);
        return access is not null && (user.IsAdmin || access.IsAdmin(userId));
    }

    public async Task<ErrorOr<bool>> SafeCheckEditPermissionAsync(Guid userId, Guid boardId)
    {
        var access = await GetBoardAccessAsync(boardId);
        var user = await userAccess.GetAsync(userId);

        if (access is null || !(access.CanView(userId) || user is { IsAdmin: true, IsBanned: false }))
            return Error.NotFound("Board.NotFound", "Board not found");

        if (user.IsBanned || !(user.IsAdmin || access.CanEdit(userId)))
            return Error.Forbidden("Board.Forbidden", "You do not have permission to edit this board.");

        return true;
    }

    public async Task<bool> IsEditViaAdminOverrideAsync(Guid userId, Guid boardId)
    {
        var access = await GetBoardAccessAsync(boardId);
        return access is not null && !access.CanEdit(userId) && await IsSiteAdminAsync(userId);
    }

    public Task InvalidateBoardAsync(Guid boardId) =>
        cache.RemoveAsync([BoardKey(boardId), WorldBoardKey(boardId)]).AsTask();
}
