namespace excboards_api.Extensions;

public static class ExpiredSessionMiddleware
{
    public static IApplicationBuilder UseExpiredSessionChallenge(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            if (context.User.Identity?.IsAuthenticated != true
                && context.Request.Cookies.ContainsKey(AuthCookieNames.Session)
                && !HttpMethods.IsOptions(context.Request.Method)
                && path.StartsWithSegments("/api")
                && !path.StartsWithSegments("/api/auth"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            await next();
        });
}
