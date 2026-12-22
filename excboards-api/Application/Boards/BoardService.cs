using System.Net;
using Application.Dto;
using Application.Interfaces;
using Application.Storage;
using Domain.Dto;
using Domain.Entities;
using Domain.Enums;
using Domain.Exceptions;
using Domain.Interfaces;
using ErrorOr;
using Microsoft.Extensions.Caching.Hybrid;

namespace Application.Boards;

public class BoardService(IBoardRepository boardRepository, 
    IFileRepository fileRepository,
    IPermissionService permissionService,
    IBoardAccessCache accessCache,
    ITagRepository tagRepository,
    UploadLimitsOptions uploadLimits,
    IAdminAuditor auditor,
    HybridCache cache)
{
    private static readonly TimeSpan UploadUrlExpiry = TimeSpan.FromMinutes(5);
    // autosave fires every few seconds; one audit entry per admin+board per window is enough
    private static readonly TimeSpan SceneAuditWindow = TimeSpan.FromMinutes(30);
    
    private static readonly TimeSpan LatestFeedTtl = TimeSpan.FromSeconds(5);
    private static readonly HybridCacheEntryOptions LatestFeedEntryOptions = new()
    {
        Expiration = LatestFeedTtl,
        LocalCacheExpiration = LatestFeedTtl,
        Flags = HybridCacheEntryFlags.DisableDistributedCache,
    };

    public async Task<ErrorOr<Guid>> CreateAsync(Guid userId, string name, string description, List<string>? tags, Stream stream)
    {
        name = name.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return Error.Validation("Board.Name", "Board name is required.");

        if (await boardRepository.ExistsByNameAsync(userId, name))
            return Error.Conflict("Board.DuplicateName", $"You already have a board named \"{name}\".");

        var normalizedTags = NormalizeTags(tags);
        if (normalizedTags.IsError)
            return normalizedTags.Errors;

        var now = DateTime.UtcNow;

        List<Tag> boardTags = new();
        if(normalizedTags.Value.Count > 0)
            boardTags = await tagRepository.CreateTagsAsync(normalizedTags.Value);

        var board = new UserBoard
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = name,
            NormalizedName = name.ToLower(),
            Description = description,
            IsPublished = false,
            Created = now,
            Updated = now,
            Tags = boardTags
        };

        await fileRepository.UploadFileAsync(BoardFileKeys.Scene(board.Id), stream);

        try
        {
            await boardRepository.AddAsync(board);
        }
        catch (DuplicateBoardNameException)
        {
            return Error.Conflict("Board.DuplicateName", $"You already have a board named \"{name}\".");
        }

        return board.Id;
    }

    // tag search splits the query on whitespace, so a tag must be a single word (join words with - or _)
    private static ErrorOr<List<string>> NormalizeTags(List<string>? tags)
    {
        var normalized = (tags ?? [])
            .Select(t => t.Trim())
            .Where(t => t.Length > 0)
            .ToList();

        var invalid = normalized.FirstOrDefault(t => t.Any(char.IsWhiteSpace));
        if (invalid is not null)
            return Error.Validation("Board.Tags", $"Tag \"{invalid}\" must be a single word. Use - or _ to join words.");

        return normalized;
    }

    public async Task<ErrorOr<CursorPage<BoardSummaryDto>>> SearchAsync(Guid? userId, string query, TimeCursor? cursor, int pageSize)
    {
        if(string.IsNullOrWhiteSpace(query))
            return Error.Validation("Board.SearchQuery", "Search query is required.");
        
        return await boardRepository.SearchAsync(userId, query, cursor, pageSize);
    }

    public async Task<ErrorOr<CursorPage<BoardSummaryDto>>> SearchByTagsAsync(Guid? userId, List<string> tags, TimeCursor? cursor, int pageSize)
    {
        var names = tags
            .Select(t => t.Trim().TrimStart('#').Trim())
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (names.Count == 0)
            return Error.Validation("Board.TagSearch", "At least one tag is required.");

        var tagIds = await tagRepository.GetTagsIdsByNameAsync(names);
        
        if (tagIds.Count < names.Count)
            return new CursorPage<BoardSummaryDto> { Data = [] };

        return await boardRepository.SearchByTagsAsync(userId, tagIds, cursor, pageSize);
    }
    
    public async Task<ErrorOr<BoardSummaryDto>> GetByIdAsync(Guid? userId, Guid boardId)
    {
        if (!await permissionService.CanViewAsync(userId, boardId))
            return Error.NotFound("Board.NotFound", "Board not found");

        var board = await boardRepository.GetSummaryByIdAsync(boardId, userId);
        if (board == null)
            return Error.NotFound("Board.NotFound", "Board not found");

        return board;
    }

    public async Task<ErrorOr<CursorPage<BoardSummaryDto>>> GetLatestBoardsAsync(Guid? userId, TimeCursor? cursor, int pageSize)
    {
        // for anonymous users(cached same for all)
        if (userId is null)
        {
            return await cache.GetOrCreateAsync(
                $"boards:latest:anon:{pageSize}:{cursor?.ToString() ?? "first"}",
                (boardRepository, cursor, pageSize),
                static async (state, _) => await state.boardRepository.GetLatestPagedAsync(null, state.cursor, state.pageSize),
                LatestFeedEntryOptions);
        }

        return await boardRepository.GetLatestPagedAsync(userId, cursor, pageSize);
    }

    public async Task<ErrorOr<Stream>> GetSceneAsync(Guid? userId, Guid boardId)
    {
        var board = await boardRepository.GetByIdAsync(boardId);
        if (board == null)
            return Error.NotFound("Board.NotFound", "Board not found");

        if (!await permissionService.CanViewAsync(userId, boardId))
            return Error.NotFound("Board.NotFound", "Board not found");

        return await fileRepository.GetFileAsync(BoardFileKeys.Scene(boardId));
    }

    public async Task<ErrorOr<long?>> SaveSceneAsync(Guid userId, Guid boardId, long sceneHash, Stream stream)
    {
        var board = await boardRepository.GetByIdAsync(boardId);
        if(board == null)
            return Error.NotFound("Board.NotFound", "Board not found");
        
        var permission = await permissionService.SafeCheckEditPermissionAsync(userId, board.Id);
        if (permission.IsError)
            return permission.Errors;
        
        if (board.BoardHash == sceneHash)
            return (long?)null;

        await fileRepository.UploadFileAsync(BoardFileKeys.Scene(boardId), stream);

        board.BoardHash = sceneHash;
        board.Updated = DateTime.UtcNow;
        await boardRepository.UpdateAsync(board);

        if (await permissionService.IsEditViaAdminOverrideAsync(userId, boardId))
            await auditor.LogThrottledAsync(userId, AdminAction.EditBoardScene, AuditTargetType.Board,
                boardId, SceneAuditWindow);

        return board.BoardHash;
    }

    public async Task<ErrorOr<Updated>> PublishBoardAsync(Guid userId, Guid boardId)
    {
        var board = await boardRepository.GetByIdAsync(boardId);
        if (board == null)
            return Error.NotFound("Board.NotFound", "Board not found");
        
        var permission = await permissionService.SafeCheckEditPermissionAsync(userId, board.Id);
        if (permission.IsError)
            return permission.Errors;

        if (!board.IsPublished)
            board.PublishedAt = DateTime.UtcNow;
        board.IsPublished = true;

        await boardRepository.UpdateAsync(board);
        await accessCache.InvalidateBoardAsync(boardId);

        if (await permissionService.IsEditViaAdminOverrideAsync(userId, boardId))
            await auditor.LogAsync(userId, AdminAction.PublishBoard, AuditTargetType.Board, boardId);
        return Result.Updated;
    }
    
    public async Task<ErrorOr<Updated>> SetRealtimeAsync(Guid userId, Guid boardId, bool enabled)
    {
        var board = await boardRepository.GetByIdAsync(boardId);
        if (board == null)
            return Error.NotFound("Board.NotFound", "Board not found");

        var permission = await permissionService.SafeCheckEditPermissionAsync(userId, board.Id);
        if (permission.IsError)
            return permission.Errors;

        if (board.RealtimeEnabled == enabled)
            return Result.Updated;

        // not access-related, so no accessCache invalidation
        board.RealtimeEnabled = enabled;
        await boardRepository.UpdateAsync(board);

        if (await permissionService.IsEditViaAdminOverrideAsync(userId, boardId))
            await auditor.LogAsync(userId, AdminAction.EditBoardOverview, AuditTargetType.Board, boardId,
                details: new { RealtimeEnabled = enabled });
        return Result.Updated;
    }

    public async Task<ErrorOr<Updated>> UpdateBoardAsync(Guid userId, Guid boardId, UserBoardUpdateDto dto)
    {
        var board = await boardRepository.GetByIdAsync(boardId);
        if (board == null)
            return Error.NotFound("Board.NotFound", "Board not found");
        
        var permission = await permissionService.SafeCheckEditPermissionAsync(userId, board.Id);
        if (permission.IsError)
            return permission.Errors;
        
        board.Description = string.IsNullOrWhiteSpace(dto.Description) ? board.Description : dto.Description;

        var newName = string.IsNullOrWhiteSpace(dto.Name) ? board.Name : dto.Name.Trim();
        if (!string.Equals(newName, board.Name, StringComparison.Ordinal))
        {
            if (await boardRepository.ExistsByNameAsync(board.UserId, newName))
                return Error.Conflict("Board.DuplicateName", $"You already have a board named \"{newName}\".");

            board.Name = newName;
            board.NormalizedName = newName.ToLower();
        }

        var normalizedTags = NormalizeTags(dto.Tags);
        if (normalizedTags.IsError)
            return normalizedTags.Errors;

        if (normalizedTags.Value.Count > 0)
            board.Tags = await tagRepository.CreateTagsAsync(normalizedTags.Value);

        try
        {
            await boardRepository.UpdateAsync(board);
        }
        catch (DuplicateBoardNameException)
        {
            return Error.Conflict("Board.DuplicateName", $"You already have a board named \"{newName}\".");
        }

        if (await permissionService.IsEditViaAdminOverrideAsync(userId, boardId))
            await auditor.LogAsync(userId, AdminAction.EditBoardOverview, AuditTargetType.Board, boardId,
                details: new { dto.Name, dto.Description, dto.Tags });

        return Result.Updated;
    }

    public async Task<ErrorOr<Deleted>> DeleteAsync(Guid userId, Guid boardId)
    {
        var board = await boardRepository.GetByIdAsync(boardId);
        
        if(board == null)
            return Error.NotFound("Board.NotFound", "Board not found");
        
        
        if(!await permissionService.CanViewAsync(userId, boardId))
            return Error.NotFound("Board.NotFound", "Board not found");
        if (!await permissionService.IsOwnerAsync(userId, boardId))
            return Error.Forbidden("Board.Forbidden", "You do not have permission to delete this board.");

        await boardRepository.RemoveAsync(board);
        await accessCache.InvalidateBoardAsync(boardId);

        return Result.Deleted;
    }

    public async Task<ErrorOr<Updated>> AddTagsAsync(Guid userId, Guid boardId, List<Tag> tags)
    {
        var board = await boardRepository.GetByIdAsync(boardId);

        if(board == null)
            return Error.NotFound("Board.NotFound", "Board not found");
        
        var permission = await permissionService.SafeCheckEditPermissionAsync(userId, board.Id);
        if (permission.IsError)
            return permission.Errors;

        board!.Tags = tags;
        board.Updated = DateTime.UtcNow;

        await boardRepository.UpdateAsync(board);
        return Result.Updated;
    }

    public async Task<ErrorOr<Updated>> RemoveTagsAsync(Guid userId, Guid boardId, List<Tag> tagsToRemove)
    {
        var board = await boardRepository.GetByIdAsync(boardId);

        if(board == null)
            return Error.NotFound("Board.NotFound", "Board not found");
        
        var permission = await permissionService.SafeCheckEditPermissionAsync(userId, board.Id);
        if (permission.IsError)
            return permission.Errors;

        board!.Tags = board.Tags.Except(tagsToRemove).ToList();
        board.Updated = DateTime.UtcNow;

        await boardRepository.UpdateAsync(board);
        return Result.Updated;
    }

    public async Task<ErrorOr<CursorPage<BoardSummaryDto>>> GetUserBoards(Guid requestUserId, Guid? currentUserId, TimeCursor? cursor, int pageSize)
    {
        return await boardRepository
            .GetAllByUserIdPagedAsync(requestUserId, currentUserId, cursor, pageSize);
    }

    public async Task<ErrorOr<CursorPage<BoardSummaryDto>>> GetContributedBoardsAsync(Guid userId, Guid? viewerId, TimeCursor? cursor, int pageSize)
    {
        return await boardRepository.GetContributedPagedAsync(userId, viewerId, cursor, pageSize);
    }

    public async Task<ErrorOr<CursorPage<BoardSummaryDto>>> GetLikedBoardsAsync(Guid userId, Guid? viewerId, TimeCursor? cursor, int pageSize)
    {
        return await boardRepository.GetLikedPagedAsync(userId, viewerId, cursor, pageSize);
    }

    public async Task<ErrorOr<CursorPage<BoardSummaryDto>>> GetFollowingFeedAsync(Guid userId, TimeCursor? cursor, int pageSize)
    {
        return await boardRepository.GetFollowingFeedPagedAsync(userId, cursor, pageSize);
    }

    public async Task<ErrorOr<UserBoardStatsDto>> GetUserStatsAsync(Guid userId)
    {
        var stats = await boardRepository.GetUserBoardStatsAsync(userId);
        if (stats == null)
            return Error.NotFound("User.NotFound", "User not found");

        return stats;
    }

    public async Task<ErrorOr<Dictionary<string, string>>> GetDownloadPresignedUrls(Guid? userId, Guid boardId, List<string> sceneFileIds)
    {
        if(!await permissionService.CanViewAsync(userId, boardId))
            return Error.NotFound("Board.NotFound", "Board not found");

        var result = await Task.WhenAll(sceneFileIds.Select(async fId => (
                FileId: fId,
                FileUrl: await fileRepository.GetDownloadUrlAsync(
                        BoardFileKeys.File(boardId, fId), TimeSpan.FromMinutes(10)))
        ));

        return result.ToDictionary(k => k.FileId, v => v.FileUrl);
    }

    public async Task<ErrorOr<string>> GetDownloadPresignedUrl(Guid? userId, Guid boardId, string fileId)
    {
        if (!await permissionService.CanViewAsync(userId, boardId))
            return Error.NotFound("Board.NotFound", "Board not found");

        var result = await fileRepository
            .GetDownloadUrlAsync(BoardFileKeys.File(boardId, fileId), TimeSpan.FromMinutes(10));
        return result;
    }

    public async Task<ErrorOr<string>> GetUploadPresignedUrl(Guid userId, Guid boardId, string fileId, long size, string mimeType)
    {
        if (!await permissionService.CanViewAsync(userId, boardId))
            return Error.NotFound("Board.NotFound", "Board not found");
        if (!await permissionService.CanEditAsync(userId, boardId))
            return Error.Forbidden("Board.Forbidden", "User cant edit board");

        var valid = await UploadValidator.ValidateBoardFileAsync(
            fileRepository, uploadLimits, boardId, fileId, size, mimeType);
        if (valid.IsError)
            return valid.Errors;

        var result = await fileRepository
            .GetUploadUrlAsync(BoardFileKeys.File(boardId, fileId), UploadUrlExpiry, mimeType, size);
        return result;
    }
}
