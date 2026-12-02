using System;
using System.Diagnostics;
using System.Text;

namespace Sunrise.Utility;

internal class AutoBenchmark : IDisposable
{
    static readonly List<AutoBenchmark> Instances = [];
    static readonly Stopwatch RoundTime = new();

    readonly string _targetName;
    readonly float _reportInterval;
    readonly Stopwatch _consumedTime = new();
    readonly Stopwatch _totalTime = new();
    int _count;

    TimeSpan _roundConsumed;
    long _roundCount;

    static bool Enabled => Config.Instance.Benchmark;

    public AutoBenchmark(string targetName, float reportInterval = 10)
    {
        _targetName = targetName;
        _reportInterval = reportInterval;
        Instances.Add(this);
    }

    public IDisposable? Start()
    {
        if (!Enabled || _consumedTime.IsRunning)
            return null;

        if (!RoundTime.IsRunning)
            RoundTime.Start();

        _count++;
        _roundCount++;
        _totalTime.Start();
        _consumedTime.Start();

        return this;
    }

    public void Stop()
    {
        if (!_consumedTime.IsRunning)
            return;

        _consumedTime.Stop();

        if (_totalTime.Elapsed.TotalSeconds >= _reportInterval)
            Report();
    }

    void Report()
    {
        double seconds = _totalTime.Elapsed.TotalSeconds;
        TimeSpan consumed = _consumedTime.Elapsed;

        _roundConsumed += consumed;

        Log.Info($"Time consumed by {_targetName} in last {seconds:F2}s: {consumed.TotalMilliseconds:F2} ms ({consumed.TotalSeconds / seconds:P2}). Calls: {_count}.");

        _consumedTime.Reset();
        _totalTime.Restart();
        _count = 0;
    }

    void Reset()
    {
        _roundConsumed = TimeSpan.Zero;
        _roundCount = 0;
        _count = 0;
        _totalTime.Reset();

        if (_consumedTime.IsRunning)
            _consumedTime.Restart();
        else
            _consumedTime.Reset();
    }

    internal static void ResetAll()
    {
        RoundTime.Reset();

        foreach (AutoBenchmark benchmark in Instances)
            benchmark.Reset();
    }

    internal static void OnRoundRestarted()
    {
        double roundSeconds = RoundTime.Elapsed.TotalSeconds;

        RoundTime.Reset();

        List<(string Name, TimeSpan Consumed, long Calls)> results = [];

        foreach (AutoBenchmark benchmark in Instances)
        {
            TimeSpan consumed = benchmark._roundConsumed + benchmark._consumedTime.Elapsed;

            long calls = benchmark._roundCount;

            benchmark.Reset();

            if (calls > 0)
                results.Add((benchmark._targetName, consumed, calls));
        }

        if (!Enabled || roundSeconds <= 0 || results.Count == 0)
            return;

        results.Sort((a, b) => b.Consumed.CompareTo(a.Consumed));

        StringBuilder summary = new();
        summary.AppendLine($"[AutoBenchmark] Average load over round ({roundSeconds:F2}s):");

        for (int i = 0; i < results.Count; i++)
        {
            var (name, consumed, calls) = results[i];
            double avgLoad = consumed.TotalSeconds / roundSeconds;
            double avgCallMs = consumed.TotalMilliseconds / calls;

            summary.AppendLine($"{i + 1}. {name}: {avgLoad:P2} ({consumed.TotalMilliseconds:F2} ms total, {avgCallMs:F3} ms/call, {calls} calls)");
        }

        Log.Warn(summary.ToString().TrimEnd());
    }

    void IDisposable.Dispose() => Stop();
}
