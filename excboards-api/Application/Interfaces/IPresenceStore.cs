using Application.Dto;

namespace Application.Interfaces;

public interface IPresenceStore
{
    Task AddAsync(Guid boardId, string connectionId, PresenceUser? user);
    Task RemoveAsync(Guid boardId, string connectionId);
    Task TouchAsync(Guid boardId, string connectionId);
    Task<PresenceSnapshot> GetAsync(Guid boardId);
}
