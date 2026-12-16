using Domain.Enums;

namespace Application.Interfaces;

public interface IAdminAuditor
{
    Task LogAsync(Guid adminId, AdminAction action, AuditTargetType targetType, Guid targetId,
        string? reason = null, object? details = null);
    
    Task LogThrottledAsync(Guid adminId, AdminAction action, AuditTargetType targetType, Guid targetId,
        TimeSpan window);
}
