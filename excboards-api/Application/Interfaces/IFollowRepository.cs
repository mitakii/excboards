using Application.Dto;
using Domain.Dto;

namespace Application.Interfaces;

public interface IFollowRepository
{
    Task<bool> FollowAsync(Guid followerId, Guid followeeId);
    Task UnfollowAsync(Guid followerId, Guid followeeId);
    Task<bool> IsFollowingAsync(Guid followerId, Guid followeeId);
    Task<int> GetFollowerCountAsync(Guid userId);
    Task<int> GetFollowingCountAsync(Guid userId);
    Task<CursorPage<FollowUserDto>> GetFollowersPagedAsync(Guid userId, TimeCursor? cursor, int pageSize);
    Task<CursorPage<FollowUserDto>> GetFollowingPagedAsync(Guid userId, TimeCursor? cursor, int pageSize);
}
