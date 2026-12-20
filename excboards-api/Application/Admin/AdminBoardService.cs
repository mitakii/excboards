using Application.Interfaces;
using Domain.Dto;
using Domain.Enums;
using Domain.Interfaces;
using ErrorOr;

namespace Application.Admin;

// Board moderation for site admins. Callers are already authorized by the SiteAdmin policy.
public class AdminBoardService(
    IAdminBoardRepository boards,
    IAdminUserStore users,
    IAdminAuditor auditor,
    IBoardAccessCache accessCache)
{
    public Task<CursorPage<AdminBoardDto>> SearchAsync(
        string? query, Guid? ownerId, AdminBoardFilter filter, TimeCursor? cursor, int pageSize) =>
        boards.SearchAsync(query, ownerId, filter, cursor, pageSize);

    public async Task<ErrorOr<Updated>> SetPublishedAsync(Guid adminId, Guid boardId, bool published)
    {
        var board = await boards.GetIncludingDeletedAsync(boardId);
        if (board is null || board.DeletedAt is not null)
            return BoardNotFound();

        if (board.IsPublished != published)
        {
            if (published)
                board.PublishedAt = DateTime.UtcNow;
            board.IsPublished = published;
            await boards.SaveChangesAsync();
            await accessCache.InvalidateBoardAsync(boardId);
        }

        await auditor.LogAsync(adminId,
            published ? AdminAction.PublishBoard : AdminAction.UnpublishBoard,
            AuditTargetType.Board, boardId);
        return Result.Updated;
    }

    public async Task<ErrorOr<Deleted>> DeleteAsync(Guid adminId, Guid boardId, string? reason)
    {
        var board = await boards.GetIncludingDeletedAsync(boardId);
        if (board is null || board.DeletedAt is not null)
            return BoardNotFound();

        // soft-delete; DeletedBoardsCleanupJob purges storage after the grace period
        board.DeletedAt = DateTime.UtcNow;
        await boards.SaveChangesAsync();
        await accessCache.InvalidateBoardAsync(boardId);

        await auditor.LogAsync(adminId, AdminAction.DeleteBoard, AuditTargetType.Board, boardId, reason);
        return Result.Deleted;
    }

    public async Task<ErrorOr<Updated>> RestoreAsync(Guid adminId, Guid boardId)
    {
        // a purged board is gone from the table, so this also covers "already swept"
        var board = await boards.GetIncludingDeletedAsync(boardId);
        if (board is null)
            return Error.NotFound("Board.NotFound", "Board not found or already purged.");
        if (board.DeletedAt is null)
            return Error.Conflict("Board.NotDeleted", "Board is not deleted.");

        board.DeletedAt = null;
        await boards.SaveChangesAsync();
        await accessCache.InvalidateBoardAsync(boardId);

        await auditor.LogAsync(adminId, AdminAction.RestoreBoard, AuditTargetType.Board, boardId);
        return Result.Updated;
    }

    public async Task<ErrorOr<Updated>> TransferAsync(Guid adminId, Guid boardId, Guid newOwnerId)
    {
        var board = await boards.GetIncludingDeletedAsync(boardId);
        if (board is null || board.DeletedAt is not null)
            return BoardNotFound();
        if (board.UserId == newOwnerId)
            return Error.Validation("Board.Transfer", "User already owns this board.");
        if (!await users.ExistsAsync(newOwnerId))
            return Error.NotFound("User.NotFound", "User not found");
        if (await boards.NameTakenAsync(newOwnerId, board.NormalizedName, board.Id))
            return Error.Conflict("Board.DuplicateName",
                $"The new owner already has a board named \"{board.Name}\". Rename it first.");

        var previousOwner = board.UserId;
        board.UserId = newOwnerId;

        // the new owner has full access; a leftover collaborator row would be redundant
        var existing = board.Collaborators.FirstOrDefault(c => c.UserId == newOwnerId);
        if (existing is not null)
            board.Collaborators.Remove(existing);

        await boards.SaveChangesAsync();
        await accessCache.InvalidateBoardAsync(boardId);

        await auditor.LogAsync(adminId, AdminAction.TransferBoard, AuditTargetType.Board, boardId,
            details: new { from = previousOwner, to = newOwnerId });
        return Result.Updated;
    }

    private static Error BoardNotFound() => Error.NotFound("Board.NotFound", "Board not found");
}
