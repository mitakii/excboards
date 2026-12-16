using Application.Auth;
using Application.Dto;
using Application.Interfaces;
using Domain.Dto;
using Domain.Enums;

namespace Tests.Fakes;

public class FakeAdminAuditor : IAdminAuditor
{
    public List<(Guid AdminId, AdminAction Action, Guid TargetId)> Entries { get; } = [];

    public Task LogAsync(Guid adminId, AdminAction action, AuditTargetType targetType, Guid targetId,
        string? reason = null, object? details = null)
    {
        Entries.Add((adminId, action, targetId));
        return Task.CompletedTask;
    }

    public Task LogThrottledAsync(Guid adminId, AdminAction action, AuditTargetType targetType, Guid targetId,
        TimeSpan window) => LogAsync(adminId, action, targetType, targetId);
}

public class FakeBoardAccessCache : IBoardAccessCache
{
    public List<Guid> Invalidated { get; } = [];

    public Task InvalidateBoardAsync(Guid boardId)
    {
        Invalidated.Add(boardId);
        return Task.CompletedTask;
    }
}

public class FakeUserAccessService : IUserAccessService
{
    public List<Guid> Invalidated { get; } = [];
    public Task<UserAccessState> GetAsync(Guid userId) => Task.FromResult(UserAccessState.None);

    public Task InvalidateAsync(Guid userId)
    {
        Invalidated.Add(userId);
        return Task.CompletedTask;
    }
}

public class FakeTokenService : ITokenService
{
    public List<Guid> Revoked { get; } = [];

    public Task<TokenPair> IssueSessionAsync(Guid userId, string userName, string email,
        IEnumerable<string>? roles = null) => throw new NotSupportedException();

    public Task<RefreshOutcome> RefreshTokensAsync(string rawRefreshToken) => throw new NotSupportedException();
    public Task RevokeSessionAsync(Guid userId, Guid sessionId) => Task.CompletedTask;

    public Task RevokeRefreshTokensForUserAsync(Guid userId)
    {
        Revoked.Add(userId);
        return Task.CompletedTask;
    }
}

public class FakeAdminUserStore : IAdminUserStore
{
    public HashSet<Guid> Users { get; } = [];
    public HashSet<Guid> Admins { get; } = [];
    public Dictionary<Guid, (DateTime? Until, string Reason)> Bans { get; } = [];

    public Task<CursorPage<AdminUserDto>> SearchAsync(string? query, AdminUserFilter filter, PageCursor? cursor,
        int pageSize) => throw new NotSupportedException();

    public Task<AdminUserDetailDto?> GetDetailAsync(Guid userId) =>
        Task.FromResult(Users.Contains(userId)
            ? new AdminUserDetailDto { UserId = userId, IsAdmin = Admins.Contains(userId), IsBanned = Bans.ContainsKey(userId) }
            : null);

    public Task<bool> ExistsAsync(Guid userId) => Task.FromResult(Users.Contains(userId));

    public Task SetBanAsync(Guid userId, DateTime? until, string reason, Guid adminId)
    {
        Bans[userId] = (until, reason);
        return Task.CompletedTask;
    }

    public Task ClearBanAsync(Guid userId)
    {
        Bans.Remove(userId);
        return Task.CompletedTask;
    }

    public Task<bool> IsInAdminRoleAsync(Guid userId) => Task.FromResult(Admins.Contains(userId));

    public Task AddToAdminRoleAsync(Guid userId)
    {
        Admins.Add(userId);
        return Task.CompletedTask;
    }

    public Task RemoveFromAdminRoleAsync(Guid userId)
    {
        Admins.Remove(userId);
        return Task.CompletedTask;
    }

    public Task<int> CountAdminsAsync() => Task.FromResult(Admins.Count);
    public Task<AdminStatsDto> GetStatsAsync() => Task.FromResult(new AdminStatsDto());
}
