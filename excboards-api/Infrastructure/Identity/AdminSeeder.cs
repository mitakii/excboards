using Application.Auth;
using Application.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Identity;

// Ensures the Admin role exists and adds Admin:SeedUsernames to it. Idempotent, runs on API startup.
public class AdminSeeder(IServiceScopeFactory scopeFactory, IOptions<AdminOptions> options, ILogger<AdminSeeder> logger)
    : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SeedAsync();
        }
        catch (Exception e)
        {
            // never block startup on seeding (e.g. DB briefly unavailable); next restart retries
            logger.LogError(e, "Admin seeding failed");
        }
    }

    private async Task SeedAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var access = scope.ServiceProvider.GetRequiredService<IUserAccessService>();

        if (!await roleManager.RoleExistsAsync(Roles.Admin))
            await roleManager.CreateAsync(new IdentityRole<Guid>(Roles.Admin));

        foreach (var username in options.Value.SeedUsernames.Where(n => !string.IsNullOrWhiteSpace(n)))
        {
            var user = await userManager.FindByNameAsync(username.Trim());
            if (user is null)
            {
                logger.LogWarning("Admin seed user {Username} not found", username);
                continue;
            }

            if (await userManager.IsInRoleAsync(user, Roles.Admin))
                continue;

            await userManager.AddToRoleAsync(user, Roles.Admin);
            await access.InvalidateAsync(user.Id);
            logger.LogInformation("Granted Admin role to seed user {Username}", user.UserName);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
