using Domain.Dto;
using Domain.Enums;

namespace excboards_api.Contracts.Admin;

public class AdminUserSearchRequest : CursorRequest
{
    public string? Query { get; set; }
    public AdminUserFilter Filter { get; set; } = AdminUserFilter.All;
}

public class AdminBoardSearchRequest : CursorRequest
{
    public string? Query { get; set; }
    public Guid? OwnerId { get; set; }
    public AdminBoardFilter Filter { get; set; } = AdminBoardFilter.All;
}

public class AdminAuditRequest : CursorRequest
{
    public AdminAction? Action { get; set; }
    public Guid? AdminId { get; set; }
    public Guid? TargetId { get; set; }
}

// Until null = permanent
public record BanUserRequest(string Reason, DateTime? Until);


public record TransferBoardRequest(Guid NewOwnerId);
