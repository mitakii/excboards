using System.Text.Json;
using Application.Dto;
using Application.Interfaces;
using excboards_api.Contracts.Presence;
using excboards_api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace excboards_api.Hubs;

public class CanvasHub(
    IPermissionService permissionService,
    IPresenceStore presenceStore,
    IUserService userService) : Hub
{
    private static readonly TimeSpan EditCheckTtl = TimeSpan.FromSeconds(5);
    private const string JoinedBoardsKey = "joinedBoards";
    private const string ListedInPresenceKey = "listedInPresence";
    private const int MaxSelectedElementIds = 200;
    private static readonly HashSet<string> PointerTools = ["pointer", "laser"];
    private static readonly HashSet<string> PointerButtons = ["up", "down"];

    private record EditCheck(bool CanEdit, DateTime LastCheck);
    
    public async Task<PresenceSnapshot> JoinRoom(Guid boardId)
    {
        // anonymous connections may join published boards to watch live edits;
        // BroadcastElements stays [Authorize] + edit-checked, so they can't send any
        var userId = Context.User?.TryGetUserId();
        if (!await permissionService.WorldBoardExistsAsync(boardId)
            && !await permissionService.CanViewAsync(userId, boardId))
            throw new HubException("Not authorized to join this board.");

        await Groups.AddToGroupAsync(Context.ConnectionId, boardId.ToString());
        JoinedBoards().Add(boardId);

        PresenceUser? user = null;
        if (userId is { } id)
        {
            var dto = await userService.GetUserByIdAsync(id);
            if (!dto.IsError)
                user = new PresenceUser(id, dto.Value.Username, dto.Value.ProfilePictureUrl);
        }

        Context.Items[ListedInPresenceKey] = user is not null;
        await presenceStore.AddAsync(boardId, Context.ConnectionId, user);
        var snapshot = await presenceStore.GetAsync(boardId);

        var others = Clients.OthersInGroup(boardId.ToString());
        if (user is not null)
            await others.SendAsync("UserJoined", Context.ConnectionId, user);
        else
            await others.SendAsync("ViewerCountChanged", snapshot.AnonymousCount);

        // the caller doesn't need itself in the roster
        return snapshot with { Users = snapshot.Users.Where(u => u.ConnectionId != Context.ConnectionId).ToList() };
    }

    public async Task LeaveRoom(Guid boardId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, boardId.ToString());
        if (JoinedBoards().Remove(boardId))
            await RemovePresenceAsync(boardId);
    }

    public Task Heartbeat(Guid boardId) =>
        JoinedBoards().Contains(boardId)
            ? presenceStore.TouchAsync(boardId, Context.ConnectionId)
            : Task.CompletedTask;

    [Authorize]
    public async Task UpdatePointer(Guid boardId, PointerPayload pointer)
    {
        // Membership was permission-checked in JoinRoom; this in-memory check only
        // stops sends into rooms this connection never joined. Pointers are ephemeral.
        if (!JoinedBoards().Contains(boardId))
            throw new HubException("Not in this board's room.");
        if (!PointerTools.Contains(pointer.Tool) || !PointerButtons.Contains(pointer.Button))
            throw new HubException("Invalid pointer payload.");

        var sanitized = pointer with
        {
            SelectedElementIds = pointer.SelectedElementIds?.Take(MaxSelectedElementIds).ToList() ?? [],
        };
        await Clients.OthersInGroup(boardId.ToString())
            .SendAsync("PointerUpdated", Context.ConnectionId, sanitized);
    }

    [Authorize]
    public async Task BroadcastElements(Guid boardId, List<JsonElement> elements)
    {
        var userId = Context.User!.GetUserId();
        if (!await CanEditCachedAsync(userId, boardId))
            throw new HubException("Not authorized to edit this board.");

        await Clients.OthersInGroup(boardId.ToString()).SendAsync("ElementsUpdated", elements);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        foreach (var boardId in JoinedBoards().ToList())
            await RemovePresenceAsync(boardId);
        JoinedBoards().Clear();

        await base.OnDisconnectedAsync(exception);
    }

    private async Task RemovePresenceAsync(Guid boardId)
    {
        await presenceStore.RemoveAsync(boardId, Context.ConnectionId);

        var others = Clients.OthersInGroup(boardId.ToString());
        if (Context.Items.TryGetValue(ListedInPresenceKey, out var listed) && listed is true)
        {
            await others.SendAsync("UserLeft", Context.ConnectionId);
        }
        else
        {
            var snapshot = await presenceStore.GetAsync(boardId);
            await others.SendAsync("ViewerCountChanged", snapshot.AnonymousCount);
        }
    }
    
    private HashSet<Guid> JoinedBoards()
    {
        if (Context.Items.TryGetValue(JoinedBoardsKey, out var value) && value is HashSet<Guid> boards)
            return boards;

        var created = new HashSet<Guid>();
        Context.Items[JoinedBoardsKey] = created;
        return created;
    }
    
    private async Task<bool> CanEditCachedAsync(Guid userId, Guid boardId)
    {
        var key = $"canEdit:{boardId}";
        var now = DateTime.UtcNow;
        
        if(Context.Items.TryGetValue(key, out var item) 
           && item is EditCheck check 
           && now - check.LastCheck < EditCheckTtl)
            return check.CanEdit;

        var canEdit = await permissionService.CanEditAsync(userId, boardId)
                      || await permissionService.CanEditWorldBoardAsync(userId, boardId);
        Context.Items[key] = new EditCheck(canEdit, now);
        return canEdit;
    }
}
