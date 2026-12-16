using Application.Dto;
using Domain.Dto;

namespace Application.Interfaces;

// User/role persistence for the admin panel (Identity lives in Infrastructure).
public interface IAdminUserStore
{
    Task<CursorPage<AdminUserDto>> SearchAsync(string? query, AdminUserFilter filter, PageCursor? cursor, int pageSize);
    Task<AdminUserDetailDto?> GetDetailAsync(Guid userId);
    Task<bool> ExistsAsync(Guid userId);
    Task SetBanAsync(Guid userId, DateTime? until, string reason, Guid adminId);
    Task ClearBanAsync(Guid userId);
    Task<bool> IsInAdminRoleAsync(Guid userId);
    Task AddToAdminRoleAsync(Guid userId);
    Task RemoveFromAdminRoleAsync(Guid userId);
    Task<int> CountAdminsAsync();
    Task<AdminStatsDto> GetStatsAsync();
}
