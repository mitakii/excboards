using System.Text.Json;
using Application.Dto;
using Application.Interfaces;
using StackExchange.Redis;

namespace Infrastructure.Presence;

public class RedisPresenceStore(IConnectionMultiplexer mux) : IPresenceStore
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan KeyTtl = TimeSpan.FromHours(1);

    private static RedisKey SeenKey(Guid boardId) => $"excboards:presence:{boardId}:seen";
    private static RedisKey InfoKey(Guid boardId) => $"excboards:presence:{boardId}:info";
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public async Task AddAsync(Guid boardId, string connectionId, PresenceUser? user)
    {
        var db = mux.GetDatabase();
        var tx = db.CreateTransaction();
        _ = tx.SortedSetAddAsync(SeenKey(boardId), connectionId, Now);
        _ = tx.HashSetAsync(InfoKey(boardId), connectionId,
            user is null ? "" : JsonSerializer.Serialize(user));
        _ = tx.KeyExpireAsync(SeenKey(boardId), KeyTtl);
        _ = tx.KeyExpireAsync(InfoKey(boardId), KeyTtl);
        await tx.ExecuteAsync();
    }

    public async Task RemoveAsync(Guid boardId, string connectionId)
    {
        var db = mux.GetDatabase();
        var tx = db.CreateTransaction();
        _ = tx.SortedSetRemoveAsync(SeenKey(boardId), connectionId);
        _ = tx.HashDeleteAsync(InfoKey(boardId), connectionId);
        await tx.ExecuteAsync();
    }

    public async Task TouchAsync(Guid boardId, string connectionId)
    {
        var db = mux.GetDatabase();
        var tx = db.CreateTransaction();
        _ = tx.SortedSetAddAsync(SeenKey(boardId), connectionId, Now, SortedSetWhen.Exists);
        _ = tx.KeyExpireAsync(SeenKey(boardId), KeyTtl);
        _ = tx.KeyExpireAsync(InfoKey(boardId), KeyTtl);
        await tx.ExecuteAsync();
    }

    public async Task<PresenceSnapshot> GetAsync(Guid boardId)
    {
        var db = mux.GetDatabase();
        await db.SortedSetRemoveRangeByScoreAsync(SeenKey(boardId),
            double.NegativeInfinity, Now - StaleAfter.TotalSeconds, Exclude.Stop);

        var live = (await db.SortedSetRangeByRankAsync(SeenKey(boardId)))
            .Select(v => v.ToString()).ToHashSet();
        var info = await db.HashGetAllAsync(InfoKey(boardId));

        var users = new List<PresenceEntry>();
        var anonymous = 0;
        var stale = new List<RedisValue>();
        foreach (var entry in info)
        {
            var connectionId = entry.Name.ToString();
            if (!live.Contains(connectionId))
            {
                stale.Add(entry.Name);
                continue;
            }

            if (entry.Value.IsNullOrEmpty)
            {
                anonymous++;
                continue;
            }

            var user = JsonSerializer.Deserialize<PresenceUser>(entry.Value.ToString());
            if (user is not null) users.Add(new PresenceEntry(connectionId, user));
        }

        if (stale.Count > 0)
            await db.HashDeleteAsync(InfoKey(boardId), stale.ToArray());

        return new PresenceSnapshot(users, anonymous);
    }
}
