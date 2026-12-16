using Domain.Dto;
using Domain.Entities;

namespace Domain.Interfaces;

// Admin-only board access: ignores the soft-delete query filter and the banned-owner hiding.
public interface IAdminBoardRepository
{
    Task<CursorPage<AdminBoardDto>> SearchAsync(
        string? query, Guid? ownerId, AdminBoardFilter filter, TimeCursor? cursor, int pageSize);

    // tracked, includes soft-deleted boards and their collaborators
    Task<UserBoard?> GetIncludingDeletedAsync(Guid boardId);

    // the (UserId, NormalizedName) unique index also covers soft-deleted boards
    Task<bool> NameTakenAsync(Guid ownerId, string normalizedName, Guid excludeBoardId);

    Task<List<Guid>> GetBoardIdsByOwnerAsync(Guid ownerId);

    Task SaveChangesAsync();
}
