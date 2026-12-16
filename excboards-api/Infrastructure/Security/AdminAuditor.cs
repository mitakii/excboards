using System.Text.Json;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Interfaces;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Security;

public class AdminAuditor(IAdminAuditRepository repository, HybridCache cache, ILogger<AdminAuditor> logger)
    : IAdminAuditor
{
    public async Task LogAsync(Guid adminId, AdminAction action, AuditTargetType targetType, Guid targetId,
        string? reason = null, object? details = null)
    {
        try
        {
            await repository.AddAsync(new AdminAuditLog
            {
                Id = Guid.NewGuid(),
                AdminId = adminId,
                Action = action,
                TargetType = targetType,
                TargetId = targetId,
                Reason = reason,
                Details = details is null ? null : JsonSerializer.Serialize(details),
                CreatedAt = DateTime.UtcNow,
            });
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to write admin audit entry {Action} by {AdminId} on {TargetId}",
                action, adminId, targetId);
        }
    }

    public async Task LogThrottledAsync(Guid adminId, AdminAction action, AuditTargetType targetType,
        Guid targetId, TimeSpan window)
    {
        var key = $"audit:{action}:{adminId}:{targetId}";
        var created = false;
        await cache.GetOrCreateAsync(key, ct =>
            {
                created = true;
                return ValueTask.FromResult(true);
            },
            new HybridCacheEntryOptions { Expiration = window, LocalCacheExpiration = window });

        if (created)
            await LogAsync(adminId, action, targetType, targetId);
    }
}
