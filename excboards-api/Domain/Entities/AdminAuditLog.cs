using Domain.Enums;

namespace Domain.Entities;

public class AdminAuditLog
{
    public Guid Id { get; set; }
    public Guid AdminId { get; set; }
    public AdminAction Action { get; set; }
    public AuditTargetType TargetType { get; set; }
    public Guid TargetId { get; set; }
    public string? Reason { get; set; }
    // free-form JSON, e.g. {"from":"...","to":"..."} for a transfer
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; }
}
