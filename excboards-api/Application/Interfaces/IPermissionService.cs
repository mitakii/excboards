using ErrorOr;

namespace Application.Interfaces;

// Site admins (IUserAccessService.IsAdmin) pass every board check; banned users fail every edit check.
public interface IPermissionService
{
    Task<bool> UserWorldBoardIsBannedAsync(Guid userId);
    Task<bool> WorldBoardExistsAsync(Guid boardId);
    Task<bool> CanEditWorldBoardAsync(Guid userId, Guid boardId);
    // userId null = anonymous viewer, published boards only
    Task<bool> CanViewAsync(Guid? userId, Guid boardId);
    Task<Dictionary<Guid, bool>?> CanViewAsync(Guid? userId, List<Guid> boardIds);
    Task<bool> CanEditAsync(Guid userId, Guid boardId);
    // strict board ownership; no site-admin override
    Task<bool> IsOwnerAsync(Guid userId, Guid boardId);
    Task<bool> IsAdminAsync(Guid userId, Guid boardId);
    Task<ErrorOr<bool>> SafeCheckEditPermissionAsync(Guid userId, Guid boardId);
    Task<bool> IsSiteAdminAsync(Guid userId);
    // true when the user may edit only because they are a site admin (used for auditing)
    Task<bool> IsEditViaAdminOverrideAsync(Guid userId, Guid boardId);
}
