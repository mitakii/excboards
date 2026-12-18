using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using RedisRateLimiting;
using StackExchange.Redis;

namespace excboards_api.Extensions;

public static class RateLimitPolicies
{
    public const string SceneSave = "scene-save";
    public const string UploadUrl = "upload-url";
    public const string Login = "login";
    public const string Register = "register";
}

/// <summary>Permits per user (or per IP when anonymous) per one-minute window. Config section "RateLimits".</summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimits";

    public int SceneSave { get; set; } = 60;
    public int UploadUrl { get; set; } = 30;
    public int Login { get; set; } = 20;
    public int Register { get; set; } = 20;
}

public static class RateLimitingExtensions
{
    // In-memory, per API replica. Fine at a single replica; needs a shared store if scaled out.
    public static IServiceCollection AddExcboardsRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RateLimitOptions>(configuration.GetSection(RateLimitOptions.SectionName));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();
                return ValueTask.CompletedTask;
            };
            
            options.AddPolicy(RateLimitPolicies.SceneSave, context =>
                PerUserFixedWindow(context, Limits(context).SceneSave, RateLimitPolicies.SceneSave));
            options.AddPolicy(RateLimitPolicies.UploadUrl, context =>
                PerUserFixedWindow(context, Limits(context).UploadUrl, RateLimitPolicies.UploadUrl));
            options.AddPolicy(RateLimitPolicies.Login, context =>
                PerUserFixedWindow(context, Limits(context).Login, RateLimitPolicies.Login));
            options.AddPolicy(RateLimitPolicies.Register, context =>
                PerUserFixedWindow(context, Limits(context).Register, RateLimitPolicies.Register));
        });
        return services;
    }

    private static RateLimitOptions Limits(HttpContext context) =>
        context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;

    private static RateLimitPartition<string> PerUserFixedWindow(HttpContext context, int permitLimit, string policy)
    {
        var key = $"{policy}:{context.User.TryGetUserId()?.ToString()               
                          ?? context.Connection.RemoteIpAddress?.ToString() 
                          ?? "anonymous"}";

        var mux = context.RequestServices.GetService<IConnectionMultiplexer>();
        if (mux is null)
        {
            return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
        }

        return RedisRateLimitPartition.GetFixedWindowRateLimiter(key, _ => new RedisFixedWindowRateLimiterOptions()
        {
            ConnectionMultiplexerFactory = () => mux,
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
        });
    }
}
