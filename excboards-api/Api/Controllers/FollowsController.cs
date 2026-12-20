using Application.Follows;
using Domain.Dto;
using excboards_api.Contracts;
using excboards_api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace excboards_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class FollowsController(FollowService followService) : ControllerBase
{
    private const int MaxPageSize = 50;
    
    [HttpPut("{userId:guid}")]
    public async Task<IActionResult> Follow(Guid userId)
    {
        var result = await followService.FollowAsync(User.GetUserId(), userId);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value);
    }

    [HttpDelete("{userId:guid}")]
    public async Task<IActionResult> Unfollow(Guid userId)
    {
        var result = await followService.UnfollowAsync(User.GetUserId(), userId);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value);
    }

    [AllowAnonymous]
    [HttpGet("{userId:guid}")]
    public async Task<IActionResult> GetStats(Guid userId)
    {
        var result = await followService.GetStatsAsync(userId, User.TryGetUserId());
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value);
    }

    [AllowAnonymous]
    [HttpGet("{userId:guid}/followers")]
    public async Task<IActionResult> GetFollowers(Guid userId, [FromQuery] CursorRequest request)
    {
        if (!PageCursor.TryParseTime(request.Cursor, out var cursor))
            return this.InvalidCursor();
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var result = await followService.GetFollowersAsync(userId, cursor, pageSize);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value.ToResponse());
    }

    [AllowAnonymous]
    [HttpGet("{userId:guid}/following")]
    public async Task<IActionResult> GetFollowing(Guid userId, [FromQuery] CursorRequest request)
    {
        if (!PageCursor.TryParseTime(request.Cursor, out var cursor))
            return this.InvalidCursor();
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var result = await followService.GetFollowingAsync(userId, cursor, pageSize);
        if (result.IsError)
            return result.ToProblem(this);

        return Ok(result.Value.ToResponse());
    }
}
