using Application.Boards;
using Application.Interfaces;
using Application.Storage;
using Domain.Dto;
using Domain.Interfaces;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Tests.Fakes;
using Xunit;

namespace Tests.Boards;

public class LatestFeedCacheTests
{
    private readonly FakeBoardRepository _boards = new();
    private readonly BoardService _service;

    public LatestFeedCacheTests()
    {
        var cache = new ServiceCollection().AddHybridCache().Services
            .BuildServiceProvider().GetRequiredService<HybridCache>();
        _service = new BoardService(_boards, new FakeFileRepository(), Unused<IPermissionService>.Instance,
            new FakeBoardAccessCache(), Unused<ITagRepository>.Instance, new UploadLimitsOptions(),
            new FakeAdminAuditor(), cache);
    }

    [Fact]
    public async Task Anonymous_first_page_is_served_from_cache()
    {
        var first = await _service.GetLatestBoardsAsync(null, null, 10);
        var second = await _service.GetLatestBoardsAsync(null, null, 10);

        Assert.Single(_boards.LatestCalls);
        Assert.Equal(first.Value.Data[0].Id, second.Value.Data[0].Id);
        Assert.Equal(1, second.Value.Total);
    }

    [Fact]
    public async Task Each_page_size_is_cached_separately()
    {
        await _service.GetLatestBoardsAsync(null, null, 10);
        await _service.GetLatestBoardsAsync(null, null, 20);
        await _service.GetLatestBoardsAsync(null, null, 20);

        Assert.Equal([10, 20], _boards.LatestCalls.Select(c => c.PageSize));
    }

    [Fact]
    public async Task Logged_in_viewers_always_hit_the_repository()
    {
        var user = Guid.NewGuid();
        var cursor = new TimeCursor(DateTime.UtcNow, Guid.NewGuid());

        await _service.GetLatestBoardsAsync(user, null, 10);
        await _service.GetLatestBoardsAsync(user, null, 10);
        await _service.GetLatestBoardsAsync(user, cursor, 10);
        await _service.GetLatestBoardsAsync(user, cursor, 10);

        Assert.Equal(4, _boards.LatestCalls.Count);
    }

    [Fact]
    public async Task Anonymous_cursor_pages_are_cached_per_cursor()
    {
        var page2 = new TimeCursor(DateTime.UtcNow, Guid.NewGuid());
        var page3 = new TimeCursor(DateTime.UtcNow.AddMinutes(-1), Guid.NewGuid());

        await _service.GetLatestBoardsAsync(null, page2, 10);
        await _service.GetLatestBoardsAsync(null, page2, 10);
        await _service.GetLatestBoardsAsync(null, page3, 10);

        Assert.Equal(2, _boards.LatestCalls.Count);
    }
}
