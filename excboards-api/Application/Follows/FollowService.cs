using Application.Dto;
using Application.Interfaces;
using Domain.Dto;
using ErrorOr;

namespace Application.Follows;

public class FollowService(IFollowRepository followRepository, IUserAccessService userAccess)
{
    public async Task<ErrorOr<FollowStatsDto>> FollowAsync(Guid followerId, Guid followeeId)
    {
        if (followerId == followeeId)
            return Error.Validation("Follow.Self", "You can't follow yourself.");

        var target = await userAccess.GetAsync(followeeId);
        if (!target.Exists || target.IsBanned)
            return UserNotFound();

        await followRepository.FollowAsync(followerId, followeeId);
        return await GetStatsCoreAsync(followeeId, followerId);
    }
    
    public async Task<ErrorOr<FollowStatsDto>> UnfollowAsync(Guid followerId, Guid followeeId)
    {
        if (followerId == followeeId)
            return Error.Validation("Follow.Self", "You can't follow yourself.");

        await followRepository.UnfollowAsync(followerId, followeeId);
        return await GetStatsCoreAsync(followeeId, followerId);
    }

    public async Task<ErrorOr<FollowStatsDto>> GetStatsAsync(Guid userId, Guid? viewerId)
    {
        var target = await userAccess.GetAsync(userId);
        if (!target.Exists || target.IsBanned)
            return UserNotFound();

        return await GetStatsCoreAsync(userId, viewerId);
    }

    public async Task<ErrorOr<CursorPage<FollowUserDto>>> GetFollowersAsync(Guid userId, TimeCursor? cursor, int pageSize)
    {
        var target = await userAccess.GetAsync(userId);
        if (!target.Exists || target.IsBanned)
            return UserNotFound();

        return await followRepository.GetFollowersPagedAsync(userId, cursor, pageSize);
    }

    public async Task<ErrorOr<CursorPage<FollowUserDto>>> GetFollowingAsync(Guid userId, TimeCursor? cursor, int pageSize)
    {
        var target = await userAccess.GetAsync(userId);
        if (!target.Exists || target.IsBanned)
            return UserNotFound();

        return await followRepository.GetFollowingPagedAsync(userId, cursor, pageSize);
    }

    private async Task<FollowStatsDto> GetStatsCoreAsync(Guid userId, Guid? viewerId) => new()
    {
        FollowerCount = await followRepository.GetFollowerCountAsync(userId),
        FollowingCount = await followRepository.GetFollowingCountAsync(userId),
        IsFollowing = viewerId is { } v && v != userId
            ? await followRepository.IsFollowingAsync(v, userId)
            : null,
    };

    private static Error UserNotFound() => Error.NotFound("User.NotFound", "User not found");
}
