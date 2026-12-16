using Domain.Enums;
using Infrastructure.Identity;
using Infrastructure.Security;
using Xunit;

namespace Tests.Admin;

public class BanRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, null, true)]      // permanent
    [InlineData(true, 60, true)]        // temporary, still running
    [InlineData(true, -60, false)]      // temporary, lapsed
    public void ActiveBan_MatchesBetweenEntityAndQueryFilter(bool isBanned, int? untilOffsetMinutes, bool expected)
    {
        var user = new User
        {
            IsBanned = isBanned,
            BannedUntil = untilOffsetMinutes is { } m ? Now.AddMinutes(m) : null,
        };

        Assert.Equal(expected, user.IsActivelyBanned(Now));
        Assert.Equal(expected, UserBanFilters.IsActivelyBanned(Now).Compile()(user));
    }

    [Fact]
    public void BoardAccess_BannedOwner_HidesBoardFromEveryone()
    {
        var owner = Guid.NewGuid();
        var collaborator = Guid.NewGuid();
        var access = new BoardAccess(owner, IsPublished: true,
            new Dictionary<Guid, PermissionLevel> { [collaborator] = PermissionLevel.Admin },
            OwnerBanned: true);

        Assert.False(access.CanView(null));
        Assert.False(access.CanView(owner));
        Assert.False(access.CanView(collaborator));
        Assert.False(access.CanEdit(collaborator));
        Assert.False(access.IsAdmin(collaborator));
    }

    [Fact]
    public void BoardAccess_NotBanned_KeepsExistingRules()
    {
        var owner = Guid.NewGuid();
        var access = new BoardAccess(owner, IsPublished: false, []);

        Assert.False(access.CanView(null));
        Assert.True(access.CanView(owner));
        Assert.True(access.CanEdit(owner));
    }
}
