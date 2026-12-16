using Domain.Dto;
using Domain.Entities;
using Domain.Interfaces;
using Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories;

public class AdminBoardRepository(AppDbContext context) : IAdminBoardRepository
{
    public async Task<CursorPage<AdminBoardDto>> SearchAsync(
        string? query, Guid? ownerId, AdminBoardFilter filter, TimeCursor? cursor, int pageSize)
    {
        var now = DateTime.UtcNow;
        var banned = context.Users.ActivelyBanned(now);

        var q = context.UserBoards.IgnoreQueryFilters().AsNoTracking();

        q = filter switch
        {
            AdminBoardFilter.Published => q.Where(b => b.DeletedAt == null && b.IsPublished),
            AdminBoardFilter.Private => q.Where(b => b.DeletedAt == null && !b.IsPublished),
            AdminBoardFilter.Deleted => q.Where(b => b.DeletedAt != null),
            AdminBoardFilter.BannedOwner => q.Where(b => b.DeletedAt == null && banned.Any(u => u.Id == b.UserId)),
            _ => q.Where(b => b.DeletedAt == null),
        };

        if (ownerId is { } oid)
            q = q.Where(b => b.UserId == oid);

        if (!string.IsNullOrWhiteSpace(query))
        {
            var pattern = $"%{query.Trim()}%";
            q = q.Where(b => EF.Functions.ILike(b.Name, pattern)
                             || context.Users.Any(u => u.Id == b.UserId && EF.Functions.ILike(u.UserName!, pattern)));
        }

        int? total = cursor is null ? await q.CountAsync() : null;

        if (cursor is { } c)
            q = q.Where(b => EF.Functions.LessThan(
                ValueTuple.Create(b.Created, b.Id), ValueTuple.Create(c.At, c.Id)));

        var rows = await q
            .OrderByDescending(b => b.Created)
            .ThenByDescending(b => b.Id)
            .Take(pageSize + 1)
            .Select(b => new AdminBoardDto
            {
                Id = b.Id,
                Name = b.Name,
                Description = b.Description,
                OwnerId = b.UserId,
                OwnerUsername = context.Users.Where(u => u.Id == b.UserId)
                    .Select(u => u.UserName).FirstOrDefault() ?? "",
                OwnerBanned = banned.Any(u => u.Id == b.UserId),
                IsPublished = b.IsPublished,
                Created = b.Created,
                Updated = b.Updated,
                DeletedAt = b.DeletedAt,
                CollaboratorCount = context.BoardCollaborators.IgnoreQueryFilters().Count(cb => cb.BoardId == b.Id),
                LikesCount = b.BoardLikes.Count,
            })
            .ToListAsync();

        return CursorPaging.Build(rows, pageSize, total, b => new TimeCursor(b.Created, b.Id).ToString());
    }

    public Task<UserBoard?> GetIncludingDeletedAsync(Guid boardId) =>
        context.UserBoards
            .IgnoreQueryFilters()
            .Include(b => b.Collaborators)
            .FirstOrDefaultAsync(b => b.Id == boardId);

    public Task<bool> NameTakenAsync(Guid ownerId, string normalizedName, Guid excludeBoardId) =>
        context.UserBoards
            .IgnoreQueryFilters()
            .AnyAsync(b => b.UserId == ownerId && b.NormalizedName == normalizedName && b.Id != excludeBoardId);

    public Task<List<Guid>> GetBoardIdsByOwnerAsync(Guid ownerId) =>
        context.UserBoards
            .IgnoreQueryFilters()
            .Where(b => b.UserId == ownerId)
            .Select(b => b.Id)
            .ToListAsync();

    public Task SaveChangesAsync() => context.SaveChangesAsync();
}
