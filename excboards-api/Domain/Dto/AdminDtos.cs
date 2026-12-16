using System.Text.Json.Serialization;
using Domain.Enums;

namespace Domain.Dto;

public enum AdminBoardFilter
{
    All,
    Published,
    Private,
    Deleted,
    BannedOwner,
}

public enum AdminUserFilter
{
    All,
    Banned,
    Admins,
}

public class AdminBoardDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid OwnerId { get; set; }
    public string OwnerUsername { get; set; } = string.Empty;
    public bool OwnerBanned { get; set; }
    public bool IsPublished { get; set; }
    public DateTime Created { get; set; }
    public DateTime Updated { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int CollaboratorCount { get; set; }
    public int LikesCount { get; set; }
}

public class AdminAuditEntryDto
{
    public Guid Id { get; set; }
    public Guid AdminId { get; set; }
    public string AdminUsername { get; set; } = string.Empty;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AdminAction Action { get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AuditTargetType TargetType { get; set; }

    // username or board
    public Guid TargetId { get; set; }
    public string? TargetName { get; set; }
    public string? Reason { get; set; }
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed record AdminAuditQuery(AdminAction? Action, Guid? AdminId, Guid? TargetId);
