// SignalR load test for CanvasHub. Each NBomber scenario copy is one seeded room member:
// logs in, connects, JoinRoom, then loops drawing bursts (BroadcastElements every 40 ms) with
// idle gaps and a debounced scene save after each burst.
//
//   ROOMS=10 MEMBERS=4 DURATION=120 dotnet run -c Release --project loadtest/nbomber
//
// Steps in the NBomber report:
//   connect      login + negotiate + WebSocket + JoinRoom (once per member)
//   broadcast    one BroadcastElements invoke (server-side permission check + group send)
//   save_scene   debounced multipart PUT of the full scene
// Fan-out latency (send -> every other member's ElementsUpdated) is printed at the end and
// written to reports/fanout-latency.md.
using System.Collections.Concurrent;
using System.Net;
using Excboards.LoadTest;
using NBomber.Contracts;
using NBomber.Contracts.Stats;
using NBomber.CSharp;

var config = Config.FromEnvironment();
var stepped = config.RoomSteps.Length > 0;
var roomsWanted = stepped ? config.RoomSteps.Max() : config.Rooms;
var roomsCsv = Path.Combine(config.SeedDir, "seed-rooms.csv");
if (!File.Exists(roomsCsv))
{
    Console.Error.WriteLine($"{roomsCsv} not found: run loadtest/seed/seed.sql first (or set SEED_DIR).");
    return 1;
}

// seed-rooms.csv: board_id,members (;-separated, owner first)
var rooms = File.ReadLines(roomsCsv).Skip(1)
    .Where(l => l.Length > 0)
    .Select(l => l.Split(','))
    .Select(c => (BoardId: Guid.Parse(c[0]), Members: c[1].Split(';')))
    .Take(roomsWanted)
    .ToList();
if (rooms.Count < roomsWanted)
    Console.WriteLine($"Only {rooms.Count} rooms in the seed; using all of them.");

var copies = rooms.Count * config.MembersPerRoom;
var stepStats = new RoomStepStats(config.RoomSteps.Select(r => Math.Min(r, rooms.Count)).ToArray(), config.MembersPerRoom);
var fanout = new LatencyRecorder();
var members = new ConcurrentDictionary<int, Lazy<Task<RoomMember>>>();

var received = Metric.CreateCounter("elements_updated_received", "msgs");
var reconnects = Metric.CreateCounter("hub_reconnects", "count");
var hubErrors = Metric.CreateCounter("hub_errors", "count");

Console.WriteLine(stepped
    ? $"Room steps {string.Join(",", config.RoomSteps)} x {config.MembersPerRoom} members, " +
      $"{RoomStepStats.RampSeconds} s ramp + {RoomStepStats.StepSeconds - RoomStepStats.RampSeconds} s hold each, against {config.BaseUrl}"
    : $"{rooms.Count} rooms x {config.MembersPerRoom} members = {copies} connections " +
      $"against {config.BaseUrl} for {config.Duration}");

var scenario = Scenario.Create("rooms", async context =>
    {
        var ct = context.ScenarioCancellationToken;
        var instance = context.ScenarioInfo.InstanceNumber;
        var room = rooms[instance / config.MembersPerRoom];
        var username = room.Members[instance % config.MembersPerRoom];

        // first iteration of this copy: log in and connect (measured as its own step)
        var lazy = members.GetOrAdd(instance, _ => new Lazy<Task<RoomMember>>(async () =>
        {
            var m = new RoomMember(config, room.BoardId, username);
            await m.LoginAsync(ct);
            await m.ConnectAsync(ts => { fanout.RecordSince(ts); stepStats.Fanout(ts); },
                () => received.Add(1), () => reconnects.Add(1), ct);
            return m;
        }));

        RoomMember member;
        if (!lazy.IsValueCreated || !lazy.Value.IsCompleted)
        {
            var connect = await Step.Run("connect", context, async () =>
            {
                try
                {
                    await lazy.Value;
                    return Response.Ok();
                }
                catch (Exception e)
                {
                    members.TryRemove(instance, out _); // retry on the next iteration
                    return Response.Fail(message: e.Message);
                }
            });
            if (connect.IsError)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                return Response.Fail(message: "connect failed");
            }
        }
        member = await lazy.Value;

        // drawing burst
        var ticks = Random.Shared.Next(config.BurstTicksMin, config.BurstTicksMax + 1);
        for (var i = 0; i < ticks && !ct.IsCancellationRequested; i++)
        {
            await Step.Run("broadcast", context, async () =>
            {
                var started = LatencyRecorder.Now();
                try
                {
                    var count = await member.BroadcastAsync(ct);
                    stepStats.Broadcast(started, ok: true);
                    return Response.Ok(sizeBytes: count * 600);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    stepStats.Broadcast(started, ok: false);
                    hubErrors.Add(1);
                    return Response.Fail(message: e.GetType().Name);
                }
            });
            await Task.Delay(config.BroadcastIntervalMs, ct);
        }

        // 3 s debounce after the last change, then save
        await Task.Delay(TimeSpan.FromSeconds(3), ct);
        if (config.SaveScene)
        {
            await Step.Run("save_scene", context, async () =>
            {
                var started = LatencyRecorder.Now();
                var (status, bytes) = await member.SaveSceneAsync(ct);
                stepStats.Save(started, status == HttpStatusCode.OK);
                return status == HttpStatusCode.OK
                    ? Response.Ok(sizeBytes: bytes)
                    : Response.Fail(statusCode: ((int)status).ToString(), message: $"save {(int)status}");
            });
        }

        var idle = config.IdleMinSeconds + Random.Shared.NextDouble() * (config.IdleMaxSeconds - config.IdleMinSeconds);
        await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, idle - 3)), ct);
        return Response.Ok();
    })
    .WithoutWarmUp()
    .WithInit(ctx =>
    {
        ctx.RegisterMetric(received);
        ctx.RegisterMetric(reconnects);
        ctx.RegisterMetric(hubErrors);
        stepStats.Start();
        return Task.CompletedTask;
    })
    .WithClean(async _ =>
    {
        foreach (var lazy in members.Values)
        {
            if (!lazy.IsValueCreated) continue;
            try { await (await lazy.Value).DisposeAsync(); } catch { /* best effort */ }
        }
    })
    .WithLoadSimulations(stepped
        ? config.RoomSteps.SelectMany(r => new[]
          {
              Simulation.RampingConstant(copies: Math.Min(r, rooms.Count) * config.MembersPerRoom,
                  during: TimeSpan.FromSeconds(RoomStepStats.RampSeconds)),
              Simulation.KeepConstant(copies: Math.Min(r, rooms.Count) * config.MembersPerRoom,
                  during: TimeSpan.FromSeconds(RoomStepStats.StepSeconds - RoomStepStats.RampSeconds)),
          }).ToArray()
        : [Simulation.KeepConstant(copies: copies, during: config.Duration)]);

NBomberRunner
    .RegisterScenarios(scenario)
    .WithReportFolder("reports")
    .WithReportFormats(ReportFormat.Html, ReportFormat.Md)
    .Run();

var summary = fanout.Summary();
Console.WriteLine();
Console.WriteLine(summary);
Directory.CreateDirectory("reports");
await File.WriteAllTextAsync(Path.Combine("reports", "fanout-latency.md"), "```\n" + summary + "```\n");
if (stepped)
{
    var table = stepStats.Table();
    Console.WriteLine(table);
    await File.WriteAllTextAsync(Path.Combine("reports", "steps.md"), "```\n" + table + "```\n");
}
return 0;
