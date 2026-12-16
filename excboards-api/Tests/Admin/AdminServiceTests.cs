using Application.Admin;
using Domain.Entities;
using Domain.Enums;
using ErrorOr;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Tests.Fakes;
using Xunit;

namespace Tests.Admin;

public class AdminServiceTests
{
    private readonly Guid _admin = Guid.NewGuid();
    private readonly FakeAdminUserStore _users = new();
    private readonly FakeAdminAuditor _auditor = new();
    private readonly FakeTokenService _tokens = new();
    private readonly FakeUserAccessService _access = new();
    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public AdminServiceTests()
    {
        _users.Users.Add(_admin);
        _users.Admins.Add(_admin);
    }

    private AdminService Service() => new(_users, new AdminBoardRepository(_db),
        new AdminAuditRepository(_db), _auditor, _access, new FakeBoardAccessCache(), _tokens);

    [Fact]
    public async Task Ban_Self_IsRejected()
    {
        var result = await Service().BanAsync(_admin, _admin, "spam", null);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
    }

    [Fact]
    public async Task Ban_AnotherAdmin_IsRejected()
    {
        var other = Guid.NewGuid();
        _users.Users.Add(other);
        _users.Admins.Add(other);

        var result = await Service().BanAsync(_admin, other, "spam", null);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
        Assert.Empty(_users.Bans);
    }

    [Fact]
    public async Task Ban_RequiresReason_AndFutureExpiry()
    {
        var target = Guid.NewGuid();
        _users.Users.Add(target);

        Assert.True((await Service().BanAsync(_admin, target, "  ", null)).IsError);
        Assert.True((await Service().BanAsync(_admin, target, "spam", DateTime.UtcNow.AddMinutes(-1))).IsError);
        Assert.Empty(_users.Bans);
    }

    [Fact]
    public async Task Ban_RevokesSessions_InvalidatesCache_AndAudits()
    {
        var target = Guid.NewGuid();
        _users.Users.Add(target);

        var result = await Service().BanAsync(_admin, target, "spam", DateTime.UtcNow.AddDays(1));

        Assert.False(result.IsError);
        Assert.True(_users.Bans.ContainsKey(target));
        Assert.Contains(target, _tokens.Revoked);
        Assert.Contains(target, _access.Invalidated);
        Assert.Contains(_auditor.Entries, e => e.Action == AdminAction.BanUser && e.TargetId == target);
    }

    [Fact]
    public async Task RevokeAdmin_Self_IsRejected()
    {
        var result = await Service().RevokeAdminAsync(_admin, _admin);
        Assert.True(result.IsError);
        Assert.Contains(_admin, _users.Admins);
    }

    [Fact]
    public async Task RevokeAdmin_LastAdmin_IsRejected()
    {
        // the only admin is someone else; acting user lost the role meanwhile
        var other = Guid.NewGuid();
        _users.Users.Add(other);
        _users.Admins.Clear();
        _users.Admins.Add(other);

        var result = await Service().RevokeAdminAsync(_admin, other);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
        Assert.Contains(other, _users.Admins);
    }
}

public class AdminBoardServiceTests
{
    private readonly Guid _admin = Guid.NewGuid();
    private readonly FakeAdminUserStore _users = new();
    private readonly FakeAdminAuditor _auditor = new();
    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private AdminBoardService Service() =>
        new(new AdminBoardRepository(_db), _users, _auditor, new FakeBoardAccessCache());

    private async Task<UserBoard> AddBoard(Guid owner, string name, DateTime? deletedAt = null)
    {
        var board = new UserBoard
        {
            Id = Guid.NewGuid(), UserId = owner, Name = name, NormalizedName = name.ToLower(),
            Description = "", Created = DateTime.UtcNow, Updated = DateTime.UtcNow, DeletedAt = deletedAt,
        };
        _db.UserBoards.Add(board);
        await _db.SaveChangesAsync();
        return board;
    }

    [Fact]
    public async Task Transfer_RejectsNameConflict_IncludingSoftDeletedBoards()
    {
        var from = Guid.NewGuid();
        var to = Guid.NewGuid();
        _users.Users.Add(to);
        var board = await AddBoard(from, "Plan");
        await AddBoard(to, "plan", deletedAt: DateTime.UtcNow); // unique index still covers it

        var result = await Service().TransferAsync(_admin, board.Id, to);

        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
        Assert.Equal(from, (await _db.UserBoards.FindAsync(board.Id))!.UserId);
    }

    [Fact]
    public async Task Transfer_MovesOwnership_AndDropsNewOwnersCollaboratorRow()
    {
        var from = Guid.NewGuid();
        var to = Guid.NewGuid();
        _users.Users.Add(to);
        var board = await AddBoard(from, "Plan");
        _db.BoardCollaborators.Add(new BoardCollaborator
        {
            Id = Guid.NewGuid(), BoardId = board.Id, UserId = to, Permission = PermissionLevel.Editor,
            CreatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var result = await Service().TransferAsync(_admin, board.Id, to);

        Assert.False(result.IsError);
        Assert.Equal(to, (await _db.UserBoards.FindAsync(board.Id))!.UserId);
        Assert.False(await _db.BoardCollaborators.AnyAsync(c => c.BoardId == board.Id && c.UserId == to));
        Assert.Contains(_auditor.Entries, e => e.Action == AdminAction.TransferBoard);
    }

    [Fact]
    public async Task Restore_PurgedBoard_IsNotFound()
    {
        var result = await Service().RestoreAsync(_admin, Guid.NewGuid());
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task DeleteThenRestore_RoundTrips()
    {
        var board = await AddBoard(Guid.NewGuid(), "Plan");

        Assert.False((await Service().DeleteAsync(_admin, board.Id, "spam")).IsError);
        Assert.False(await _db.UserBoards.AnyAsync(b => b.Id == board.Id)); // hidden by query filter

        Assert.False((await Service().RestoreAsync(_admin, board.Id)).IsError);
        Assert.True(await _db.UserBoards.AnyAsync(b => b.Id == board.Id));
    }
}
