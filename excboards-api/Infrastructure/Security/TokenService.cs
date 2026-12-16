using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Application.Auth;
using Application.Interfaces;
using Infrastructure.Identity;
using Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Infrastructure.Security;

public class TokenService : ITokenService
{
    public const string SessionIdClaim = "session_id";
    
    private static readonly TimeSpan RotationGracePeriod = TimeSpan.FromSeconds(30);

    private readonly JwtOptions _options;
    private readonly SymmetricSecurityKey _signingKey;
    private readonly AppDbContext _db;
    private readonly UserManager<User> _userManager;

    public TokenService(IOptions<JwtOptions> options, AppDbContext db, UserManager<User> userManager)
    {
        _options = options.Value;
        _signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        _db = db;
        _userManager = userManager;
    }

    public async Task<TokenPair> IssueSessionAsync(Guid userId, string userName, string email,
        IEnumerable<string>? roles = null)
    {
        var sessionId = Guid.NewGuid();
        var access = GenerateAccessToken(userId, userName, email, sessionId, roles);
        var refresh = await AddRefreshTokenAsync(userId, sessionId);
        return new TokenPair(access, refresh);
    }

    private string GenerateAccessToken(Guid userId, string userName, string email, Guid sessionId,
        IEnumerable<string>? roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Sid, userId.ToString()),
            new(SessionIdClaim, sessionId.ToString()),
            new(ClaimTypes.Name, userName),
            new(ClaimTypes.Email, email),
        };
        if (roles is not null)
            claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var handler = new JwtSecurityTokenHandler();
        var token = handler.CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(_options.AccessTokenMinutes),
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.HmacSha512Signature),
        });
        return handler.WriteToken(token);
    }

    private async Task<string> AddRefreshTokenAsync(Guid userId, Guid sessionId)
    {
        var raw = Guid.NewGuid().ToString("N");
        _db.RefreshTokens.Add(new RefreshToken
        {
            TokenHash = TokenHasher.Hash(raw),
            UserId = userId,
            SessionId = sessionId,
            Expires = DateTime.UtcNow.AddDays(_options.RefreshTokenDays),
        });
        await _db.SaveChangesAsync();
        return raw;
    }

    public async Task<RefreshOutcome> RefreshTokensAsync(string rawRefreshToken)
    {
        var hash = TokenHasher.Hash(rawRefreshToken);
        var existing = await _db.RefreshTokens.Include(t => t.User)
            .SingleOrDefaultAsync(t => t.TokenHash == hash);

        if (existing is null)
            return RefreshOutcome.Fail(RefreshTokenFailure.NotFound);

        if (existing.IsUsed)
        {
            if (existing.UsedAt is { } usedAt && DateTime.UtcNow - usedAt < RotationGracePeriod)
                return RefreshOutcome.Fail(RefreshTokenFailure.JustRotated);
            
            await _db.RefreshTokens
                .Where(t => t.UserId == existing.UserId && t.SessionId == existing.SessionId)
                .ExecuteDeleteAsync();
            return RefreshOutcome.Fail(RefreshTokenFailure.Reused);
        }

        if (existing.IsExpired)
        {
            _db.RefreshTokens.Remove(existing);
            await _db.SaveChangesAsync();
            return RefreshOutcome.Fail(RefreshTokenFailure.Expired);
        }

        if (existing.User.IsActivelyBanned(DateTime.UtcNow))
        {
            await RevokeRefreshTokensForUserAsync(existing.UserId);
            return RefreshOutcome.Fail(RefreshTokenFailure.Banned);
        }

        existing.IsUsed = true;
        existing.UsedAt = DateTime.UtcNow;

        var sessionId = existing.SessionId == Guid.Empty ? Guid.NewGuid() : existing.SessionId;
        var newRaw = await AddRefreshTokenAsync(existing.UserId, sessionId);

        var roles = await _userManager.GetRolesAsync(existing.User);
        var newAccess = GenerateAccessToken(
            existing.UserId, existing.User.UserName!, existing.User.Email!, sessionId, roles);

        return RefreshOutcome.Ok(new TokenPair(newAccess, newRaw));
    }

    public async Task RevokeSessionAsync(Guid userId, Guid sessionId) =>
        await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.SessionId == sessionId)
            .ExecuteDeleteAsync();

    public async Task RevokeRefreshTokensForUserAsync(Guid userId) =>
        await _db.RefreshTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync();
}
