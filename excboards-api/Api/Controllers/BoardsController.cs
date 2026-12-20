using Application.Boards;
using Application.Dto;
using Application.Storage;
using Domain.Dto;
using excboards_api.Contracts;
using excboards_api.Contracts.Boards;
using excboards_api.Contracts.Search;
using excboards_api.Extensions;
using excboards_api.Hubs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;

namespace excboards_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class BoardsController
    (BoardService boardService, BoardCollaboratorService boardCollaboratorService, IHubContext<CanvasHub> hubContext, 
        ILogger<BoardsController> logger, UploadLimitsOptions uploadLimits) : ControllerBase
{
    private const int MaxPageSize = 50;

    [Authorize]
    [HttpPost]
    [RequestSizeLimit(SceneRequestLimits.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = SceneRequestLimits.MaxRequestBytes)]
    public async Task<IActionResult> Create([FromForm] CreateBoardRequest request)
    {
        var sizeCheck = UploadValidator.ValidateScene(request.Scene.Length, uploadLimits);
        if (sizeCheck.IsError)
            return sizeCheck.ToProblem(this);

        await using var stream = request.Scene.OpenReadStream();
        
        var result = await boardService
            .CreateAsync(User.GetUserId(), request.Name, request.Description ?? string.Empty, request.Tags ,stream);
        if (result.IsError)
            return result.ToProblem(this);

        return Created($"/api/boards/{result.Value}", result.Value);
    }
    
    [Authorize]
    [HttpPatch("publish/{boardId:guid}")]
    public async Task<IActionResult> PublishBoard(Guid boardId)
    {
        var result = await boardService.PublishBoardAsync(User.GetUserId(), boardId);
        if (result.IsError)
            return result.ToProblem(this);
        
        return Ok();
    }
    
    [Authorize]
    [HttpPatch("{boardId:guid}/realtime")]
    public async Task<IActionResult> SetRealtime(Guid boardId, [FromBody] SetRealtimeRequest request)
    {
        var result = await boardService.SetRealtimeAsync(User.GetUserId(), boardId, request.Enabled);
        if (result.IsError)
            return result.ToProblem(this);

        // open clients refetch the board and connect/disconnect per the new gate
        try
        {
            await hubContext.Clients.Group(boardId.ToString())
                .SendAsync("RealtimeChanged", request.Enabled);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Realtime toggled but notify failed for board {boardId}", boardId);
        }

        return Ok();
    }

    [Authorize]
    [HttpPatch("{boardId:guid}")]
    public async Task<IActionResult> UpdateBoard(Guid boardId, [FromBody] BoardUpdateRequest request)
    {
        var dto = new UserBoardUpdateDto()
        {
            Description = request.Description,
            Name = request.Name,
            Tags = request.Tags
        };
        
        var result = await boardService.UpdateBoardAsync(User.GetUserId(), boardId, dto);
        if(result.IsError)
            return result.ToProblem(this);
        
        return Ok();
    }
    
    [Authorize]
    [HttpDelete("{boardId:guid}")]
    public async Task<IActionResult> Delete(Guid boardId)
    {
        var result = await boardService.DeleteAsync(User.GetUserId(), boardId);
        if (result.IsError)
            return result.ToProblem(this);
        
        return Ok();
    }

    [AllowAnonymous]
    [HttpGet("u/{userId:guid}")]
    public async Task<IActionResult> GetUserBoards(Guid userId, [FromQuery] CursorRequest request)
    {
        if (!PageCursor.TryParseTime(request.Cursor, out var cursor))
            return this.InvalidCursor();
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var result = await boardService
            .GetUserBoards(userId, User.TryGetUserId(), cursor, pageSize);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value.ToResponse());
    }

    [AllowAnonymous]
    [HttpGet("u/{userId:guid}/contributed")]
    public async Task<IActionResult> GetContributedBoards(Guid userId, [FromQuery] CursorRequest request)
    {
        if (!PageCursor.TryParseTime(request.Cursor, out var cursor))
            return this.InvalidCursor();
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var result = await boardService
            .GetContributedBoardsAsync(userId, User.TryGetUserId(), cursor, pageSize);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value.ToResponse());
    }

    [AllowAnonymous]
    [HttpGet("u/{userId:guid}/liked")]
    public async Task<IActionResult> GetLikedBoards(Guid userId, [FromQuery] CursorRequest request)
    {
        if (!PageCursor.TryParseTime(request.Cursor, out var cursor))
            return this.InvalidCursor();
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var result = await boardService
            .GetLikedBoardsAsync(userId, User.TryGetUserId(), cursor, pageSize);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value.ToResponse());
    }

    [AllowAnonymous]
    [HttpGet("u/{userId:guid}/stats")]
    public async Task<IActionResult> GetUserStats(Guid userId)
    {
        var result = await boardService.GetUserStatsAsync(userId);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value);
    }

    [Authorize]
    [HttpGet("following")]
    public async Task<IActionResult> GetFollowingFeed([FromQuery] CursorRequest request)
    {
        if (!PageCursor.TryParseTime(request.Cursor, out var cursor))
            return this.InvalidCursor();
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var result = await boardService.GetFollowingFeedAsync(User.GetUserId(), cursor, pageSize);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value.ToResponse());
    }

    [AllowAnonymous]
    [HttpGet("latest")]
    public async Task<IActionResult> GetLatestBoards([FromQuery] CursorRequest request)
    {
        if (!PageCursor.TryParseTime(request.Cursor, out var cursor))
            return this.InvalidCursor();
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var result = await boardService
            .GetLatestBoardsAsync(User.TryGetUserId(), cursor, pageSize);
        if(result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value.ToResponse());
    }
    
    [AllowAnonymous]
    [HttpGet("{boardId:guid}")]
    public async Task<IActionResult> GetById(Guid boardId)
    {
        var result = await boardService.GetByIdAsync(User.TryGetUserId(), boardId);
        if (result.IsError)
            return result.ToProblem(this);
        
        return Ok(result.Value);
    }

    [AllowAnonymous]
    [HttpGet("{boardId:guid}/scene")]
    public async Task<IActionResult> GetScene(Guid boardId)
    {
        var result = await boardService.GetSceneAsync(User.TryGetUserId(), boardId);
        if (result.IsError)
            return result.ToProblem(this);

        return File(result.Value, "application/json");
    }
    
    [Authorize]
    [HttpPut("{boardId:guid}/scene")]
    [HttpPost("{boardId:guid}/scene")]
    [EnableRateLimiting(RateLimitPolicies.SceneSave)]
    [RequestSizeLimit(SceneRequestLimits.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = SceneRequestLimits.MaxRequestBytes)]
    public async Task<IActionResult> SaveScene(Guid boardId, [FromForm] SaveSceneRequest request)
    {
        var sizeCheck = UploadValidator.ValidateScene(request.Scene.Length, uploadLimits);
        if (sizeCheck.IsError)
            return sizeCheck.ToProblem(this);

        await using var stream = request.Scene.OpenReadStream();

        var result = await boardService.SaveSceneAsync(User.GetUserId(), boardId, request.SceneHash, stream);
        if (result.IsError)
            return result.ToProblem(this);

        if (result.Value is { } hash)
        {
            try
            {
                await hubContext.Clients.Group(boardId.ToString())
                    .SendAsync("SceneSaved", hash, request.Kind.ToString());
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Scene saved but notify failed for board {boardId}", boardId);
            }
        }
        
        return Ok();
    }
    
    [AllowAnonymous]
    [HttpPost("{boardId:guid}/downloadUrls")]
    public async Task<IActionResult> GetFilePresignedUrls(Guid boardId, [FromBody] BoardPresignedUrlsRequest request)
    {
        if(request.FileIds is null or {Count: 0})
            return BadRequest();
        
        var result = await boardService
            .GetDownloadPresignedUrls(User.TryGetUserId(), boardId, request.FileIds);
        if(result.IsError)
            return result.ToProblem(this);
        
        return Ok(result.Value);
    }
    
    [AllowAnonymous]
    [HttpGet("{boardId:guid}/downloadUrl/{fileId}")]
    public async Task<IActionResult> GetFilePresignedUrl(Guid boardId, string fileId)
    {
        var result = await boardService
            .GetDownloadPresignedUrl(User.TryGetUserId(), boardId, fileId);
        if(result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value);
    }
    
    [Authorize]
    [HttpPost("{boardId:guid}/uploadUrl")]
    [EnableRateLimiting(RateLimitPolicies.UploadUrl)]
    public async Task<IActionResult> GetUploadUrl(Guid boardId, [FromBody] UploadUrlRequest request)
    {
        var result = await boardService.GetUploadPresignedUrl(
            User.GetUserId(), boardId, request.FileId, request.Size, request.MimeType);
        if (result.IsError)
            return result.ToProblem(this);
        
        return Ok(result.Value);
    }

    [Authorize]
    [HttpPost("{boardId:guid}/collaborators")]
    public async Task<IActionResult> AddCollaborator(Guid boardId, [FromBody] AddCollaboratorRequest request)
    {
        var result = await boardCollaboratorService
            .AddAsync(User.GetUserId(), boardId, request.UserId, request.Permission);
        if (result.IsError)
            return result.ToProblem(this);

        return Created();
    }

    [Authorize]
    [HttpPut("{boardId:guid}/collaborators/{userId:guid}")]
    public async Task<IActionResult> UpdateCollaborator
        (Guid boardId, Guid userId, [FromBody] UpdateCollaboratorRequest request)
    {
        var result = await boardCollaboratorService
            .UpdateAsync(User.GetUserId(), boardId, userId, request.Permission);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok();
    }

    [Authorize]
    [HttpDelete("{boardId:guid}/collaborators/{userId:guid}")]
    public async Task<IActionResult> RemoveCollaborator(Guid boardId, Guid userId)
    {
        var result = await boardCollaboratorService
            .RemoveAsync(User.GetUserId(), boardId, userId);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok();
    }
    
    [AllowAnonymous]
    [HttpGet("{boardId:guid}/collaborators")]
    public async Task<IActionResult> GetBoardCollaborators(Guid boardId)
    {
        var result = await boardCollaboratorService.GetAllBoardCollaborators(boardId, User.TryGetUserId());
        
        if(result.IsError)
            return result.ToProblem(this);
        
        return Ok(result.Value);
    }
}
