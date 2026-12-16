using Domain.Dto;
using Domain.Entities;
using Domain.Enums;
using Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories;

public class AdminAuditRepository(AppDbContext context) : IAdminAuditRepository
{
    public async Task AddAsync(AdminAuditLog entry)
    {
        context.AdminAuditLogs.Add(entry);
        await context.SaveChangesAsync();
    }

    public async Task<CursorPage<AdminAuditEntryDto>> GetPagedAsync(
        AdminAuditQuery query, TimeCursor? cursor, int pageSize)
    {
        var q = context.AdminAuditLogs.AsNoTracking();

        if (query.Action is { } action) q = q.Where(a => a.Action == action);
        if (query.AdminId is { } adminId) q = q.Where(a => a.AdminId == adminId);
        if (query.TargetId is { } targetId) q = q.Where(a => a.TargetId == targetId);

        int? total = cursor is null ? await q.CountAsync() : null;

        if (cursor is { } c)
            q = q.Where(a => EF.Functions.LessThan(
                ValueTuple.Create(a.CreatedAt, a.Id), ValueTuple.Create(c.At, c.Id)));

        var rows = await q
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Take(pageSize + 1)
            .Select(a => new AdminAuditEntryDto
            {
                Id = a.Id,
                AdminId = a.AdminId,
                AdminUsername = context.Users.Where(u => u.Id == a.AdminId)
                    .Select(u => u.UserName).FirstOrDefault() ?? "",
                Action = a.Action,
                TargetType = a.TargetType,
                TargetId = a.TargetId,
                TargetName = a.TargetType == AuditTargetType.User
                    ? context.Users.Where(u => u.Id == a.TargetId).Select(u => u.UserName).FirstOrDefault()
                    : context.UserBoards.IgnoreQueryFilters().Where(b => b.Id == a.TargetId)
                        .Select(b => b.Name).FirstOrDefault(),
                Reason = a.Reason,
                Details = a.Details,
                CreatedAt = a.CreatedAt,
            })
            .ToListAsync();

        return CursorPaging.Build(rows, pageSize, total, a => new TimeCursor(a.CreatedAt, a.Id).ToString());
    }
}
