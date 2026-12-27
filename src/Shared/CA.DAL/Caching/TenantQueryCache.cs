using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CA.DAL;

/// <summary>
/// Bounded in-process read-through cache. Every key is prefixed with its tenant id.
/// </summary>
internal sealed class TenantQueryCache : IDisposable
{
    private readonly MemoryCache _store;
    private readonly ConcurrentDictionary<string, TenantIndex> _tenants = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<EntryKey, Flight> _flights = new();
    private readonly TimeSpan _defaultTtl;

    public TenantQueryCache(IOptions<DalOptions> options)
    {
        var value = options.Value;
        _store = new MemoryCache(new MemoryCacheOptions
        {
            SizeLimit = Math.Max(1, value.QueryCacheMaxEntries)
        });
        _defaultTtl = TimeSpan.FromSeconds(Math.Max(1, value.QueryCacheSeconds));
    }

    public async Task<TResult> GetOrCreateAsync<TResult>(
        string tenantId,
        string key,
        TimeSpan? ttl,
        Func<CancellationToken, Task<TResult>> load,
        CancellationToken cancellationToken)
    {
        Validate(tenantId, key);
        var lifetime = ttl ?? _defaultTtl;
        if (lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), "Cache TTL must be positive.");
        }

        var entryKey = new EntryKey(BuildKey(tenantId, key), typeof(TResult));
        while (true)
        {
            if (_store.TryGetValue(entryKey, out Entry? hit) && hit is not null)
            {
                return (TResult)hit.Value!;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var flight = new Flight();
            var running = _flights.GetOrAdd(entryKey, flight);
            if (!ReferenceEquals(running, flight))
            {
                var shared = await running.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                if (shared is not null)
                {
                    return (TResult)shared.Value!;
                }

                continue;
            }

            Entry? result = null;
            Exception? failure = null;
            try
            {
                if (_store.TryGetValue(entryKey, out hit) && hit is not null)
                {
                    result = hit;
                    return (TResult)hit.Value!;
                }

                var index = _tenants.GetOrAdd(tenantId, static _ => new TenantIndex());
                var generation = Interlocked.Read(ref index.Generation);
                var value = await load(cancellationToken).ConfigureAwait(false);
                result = new Entry(key, value);
                Store(index, entryKey, result, lifetime, generation);
                return value;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
            {
                failure = ex;
                throw;
            }
            finally
            {
                _flights.TryRemove(new KeyValuePair<EntryKey, Flight>(entryKey, flight));
                if (failure is not null)
                {
                    flight.Completion.TrySetException(failure);
                    _ = flight.Completion.Task.Exception;
                }
                else
                {
                    flight.Completion.TrySetResult(result);
                }
            }
        }
    }

    public void Invalidate(string tenantId, string key)
    {
        Validate(tenantId, key);
        InvalidateWhere(tenantId, k => string.Equals(k, key, StringComparison.Ordinal));
    }

    public void InvalidatePrefix(string tenantId, string prefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentNullException.ThrowIfNull(prefix);
        InvalidateWhere(tenantId, k => k.StartsWith(prefix, StringComparison.Ordinal));
    }

    public void Dispose() => _store.Dispose();

    internal static string BuildKey(string tenantId, string key) => $"tenant:{tenantId.Length}:{tenantId}:{key}";

    private void Store(TenantIndex index, EntryKey entryKey, Entry entry, TimeSpan ttl, long generation)
    {
        var jitter = TimeSpan.FromMilliseconds(Random.Shared.NextDouble() * ttl.TotalMilliseconds * 0.1);
        var options = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = ttl + jitter,
            Size = 1
        };
        options.RegisterPostEvictionCallback(static (k, v, _, state) =>
        {
            var owner = (TenantIndex)state!;
            lock (owner.Gate)
            {
                var removed = (EntryKey)k;
                if (owner.Entries.TryGetValue(removed, out var current) && ReferenceEquals(current, v))
                {
                    owner.Entries.Remove(removed);
                }
            }
        }, index);

        lock (index.Gate)
        {
            if (index.Generation != generation)
            {
                return;
            }

            index.Entries[entryKey] = entry;
            _store.Set(entryKey, entry, options);
            if (!_store.TryGetValue(entryKey, out Entry? stored) || !ReferenceEquals(stored, entry))
            {
                index.Entries.Remove(entryKey);
            }
        }
    }

    private void InvalidateWhere(string tenantId, Func<string, bool> match)
    {
        var index = _tenants.GetOrAdd(tenantId, static _ => new TenantIndex());
        lock (index.Gate)
        {
            Interlocked.Increment(ref index.Generation);
            List<EntryKey>? doomed = null;
            foreach (var (entryKey, entry) in index.Entries)
            {
                if (match(entry.Key))
                {
                    (doomed ??= []).Add(entryKey);
                }
            }

            if (doomed is not null)
            {
                foreach (var entryKey in doomed)
                {
                    index.Entries.Remove(entryKey);
                    _store.Remove(entryKey);
                }
            }
        }

        // Detach in-flight loads so callers arriving after the invalidation start a fresh read.
        var prefix = BuildKey(tenantId, string.Empty);
        foreach (var flight in _flights)
        {
            var full = flight.Key.Full;
            if (full.StartsWith(prefix, StringComparison.Ordinal) && match(full[prefix.Length..]))
            {
                _flights.TryRemove(flight);
            }
        }
    }

    private static void Validate(string tenantId, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
    }

    private readonly record struct EntryKey(string Full, Type Type);

    private sealed record Entry(string Key, object? Value);

    private sealed class Flight
    {
        public TaskCompletionSource<Entry?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class TenantIndex
    {
        public Lock Gate { get; } = new();

        public Dictionary<EntryKey, Entry> Entries { get; } = [];

        public long Generation;
    }
}
