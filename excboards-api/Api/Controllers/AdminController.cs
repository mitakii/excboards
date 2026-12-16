using Application.Admin;
using Application.Auth;
using Application.Boards;
using Domain.Dto;
using excboards_api.Contracts.Admin;
using excboards_api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace excboards_api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Policy = Policies.SiteAdmin)]
public class AdminController(
    AdminService adminService,
    AdminBoardService adminBoardService,
    BoardCollaboratorService collaboratorService) : ControllerBase
{
    private const int MaxPageSize = 100;

    private static int PageSize(int requested) => Math.Clamp(requested, 1, MaxPageSize);

    [HttpGet("stats")]
    public async Task<IActionResult> Stats() => Ok(await adminService.GetStatsAsync());

    [HttpGet("users")]
    public async Task<IActionResult> Users([FromQuery] AdminUserSearchRequest request)
    {
        if (!PageCursor.TryParse(request.Cursor, out var cursor))
            return this.InvalidCursor();

        var page = await adminService.SearchUsersAsync(request.Query, request.Filter, cursor, PageSize(request.PageSize));
        return Ok(page.ToResponse());
    }

    [HttpGet("users/{userId:guid}")]
    public async Task<IActionResult> GetUser(Guid userId)
    {
        var result = await adminService.GetUserAsync(userId);
        return result.IsError ? result.ToProblem(this) : Ok(result.Value);
    }

    [HttpPost("users/{userId:guid}/ban")]
    public async Task<IActionResult> Ban(Guid userId, [FromBody] BanUserRequest request)
    {
        var result = await adminService.BanAsync(User.GetUserId(), userId, request.Reason, request.Until);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpPost("users/{userId:guid}/unban")]
    public async Task<IActionResult> Unban(Guid userId)
    {
        var result = await adminService.UnbanAsync(User.GetUserId(), userId);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpPost("users/{userId:guid}/logout")]
    public async Task<IActionResult> ForceLogout(Guid userId)
    {
        var result = await adminService.ForceLogoutAsync(User.GetUserId(), userId);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpPost("users/{userId:guid}/admin")]
    public async Task<IActionResult> GrantAdmin(Guid userId)
    {
        var result = await adminService.GrantAdminAsync(User.GetUserId(), userId);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpDelete("users/{userId:guid}/admin")]
    public async Task<IActionResult> RevokeAdmin(Guid userId)
    {
        var result = await adminService.RevokeAdminAsync(User.GetUserId(), userId);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpGet("boards")]
    public async Task<IActionResult> Boards([FromQuery] AdminBoardSearchRequest request)
    {
        if (!PageCursor.TryParseTime(request.Cursor, out var cursor))
            return this.InvalidCursor();

        var page = await adminBoardService.SearchAsync(
            request.Query, request.OwnerId, request.Filter, cursor, PageSize(request.PageSize));
        return Ok(page.ToResponse());
    }

    [HttpPatch("boards/{boardId:guid}/publish")]
    public async Task<IActionResult> Publish(Guid boardId)
    {
        var result = await adminBoardService.SetPublishedAsync(User.GetUserId(), boardId, true);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpPatch("boards/{boardId:guid}/unpublish")]
    public async Task<IActionResult> Unpublish(Guid boardId)
    {
        var result = await adminBoardService.SetPublishedAsync(User.GetUserId(), boardId, false);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpDelete("boards/{boardId:guid}")]
    public async Task<IActionResult> DeleteBoard(Guid boardId, [FromQuery] string? reason)
    {
        var result = await adminBoardService.DeleteAsync(User.GetUserId(), boardId, reason);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpPost("boards/{boardId:guid}/restore")]
    public async Task<IActionResult> RestoreBoard(Guid boardId)
    {
        var result = await adminBoardService.RestoreAsync(User.GetUserId(), boardId);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpPost("boards/{boardId:guid}/transfer")]
    public async Task<IActionResult> TransferBoard(Guid boardId, [FromBody] TransferBoardRequest request)
    {
        var result = await adminBoardService.TransferAsync(User.GetUserId(), boardId, request.NewOwnerId);
        return result.IsError ? result.ToProblem(this) : Ok();
    }
    
    [HttpDelete("boards/{boardId:guid}/collaborators/{userId:guid}")]
    public async Task<IActionResult> RemoveCollaborator(Guid boardId, Guid userId)
    {
        var result = await collaboratorService.RemoveAsync(User.GetUserId(), boardId, userId);
        return result.IsError ? result.ToProblem(this) : Ok();
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit([FromQuery] AdminAuditRequest request)
    {
        if (!PageCursor.TryParseTime(request.Cursor, out var cursor))
            return this.InvalidCursor();

        var page = await adminService.GetAuditAsync(
            new AdminAuditQuery(request.Action, request.AdminId, request.TargetId), cursor, PageSize(request.PageSize));
        return Ok(page.ToResponse());
    }
}
