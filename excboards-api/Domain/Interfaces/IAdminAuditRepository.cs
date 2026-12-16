using Domain.Dto;
using Domain.Entities;

namespace Domain.Interfaces;

public interface IAdminAuditRepository
{
    Task AddAsync(AdminAuditLog entry);
    Task<CursorPage<AdminAuditEntryDto>> GetPagedAsync(AdminAuditQuery query, TimeCursor? cursor, int pageSize);
}
