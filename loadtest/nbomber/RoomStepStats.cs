using System.Diagnostics;
using System.Text;

namespace Excboards.LoadTest;

/// <summary>
/// Per-step numbers for a stepped run (ROOM_STEPS). NBomber's report covers the whole run, so
/// broadcasts, saves and fan-out are also counted here per step, from the hold part only (after the
/// 30 s ramp plus 20 s settling), the same window loadtest/k6/analyze.py uses.
/// </summary>
public sealed class RoomStepStats(int[] steps, int membersPerRoom)
{
    public const int RampSeconds = 30;
    public const int StepSeconds = 120;
    private const int SettleSeconds = 20;

    private readonly Step[] _steps = steps.Select(_ => new Step()).ToArray();
    private long _start;

    public TimeSpan Duration => TimeSpan.FromSeconds(steps.Length * StepSeconds);

    public void Start() => Interlocked.CompareExchange(ref _start, Stopwatch.GetTimestamp(), 0);

    private Step? Current()
    {
        var start = Interlocked.Read(ref _start);
        if (start == 0) return null;
        var elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
        var i = (int)(elapsed / StepSeconds);
        if (i >= _steps.Length || elapsed - i * StepSeconds < RampSeconds + SettleSeconds) return null;
        return _steps[i];
    }

    public void Fanout(long sentAt) => Current()?.Fanout.RecordSince(sentAt);

    public void Broadcast(long startedAt, bool ok)
    {
        if (Current() is not { } s) return;
        Interlocked.Increment(ref s.Broadcasts);
        if (!ok) Interlocked.Increment(ref s.BroadcastFails);
        s.BroadcastLatency.RecordSince(startedAt);
    }

    public void Save(long startedAt, bool ok)
    {
        if (Current() is not { } s) return;
        Interlocked.Increment(ref s.Saves);
        if (!ok) Interlocked.Increment(ref s.SaveFails);
        s.SaveLatency.RecordSince(startedAt);
    }

    public string Table()
    {
        var hold = StepSeconds - RampSeconds - SettleSeconds;
        var sb = new StringBuilder();
        sb.AppendLine($"Per step (hold window, {hold} s each)");
        sb.AppendLine($"{"rooms",6} {"conns",6} {"bcast/s",8} {"bc fail",8} {"bc p95",8} {"saves/s",8} {"sv fail",8} " +
                      $"{"save p95",9} {"fan p50",8} {"fan p95",8} {"fan p99",8}");
        for (var i = 0; i < _steps.Length; i++)
        {
            var s = _steps[i];
            sb.AppendLine($"{steps[i],6} {steps[i] * membersPerRoom,6} {s.Broadcasts / (double)hold,8:F0} {s.BroadcastFails,8} " +
                          $"{s.BroadcastLatency.Percentile(95),6:F1}ms {s.Saves / (double)hold,8:F1} {s.SaveFails,8} " +
                          $"{s.SaveLatency.Percentile(95),7:F0}ms {s.Fanout.Percentile(50),6:F1}ms " +
                          $"{s.Fanout.Percentile(95),6:F1}ms {s.Fanout.Percentile(99),6:F1}ms");
        }
        return sb.ToString();
    }

    private sealed class Step
    {
        public readonly LatencyRecorder Fanout = new();
        public readonly LatencyRecorder BroadcastLatency = new();
        public readonly LatencyRecorder SaveLatency = new();
        public long Broadcasts, BroadcastFails, Saves, SaveFails;
    }
}
