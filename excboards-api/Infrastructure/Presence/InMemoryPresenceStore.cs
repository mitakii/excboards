using System.Collections.Concurrent;
using Application.Dto;
using Application.Interfaces;

namespace Infrastructure.Presence;

public class InMemoryPresenceStore : IPresenceStore
{
    private record Entry(PresenceUser? User);

    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, Entry>> _boards = new();

    public Task AddAsync(Guid boardId, string connectionId, PresenceUser? user)
    {
        _boards.GetOrAdd(boardId, _ => new())[connectionId] = new Entry(user);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(Guid boardId, string connectionId)
    {
        if (_boards.TryGetValue(boardId, out var board))
        {
            board.TryRemove(connectionId, out _);
            if (board.IsEmpty) _boards.TryRemove(KeyValuePair.Create(boardId, board));
        }
        return Task.CompletedTask;
    }

    public Task TouchAsync(Guid boardId, string connectionId) => Task.CompletedTask;

    public Task<PresenceSnapshot> GetAsync(Guid boardId)
    {
        if (!_boards.TryGetValue(boardId, out var board))
            return Task.FromResult(new PresenceSnapshot([], 0));

        var entries = board.ToArray();
        var users = entries
            .Where(e => e.Value.User is not null)
            .Select(e => new PresenceEntry(e.Key, e.Value.User!))
            .ToList();
        return Task.FromResult(new PresenceSnapshot(users, entries.Length - users.Count));
    }
}
