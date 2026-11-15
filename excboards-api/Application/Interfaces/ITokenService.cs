using Application.Auth;

namespace Application.Interfaces;

public interface ITokenService
{
    Task<TokenPair> IssueSessionAsync(Guid userId, string userName, string email,
        IEnumerable<string>? roles = null);

    Task<RefreshOutcome> RefreshTokensAsync(string rawRefreshToken);

    Task RevokeSessionAsync(Guid userId, Guid sessionId);

    Task RevokeRefreshTokensForUserAsync(Guid userId);
}
