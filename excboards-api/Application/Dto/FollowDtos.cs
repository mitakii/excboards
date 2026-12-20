namespace Application.Dto;

public class FollowStatsDto
{
    public int FollowerCount { get; set; }
    public int FollowingCount { get; set; }
    public bool? IsFollowing { get; set; }
}

public class FollowUserDto
{
    public Guid UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string ProfilePictureUrl { get; set; } = string.Empty;
    public DateTime FollowedAt { get; set; }
}
