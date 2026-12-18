using excboards_api.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Tests.RateLimiting;

public class RateLimitOptionsTests
{
    private static RateLimitOptions Resolve(Dictionary<string, string?> values)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddExcboardsRateLimiting(config);
        return services.BuildServiceProvider().GetRequiredService<IOptions<RateLimitOptions>>().Value;
    }

    [Fact]
    public void Defaults_MatchPreviousHardcodedLimits()
    {
        var limits = Resolve(new());

        Assert.Equal(60, limits.SceneSave);
        Assert.Equal(30, limits.UploadUrl);
        Assert.Equal(20, limits.Login);
        Assert.Equal(20, limits.Register);
    }

    [Fact]
    public void Section_OverridesOnlyTheKeysItSets()
    {
        // what the loadtest overlay sets via RateLimits__Login / RateLimits__Register
        var limits = Resolve(new()
        {
            ["RateLimits:Login"] = "100000",
            ["RateLimits:Register"] = "100000",
        });

        Assert.Equal(100000, limits.Login);
        Assert.Equal(100000, limits.Register);
        Assert.Equal(60, limits.SceneSave);
        Assert.Equal(30, limits.UploadUrl);
    }
}
