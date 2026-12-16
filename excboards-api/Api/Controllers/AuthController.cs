using System.Security.Claims;
using Application.Auth;
using Application.Interfaces;
using ErrorOr;
using excboards_api.Attributes;
using excboards_api.Contracts.Auth;
using excboards_api.Extensions;
using Infrastructure.Identity;
using Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace excboards_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(
    UserManager<User> userManager,
    IAuthService authService,
    ITokenService tokenService,
    IOptions<JwtOptions> jwtOptions,
    ICloudinaryService cloudinaryService,
    IUserAccessService userAccess) : ControllerBase
{
    private readonly JwtOptions _jwtOptions = jwtOptions.Value;

    [AllowAnonymous]
    [HttpPost("register")]
    [ValidateImage(Required = false)]
    [EnableRateLimiting(RateLimitPolicies.Register)]
    public async Task<IActionResult> Register([FromForm] RegisterRequest request)
    {
        var user = new User { UserName = request.Username, Email = request.Email };
        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            ErrorOr<Success> errorResult = result.Errors.Select(e => Error.Validation(e.Code, e.Description)).ToList();
            return errorResult.ToProblem(this);
        }

        if (request.Picture is { Length: > 0 })
        {
            var pfpResult = await cloudinaryService.AddPhotoAsync(request.Picture);
            user.ProfilePictureUrl = pfpResult.Value;
            await userManager.UpdateAsync(user);
        }

        return Created();
    }
    
    [AllowAnonymous]
    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var result = await authService.LoginAsync(request.Username, request.Password);
        if (result.IsError) return result.ToProblem(this);

        var login = result.Value;
        Response.SetAuthCookies(login.Tokens.AccessToken, login.Tokens.RefreshToken, _jwtOptions);
        return Ok(new LoginResponse( login.UserId, login.UserName, login.Email));
    }

    [AllowAnonymous]
    [HttpPost("google")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> GoogleLogin(GoogleLoginRequest request)
    {
        var result = await authService.LoginWithGoogleAsync(request.IdToken);
        if(result.IsError) return result.ToProblem(this);

        if (result.Value.Login is not { } login)
            return Ok(new GoogleLoginResponse(true, result.Value.Suggested));

        Response.SetAuthCookies(login.Tokens.AccessToken, login.Tokens.RefreshToken, _jwtOptions);
        return Ok(new GoogleLoginResponse(false, User: new LoginResponse(login.UserId, login.UserName, login.Email)));
    }

    [AllowAnonymous]
    [HttpPost("google/register")]
    [EnableRateLimiting(RateLimitPolicies.Register)]
    public async Task<IActionResult> GoogleRegister(GoogleRegisterRequest request)
    {
        var result = await authService.RegisterWithGoogleAsync(request.IdToken, request.Username);
        if (result.IsError) 
            return result.ToProblem(this);
        
        var register = result.Value;
        Response.SetAuthCookies(register.Tokens.AccessToken, register.Tokens.RefreshToken, _jwtOptions);
        return Ok(new LoginResponse(register.UserId, register.UserName, register.Email));
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        if (!Request.Cookies.TryGetValue(AuthCookieNames.RefreshToken, out var raw) || string.IsNullOrEmpty(raw))
        {
            Response.ClearAuthCookies(_jwtOptions);
            return Unauthorized();
        }

        var outcome = await tokenService.RefreshTokensAsync(raw);

        if (outcome.Failure == RefreshTokenFailure.JustRotated)
            return Conflict();
        
        if (!outcome.Succeeded)
        {
            Response.ClearAuthCookies(_jwtOptions);
            return Unauthorized();
        }

        Response.SetAuthCookies(outcome.Tokens!.AccessToken, outcome.Tokens.RefreshToken, _jwtOptions);
        return Ok();
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (Guid.TryParse(User.FindFirstValue(TokenService.SessionIdClaim), out var sessionId))
            await tokenService.RevokeSessionAsync(User.GetUserId(), sessionId);
        else
            await tokenService.RevokeRefreshTokensForUserAsync(User.GetUserId());
        Response.ClearAuthCookies(_jwtOptions);
        return Ok();
    }

    [Authorize]
    [HttpGet("status")]
    public async Task<IActionResult> Status()
    {
        var access = await userAccess.GetAsync(User.GetUserId());
        return Ok(new
        {
            userId = User.FindFirstValue(ClaimTypes.Sid),
            userName = User.FindFirstValue(ClaimTypes.Name),
            email = User.FindFirstValue(ClaimTypes.Email),
            isAdmin = access.IsAdmin,
        });
    }
}
