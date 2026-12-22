using System.Diagnostics;
using System.Text;

namespace Excboards.LoadTest;

/// <summary>
/// Lock-free fixed-bucket histogram for fan-out latency (sender's BroadcastElements to each
/// receiver's ElementsUpdated). Sender and receivers live in this process, so one monotonic clock
/// (Stopwatch) timestamps both ends. 0.1 ms buckets up to 10 s, plus an overflow bucket.
/// NBomber 6 has counters and gauges but no histogram metric, hence this.
/// </summary>
public sealed class LatencyRecorder
{
    private const double BucketMs = 0.1;
    private const int Buckets = 100_000;
    private readonly long[] _counts = new long[Buckets + 1];
    private long _total;

    public static long Now() => Stopwatch.GetTimestamp();

    public void RecordSince(long startTimestamp) =>
        RecordMs(Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);

    public void RecordMs(double ms)
    {
        var bucket = (int)Math.Min(Buckets, Math.Max(0, ms / BucketMs));
        Interlocked.Increment(ref _counts[bucket]);
        Interlocked.Increment(ref _total);
    }

    public long Count => Interlocked.Read(ref _total);

    public double Percentile(double p)
    {
        var total = Count;
        if (total == 0) return 0;
        var target = (long)Math.Ceiling(total * p / 100.0);
        long seen = 0;
        for (var i = 0; i <= Buckets; i++)
        {
            seen += Interlocked.Read(ref _counts[i]);
            if (seen >= target) return i * BucketMs;
        }
        return Buckets * BucketMs;
    }

    public string Summary()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Fan-out latency (BroadcastElements -> ElementsUpdated on each other member)");
        sb.AppendLine($"  samples: {Count:N0}");
        foreach (var p in new[] { 50.0, 90, 95, 99, 99.9 })
            sb.AppendLine($"  p{p,-5}: {Percentile(p),8:F1} ms");
        if (Interlocked.Read(ref _counts[Buckets]) > 0)
            sb.AppendLine($"  >10 s : {Interlocked.Read(ref _counts[Buckets]):N0}");
        return sb.ToString();
    }
}
