using Microsoft.AspNetCore.Identity;

namespace Infrastructure.Identity;

public class User : IdentityUser<Guid>
{
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string ProfilePictureUrl { get; set; } = string.Empty;

    // Ban is active while IsBanned && (BannedUntil is null || BannedUntil > now); see UserBanFilters
    public bool IsBanned { get; set; } = false;
    public DateTime? BannedAt { get; set; }
    public DateTime? BannedUntil { get; set; }
    public string? BanReason { get; set; }
    public Guid? BannedById { get; set; }

    public bool IsActivelyBanned(DateTime now) =>
        IsBanned && (BannedUntil is null || BannedUntil > now);
}
