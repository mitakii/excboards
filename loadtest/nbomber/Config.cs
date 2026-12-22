namespace Excboards.LoadTest;

/// <summary>All settings come from environment variables, with defaults for a small run.</summary>
public sealed record Config
{
    public string BaseUrl { get; init; } = "https://api.lt.home.arpa";
    public string SeedDir { get; init; } = "";
    public int Rooms { get; init; } = 10;
    public int MembersPerRoom { get; init; } = 4;
    public TimeSpan Duration { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Stepped run instead of ROOMS/DURATION: rooms per step, each a 30 s ramp + 90 s hold (the
    /// same steps as loadtest/k6/lib/steps.js). Empty = constant ROOMS for DURATION.
    /// </summary>
    public int[] RoomSteps { get; init; } = [];

    /// <summary>Broadcasts per drawing burst (one every BroadcastIntervalMs, like useCanvasHub.ts).</summary>
    public int BurstTicksMin { get; init; } = 10;
    public int BurstTicksMax { get; init; } = 40;
    public int BroadcastIntervalMs { get; init; } = 40;

    /// <summary>Pause between bursts (seconds); includes the 3 s save debounce.</summary>
    public double IdleMinSeconds { get; init; } = 3;
    public double IdleMaxSeconds { get; init; } = 10;

    /// <summary>PUT the scene after each burst (debounced save, like BoardCanvas.tsx).</summary>
    public bool SaveScene { get; init; } = true;

    /// <summary>Accept the self-signed Traefik default certificate.</summary>
    public bool Insecure { get; init; } = true;

    public string Password { get; init; } = "LoadTest123";

    public static Config FromEnvironment()
    {
        string? Env(string name) => Environment.GetEnvironmentVariable(name);
        int Int(string name, int fallback) => int.TryParse(Env(name), out var v) ? v : fallback;
        double Dbl(string name, double fallback) =>
            double.TryParse(Env(name), System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
        bool Bool(string name, bool fallback) => bool.TryParse(Env(name), out var v) ? v : fallback;

        var d = new Config();
        return d with
        {
            BaseUrl = (Env("BASE_URL") ?? d.BaseUrl).TrimEnd('/'),
            SeedDir = Env("SEED_DIR") ?? FindSeedDir(),
            Rooms = Int("ROOMS", d.Rooms),
            MembersPerRoom = Math.Clamp(Int("MEMBERS", d.MembersPerRoom), 1, 4),
            Duration = TimeSpan.FromSeconds(Int("DURATION", (int)d.Duration.TotalSeconds)),
            RoomSteps = (Env("ROOM_STEPS") ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(int.Parse).Where(n => n > 0).ToArray(),
            BurstTicksMin = Int("BURST_TICKS_MIN", d.BurstTicksMin),
            BurstTicksMax = Int("BURST_TICKS_MAX", d.BurstTicksMax),
            BroadcastIntervalMs = Int("BROADCAST_INTERVAL_MS", d.BroadcastIntervalMs),
            IdleMinSeconds = Dbl("IDLE_MIN", d.IdleMinSeconds),
            IdleMaxSeconds = Dbl("IDLE_MAX", d.IdleMaxSeconds),
            SaveScene = Bool("SAVE", d.SaveScene),
            Insecure = Bool("INSECURE", d.Insecure),
            Password = Env("PASSWORD") ?? d.Password,
        };
    }

    // Works from the repo root (dotnet run --project loadtest/nbomber) or from loadtest/nbomber
    private static string FindSeedDir()
    {
        foreach (var dir in new[] { "loadtest/seed", "../seed", "../../seed" })
            if (File.Exists(Path.Combine(dir, "seed-rooms.csv")))
                return dir;
        return "loadtest/seed";
    }
}
