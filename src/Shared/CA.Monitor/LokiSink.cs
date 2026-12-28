using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Channels;
using Serilog.Core;
using Serilog.Events;

namespace CA.Monitor;

/// <summary>
/// Pushes log events to Loki in batches. When Loki cannot accept them, the events are kept
/// on disk and pushed again once Loki is back.
/// </summary>
internal sealed class LokiSink : ILogEventSink, IDisposable, IAsyncDisposable
{
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AdoptInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    private readonly LokiSinkOptions _options;
    private readonly Channel<LogEvent> _queue;
    private readonly HttpClient _client;
    private readonly CancellationTokenSource _abort = new();
    private readonly Task _worker;
    private readonly List<LokiEntry> _unsaved = [];
    private LokiSpool _spool = null!;
    private TimeSpan _retryDelay = TimeSpan.FromSeconds(1);
    private DateTime _retryAt;
    private DateTime _adoptAt;
    private int _disposed;

    /// <summary>Creates the sink and starts its background worker.</summary>
    /// <param name="options">Sink settings.</param>
    public LokiSink(LokiSinkOptions options)
    {
        _options = options;
        _queue = Channel.CreateBounded<LogEvent>(new BoundedChannelOptions(options.QueueLimit)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropWrite
        });

        _client = new HttpClient(new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(3)
        })
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        if (!string.IsNullOrWhiteSpace(options.Username))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.Username}:{options.Password}"));
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        }

        using (ExecutionContext.SuppressFlow())
        {
            _worker = Task.Run(RunAsync);
        }
    }

    /// <summary>Queues a log event for delivery.</summary>
    /// <param name="logEvent">Event to deliver.</param>
    public void Emit(LogEvent logEvent) => _queue.Writer.TryWrite(logEvent);

    /// <summary>Delivers or stores the remaining events and stops the sink.</summary>
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    /// <summary>Delivers or stores the remaining events and stops the sink.</summary>
    /// <returns>A task that completes when the sink has stopped.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _queue.Writer.TryComplete();
        _abort.CancelAfter(ShutdownTimeout);
        await _worker.ConfigureAwait(false);
        _client.Dispose();
        _abort.Dispose();
    }

    /// <summary>Runs the delivery loop until the queue is completed and empty.</summary>
    /// <returns>A task that completes when the loop ends.</returns>
    private async Task RunAsync()
    {
        _spool = new LokiSpool(_options);
        _adoptAt = DateTime.UtcNow + AdoptInterval;
        try
        {
            while (true)
            {
                try
                {
                    if (!await StepAsync().ConfigureAwait(false))
                    {
                        break;
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Loki sink error: {ex.Message}");
                    await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _spool.Dispose();
        }
    }

    /// <summary>Handles one batch or one retry of the pending logs.</summary>
    /// <returns>False when the sink has finished.</returns>
    private async Task<bool> StepAsync()
    {
        if (DateTime.UtcNow >= _adoptAt)
        {
            _spool.Adopt();
            _adoptAt = DateTime.UtcNow + AdoptInterval;
        }

        var reader = _queue.Reader;
        if (IsOffline)
        {
            Store(TakeBatch());
            if (reader.Completion.IsCompleted)
            {
                return false;
            }

            if (DateTime.UtcNow >= _retryAt)
            {
                await ReplayAsync().ConfigureAwait(false);
                return true;
            }

            await WaitAsync(_retryAt - DateTime.UtcNow).ConfigureAwait(false);
            return true;
        }

        if (!reader.TryPeek(out _))
        {
            if (reader.Completion.IsCompleted)
            {
                return false;
            }

            await WaitAsync(AdoptInterval).ConfigureAwait(false);
            return true;
        }

        var batch = TakeBatch();
        var deadline = DateTime.UtcNow + _options.Period;
        while (batch.Count < _options.BatchSizeLimit && !reader.Completion.IsCompleted)
        {
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                break;
            }

            await WaitAsync(remaining).ConfigureAwait(false);
            Fill(batch);
        }

        if (await PushAsync(batch).ConfigureAwait(false) == PushResult.Retry)
        {
            Console.Error.WriteLine($"Loki is unavailable; storing logs in {_options.SpoolDirectory}.");
            Store(batch);
            ScheduleRetry();
        }

        return true;
    }

    /// <summary>Whether logs are waiting for Loki.</summary>
    private bool IsOffline => _spool.HasPending || _unsaved.Count > 0;

    /// <summary>Pushes pending logs in order until the spool is empty or Loki fails again.</summary>
    /// <returns>A task that completes when the replay stops.</returns>
    private async Task ReplayAsync()
    {
        while (_unsaved.Count > 0)
        {
            var count = Math.Min(_unsaved.Count, _options.BatchSizeLimit);
            if (await PushAsync(_unsaved.GetRange(0, count)).ConfigureAwait(false) == PushResult.Retry)
            {
                ScheduleRetry();
                return;
            }

            _unsaved.RemoveRange(0, count);
        }

        while (_spool.Peek() is { } segment)
        {
            foreach (var chunk in segment.Entries.Chunk(_options.BatchSizeLimit))
            {
                if (await PushAsync(chunk).ConfigureAwait(false) == PushResult.Retry)
                {
                    ScheduleRetry();
                    return;
                }
            }

            _spool.Remove(segment.Path);
            _retryDelay = TimeSpan.FromSeconds(1);

            // Keep newer events behind the pending ones and free the memory queue.
            if (_spool.HasPending)
            {
                Store(TakeBatch());
            }

            if (_abort.IsCancellationRequested)
            {
                return;
            }
        }

        _retryDelay = TimeSpan.FromSeconds(1);
        Console.Error.WriteLine("Loki is available again; pending logs were sent.");
    }

    /// <summary>Stores entries on disk, or in memory when the disk cannot be written.</summary>
    /// <param name="entries">Entries to store.</param>
    private void Store(List<LokiEntry> entries)
    {
        if (_unsaved.Count > 0)
        {
            _unsaved.AddRange(entries);
            try
            {
                foreach (var chunk in _unsaved.Chunk(_options.BatchSizeLimit))
                {
                    _spool.Append(chunk);
                }

                _unsaved.Clear();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                var excess = _unsaved.Count - _options.QueueLimit;
                if (excess > 0)
                {
                    _unsaved.RemoveRange(0, excess);
                }
            }

            return;
        }

        try
        {
            _spool.Append(entries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Cannot store pending Loki logs in {_options.SpoolDirectory}: {ex.Message}");
            _unsaved.AddRange(entries);
        }
    }

    /// <summary>Delays the next retry with exponential backoff.</summary>
    private void ScheduleRetry()
    {
        _retryAt = DateTime.UtcNow + _retryDelay;
        _retryDelay = TimeSpan.FromTicks(Math.Min(_retryDelay.Ticks * 2, MaxRetryDelay.Ticks));
    }

    /// <summary>Pushes entries to Loki.</summary>
    /// <param name="entries">Entries to push.</param>
    /// <returns>Outcome of the push.</returns>
    private async Task<PushResult> PushAsync(IReadOnlyList<LokiEntry> entries)
    {
        if (entries.Count == 0)
        {
            return PushResult.Done;
        }

        try
        {
            using var content = new ByteArrayContent(LokiFormatter.ToPayload(entries, _options.ServiceName, _options.Environment));
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await _client.PostAsync(_options.PushUri, content, _abort.Token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return PushResult.Done;
            }

            if (response.StatusCode == HttpStatusCode.RequestEntityTooLarge && entries.Count > 1)
            {
                var half = entries.Count / 2;
                var first = await PushAsync(entries.Take(half).ToList()).ConfigureAwait(false);
                return first == PushResult.Retry
                    ? first
                    : await PushAsync(entries.Skip(half).ToList()).ConfigureAwait(false);
            }

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge)
            {
                var body = await response.Content.ReadAsStringAsync(_abort.Token).ConfigureAwait(false);
                Console.Error.WriteLine($"Loki rejected {entries.Count} logs: {body[..Math.Min(body.Length, 300)]}");
                return PushResult.Done;
            }

            return PushResult.Retry;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            return PushResult.Retry;
        }
    }

    /// <summary>Takes up to one batch of queued events.</summary>
    /// <returns>The taken entries.</returns>
    private List<LokiEntry> TakeBatch()
    {
        var batch = new List<LokiEntry>();
        Fill(batch);
        return batch;
    }

    /// <summary>Adds queued events to a batch up to the batch size.</summary>
    /// <param name="batch">Batch to fill.</param>
    private void Fill(List<LokiEntry> batch)
    {
        while (batch.Count < _options.BatchSizeLimit && _queue.Reader.TryRead(out var logEvent))
        {
            try
            {
                batch.Add(LokiFormatter.ToEntry(logEvent));
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Cannot format a Loki log: {ex.Message}");
            }
        }
    }

    /// <summary>Waits until an event is queued or the timeout passes.</summary>
    /// <param name="timeout">Maximum wait.</param>
    /// <returns>A task that completes after the wait.</returns>
    private async Task WaitAsync(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero)
        {
            return;
        }

        using var cts = new CancellationTokenSource(timeout);
        try
        {
            await _queue.Reader.WaitToReadAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The timeout passed.
        }
    }

    /// <summary>Outcome of a push.</summary>
    private enum PushResult
    {
        /// <summary>The entries were accepted or permanently rejected.</summary>
        Done,

        /// <summary>The entries must be pushed again later.</summary>
        Retry
    }
}
