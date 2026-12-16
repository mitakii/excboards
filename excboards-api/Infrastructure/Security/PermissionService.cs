using Domain.Entities;
using Infrastructure.Identity;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Security;

// Uncached DB loaders behind CachedPermissionService (the registered IPermissionService).
public class PermissionService(AppDbContext context)
{
    public async Task<BoardAccess?> LoadBoardAccessAsync(Guid boardId)
    {
        var now = DateTime.UtcNow;
        var banned = context.Users.ActivelyBanned(now);

        var row = await context.UserBoards
            .AsNoTracking()
            .Where(b => b.Id == boardId)
            .Select(b => new
            {
                b.UserId,
                b.IsPublished,
                OwnerBanned = banned.Any(u => u.Id == b.UserId),
                Collaborators = b.Collaborators.Select(c => new { c.UserId, c.Permission }).ToList(),
            })
            .FirstOrDefaultAsync();

        return row is null
            ? null
            : new BoardAccess(row.UserId, row.IsPublished,
                row.Collaborators.ToDictionary(c => c.UserId, c => c.Permission),
                row.OwnerBanned);
    }

    public Task<WorldBoard?> LoadWorldBoardAsync(Guid boardId)
        => context.WorldBoards.AsNoTracking().FirstOrDefaultAsync(b => b.Id == boardId);

    public Task<Dictionary<Guid, bool>> GetViewAccessAsync(Guid? userId, List<Guid> boardIds)
    {
        var banned = context.Users.ActivelyBanned(DateTime.UtcNow);
        return context.UserBoards
            .AsNoTracking()
            .Where(b => boardIds.Contains(b.Id))
            .Select(b => new
            {
                b.Id,
                Permission = !banned.Any(u => u.Id == b.UserId)
                             && (b.IsPublished
                                 || b.UserId == userId
                                 || b.Collaborators.Any(c => c.UserId == userId)),
            })
            .ToDictionaryAsync(b => b.Id, b => b.Permission);
    }
}
