namespace Application.Dto;

public record PresenceUser(Guid UserId, string Username, string AvatarUrl);

public record PresenceEntry(string ConnectionId, PresenceUser User);

public record PresenceSnapshot(List<PresenceEntry> Users, int AnonymousCount);
