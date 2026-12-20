using System.Linq.Expressions;
using Application.Dto;
using Application.Interfaces;
using Domain.Dto;
using Domain.Entities;
using Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Infrastructure.Persistence.Repositories;

public class UserFollowRepository(AppDbContext context) : IFollowRepository
{
    public async Task<bool> FollowAsync(Guid followerId, Guid followeeId)
    {
        if (await IsFollowingAsync(followerId, followeeId))
            return false;

        var follow = new UserFollow
        {
            FollowerId = followerId,
            FolloweeId = followeeId,
            CreatedAt = DateTime.UtcNow
        };
        context.UserFollows.Add(follow);

        try
        {
            await context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // a concurrent request created it first
            context.Entry(follow).State = EntityState.Detached;
            return false;
        }
    }

    public Task UnfollowAsync(Guid followerId, Guid followeeId)
    {
        return context.UserFollows
            .Where(f => f.FollowerId == followerId && f.FolloweeId == followeeId)
            .ExecuteDeleteAsync();
    }

    public Task<bool> IsFollowingAsync(Guid followerId, Guid followeeId)
    {
        return context.UserFollows
            .AsNoTracking()
            .AnyAsync(f => f.FollowerId == followerId && f.FolloweeId == followeeId);
    }

    public Task<int> GetFollowerCountAsync(Guid userId)
    {
        var banned = BannedUsers();
        return context.UserFollows
            .AsNoTracking()
            .CountAsync(f => f.FolloweeId == userId && !banned.Any(u => u.Id == f.FollowerId));
    }

    public Task<int> GetFollowingCountAsync(Guid userId)
    {
        var banned = BannedUsers();
        return context.UserFollows
            .AsNoTracking()
            .CountAsync(f => f.FollowerId == userId && !banned.Any(u => u.Id == f.FolloweeId));
    }

    public async Task<CursorPage<FollowUserDto>> GetFollowersPagedAsync(Guid userId, TimeCursor? cursor, int pageSize)
    {
        var banned = BannedUsers();
        var q = context.UserFollows
            .AsNoTracking()
            .Where(f => f.FolloweeId == userId && !banned.Any(u => u.Id == f.FollowerId));

        return await PageAsync(q, cursor, pageSize, f => f.FollowerId);
    }

    public async Task<CursorPage<FollowUserDto>> GetFollowingPagedAsync(Guid userId, TimeCursor? cursor, int pageSize)
    {
        var banned = BannedUsers();
        var q = context.UserFollows
            .AsNoTracking()
            .Where(f => f.FollowerId == userId && !banned.Any(u => u.Id == f.FolloweeId));

        return await PageAsync(q, cursor, pageSize, f => f.FolloweeId);
    }

    // newest follows first; otherUser picks which side of the edge to show
    private async Task<CursorPage<FollowUserDto>> PageAsync(
        IQueryable<UserFollow> q, TimeCursor? cursor, int pageSize,
        Expression<Func<UserFollow, Guid>> otherUser)
    {
        if (cursor is { } c)
            q = q.Where(f => EF.Functions.LessThan(
                ValueTuple.Create(f.CreatedAt, f.Id), ValueTuple.Create(c.At, c.Id)));

        var rows = await q
            .Join(context.Users, otherUser, u => u.Id, (f, u) => new
            {
                f.Id,
                f.CreatedAt,
                UserId = u.Id,
                Username = u.UserName!,
                u.ProfilePictureUrl,
            })
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(pageSize + 1)
            .ToListAsync();

        var page = CursorPaging.Build(rows, pageSize, null, r => new TimeCursor(r.CreatedAt, r.Id).ToString());
        return new CursorPage<FollowUserDto>
        {
            Data = page.Data.Select(r => new FollowUserDto
            {
                UserId = r.UserId,
                Username = r.Username,
                ProfilePictureUrl = r.ProfilePictureUrl,
                FollowedAt = r.CreatedAt,
            }).ToList(),
            NextCursor = page.NextCursor,
            Total = page.Total,
        };
    }

    private IQueryable<User> BannedUsers() => context.Users.ActivelyBanned(DateTime.UtcNow);
}
