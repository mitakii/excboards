using Application.Dto;
using Application.Follows;
using Application.Interfaces;
using Domain.Dto;
using ErrorOr;
using Xunit;

namespace Tests.Follows;

public class FollowServiceTests
{
    private readonly Guid _me = Guid.NewGuid();
    private readonly Guid _author = Guid.NewGuid();
    private readonly FakeFollowRepository _follows = new();
    private readonly StubUserAccess _access = new();

    public FollowServiceTests()
    {
        _access.Users[_me] = new UserAccessState(true, false, false);
        _access.Users[_author] = new UserAccessState(true, false, false);
    }

    private FollowService Service() => new(_follows, _access);

    [Fact]
    public async Task Follow_Self_IsRejected()
    {
        var result = await Service().FollowAsync(_me, _me);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Empty(_follows.Edges);
    }

    [Fact]
    public async Task Follow_MissingUser_IsNotFound()
    {
        var result = await Service().FollowAsync(_me, Guid.NewGuid());
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Empty(_follows.Edges);
    }

    [Fact]
    public async Task Follow_BannedUser_IsNotFound()
    {
        var banned = Guid.NewGuid();
        _access.Users[banned] = new UserAccessState(true, false, true);

        var result = await Service().FollowAsync(_me, banned);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Empty(_follows.Edges);
    }

    [Fact]
    public async Task Follow_IsIdempotent_AndReturnsFreshStats()
    {
        await Service().FollowAsync(_me, _author);
        var result = await Service().FollowAsync(_me, _author);

        Assert.False(result.IsError);
        Assert.Single(_follows.Edges);
        Assert.Equal(1, result.Value.FollowerCount);
        Assert.True(result.Value.IsFollowing);
    }

    [Fact]
    public async Task Unfollow_WhenNotFollowing_IsNoOp()
    {
        var result = await Service().UnfollowAsync(_me, _author);

        Assert.False(result.IsError);
        Assert.Equal(0, result.Value.FollowerCount);
        Assert.False(result.Value.IsFollowing);
    }

    [Fact]
    public async Task Stats_CountBothDirections_AndHideIsFollowingForSelfAndAnonymous()
    {
        var other = Guid.NewGuid();
        _access.Users[other] = new UserAccessState(true, false, false);
        await Service().FollowAsync(_me, _author);
        await Service().FollowAsync(other, _author);
        await Service().FollowAsync(_author, _me);

        var stats = (await Service().GetStatsAsync(_author, null)).Value;
        Assert.Equal(2, stats.FollowerCount);
        Assert.Equal(1, stats.FollowingCount);
        Assert.Null(stats.IsFollowing);

        Assert.Null((await Service().GetStatsAsync(_author, _author)).Value.IsFollowing);
        Assert.True((await Service().GetStatsAsync(_author, _me)).Value.IsFollowing);
    }

    private sealed class StubUserAccess : IUserAccessService
    {
        public Dictionary<Guid, UserAccessState> Users { get; } = new();
        public Task<UserAccessState> GetAsync(Guid userId) =>
            Task.FromResult(Users.GetValueOrDefault(userId, UserAccessState.None));
        public Task InvalidateAsync(Guid userId) => Task.CompletedTask;
    }

    private sealed class FakeFollowRepository : IFollowRepository
    {
        public HashSet<(Guid Follower, Guid Followee)> Edges { get; } = [];

        public Task<bool> FollowAsync(Guid followerId, Guid followeeId) =>
            Task.FromResult(Edges.Add((followerId, followeeId)));

        public Task UnfollowAsync(Guid followerId, Guid followeeId)
        {
            Edges.Remove((followerId, followeeId));
            return Task.CompletedTask;
        }

        public Task<bool> IsFollowingAsync(Guid followerId, Guid followeeId) =>
            Task.FromResult(Edges.Contains((followerId, followeeId)));

        public Task<int> GetFollowerCountAsync(Guid userId) =>
            Task.FromResult(Edges.Count(e => e.Followee == userId));

        public Task<int> GetFollowingCountAsync(Guid userId) =>
            Task.FromResult(Edges.Count(e => e.Follower == userId));

        public Task<CursorPage<FollowUserDto>> GetFollowersPagedAsync(Guid userId, TimeCursor? cursor, int pageSize) =>
            throw new NotImplementedException();

        public Task<CursorPage<FollowUserDto>> GetFollowingPagedAsync(Guid userId, TimeCursor? cursor, int pageSize) =>
            throw new NotImplementedException();
    }
}
