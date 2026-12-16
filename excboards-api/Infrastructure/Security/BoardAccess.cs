using Domain.Enums;

namespace Infrastructure.Security;

// Cached snapshot of who can access a user board. Board-level rules only; the site-admin
// override and banned-user checks are layered on top in CachedPermissionService.
public sealed record BoardAccess(
    Guid OwnerId,
    bool IsPublished,
    Dictionary<Guid, PermissionLevel> Collaborators,
    bool OwnerBanned = false)
{
    public bool IsOwner(Guid userId) => OwnerId == userId;

    // a banned owner's boards are hidden from everyone, collaborators included
    public bool CanView(Guid? userId) =>
        !OwnerBanned &&
        (IsPublished || userId is { } id && (IsOwner(id) || Collaborators.ContainsKey(id)));

    public bool CanEdit(Guid userId) =>
        !OwnerBanned &&
        (IsOwner(userId)
         || Collaborators.GetValueOrDefault(userId) is PermissionLevel.Editor or PermissionLevel.Admin);

    public bool IsAdmin(Guid userId) =>
        !OwnerBanned &&
        (IsOwner(userId) || Collaborators.GetValueOrDefault(userId) is PermissionLevel.Admin);
}
