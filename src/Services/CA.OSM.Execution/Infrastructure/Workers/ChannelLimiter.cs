using System.Diagnostics;

namespace CA.OSM.Execution.Infrastructure.Workers;

/// <summary>Paces sends of one channel to a fixed number per second.</summary>
public sealed class ChannelLimiter
{
    private readonly Lock _gate = new();
    private double _interval;
    private double _next;

    /// <summary>Creates a limiter.</summary>
    /// <param name="perSecond">Sends per second.</param>
    public ChannelLimiter(int perSecond) => Update(perSecond);

    /// <summary>Changes the rate.</summary>
    /// <param name="perSecond">Sends per second.</param>
    public void Update(int perSecond)
    {
        lock (_gate) _interval = (double)Stopwatch.Frequency / Math.Max(1, perSecond);
    }

    /// <summary>Waits for the next send slot.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the caller may send.</returns>
    public ValueTask WaitAsync(CancellationToken ct)
    {
        double wait;
        lock (_gate)
        {
            double now = Stopwatch.GetTimestamp();
            var slot = Math.Max(now, _next);
            _next = slot + _interval;
            wait = slot - now;
        }

        if (wait <= 0) return ValueTask.CompletedTask;
        var delay = TimeSpan.FromSeconds(wait / Stopwatch.Frequency);
        return delay < TimeSpan.FromMilliseconds(1) ? ValueTask.CompletedTask : new ValueTask(Task.Delay(delay, ct));
    }
}
