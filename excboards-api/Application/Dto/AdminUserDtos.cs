namespace Application.Dto;

public class AdminUserDto
{
    public Guid UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string ProfilePictureUrl { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public bool IsAdmin { get; set; }
    // true only while the ban is active (a lapsed temporary ban reads false)
    public bool IsBanned { get; set; }
    public DateTime? BannedAt { get; set; }
    public DateTime? BannedUntil { get; set; }
    public string? BanReason { get; set; }
    public int BoardCount { get; set; }
}

public class AdminUserDetailDto : AdminUserDto
{
    public Guid? BannedById { get; set; }
    public int ActiveSessions { get; set; }
}

public class AdminStatsDto
{
    public int TotalUsers { get; set; }
    public int BannedUsers { get; set; }
    public int Admins { get; set; }
    public int NewUsers7d { get; set; }
    public int NewUsers30d { get; set; }
    public int TotalBoards { get; set; }
    public int PublishedBoards { get; set; }
    public int DeletedBoardsPendingPurge { get; set; }
    public int NewBoards7d { get; set; }
    public int NewBoards30d { get; set; }
    public int ActiveSessions { get; set; }
}
