using System.Text;
using System.Text.Json;

namespace CA.Monitor;

/// <summary>
/// Stores logs on disk while Loki is unavailable. Each process writes to its own locked
/// subfolder and takes over subfolders left behind by stopped processes.
/// </summary>
internal sealed class LokiSpool : IDisposable
{
    private const string LockName = ".lock";
    private const string Extension = ".jsonl";
    private const long MaxSegmentBytes = 4 * 1024 * 1024;

    private readonly LokiSinkOptions _options;
    private readonly Dictionary<string, FileStream> _owned = new(StringComparer.Ordinal);
    private readonly List<string> _segments = [];
    private string? _ownDirectory;
    private string? _current;
    private int _currentCount;
    private long _sequence;
    private long _totalBytes;

    /// <summary>Creates the spool and takes over pending logs of stopped processes.</summary>
    /// <param name="options">Sink settings.</param>
    public LokiSpool(LokiSinkOptions options)
    {
        _options = options;
        Adopt();
    }

    /// <summary>Whether logs are waiting on disk.</summary>
    public bool HasPending => _segments.Count > 0;

    /// <summary>Appends entries to the spool.</summary>
    /// <param name="entries">Entries to store.</param>
    public void Append(IReadOnlyList<LokiEntry> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var directory = EnsureOwnDirectory();
        if (_current is null || _currentCount + entries.Count > _options.BatchSizeLimit)
        {
            _current = Path.Combine(directory, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{_sequence++:D8}{Extension}");
            _currentCount = 0;
            _segments.Add(_current);
        }

        var builder = new StringBuilder();
        foreach (var entry in entries)
        {
            builder.Append(JsonSerializer.Serialize(entry)).Append('\n');
        }

        var bytes = Encoding.UTF8.GetBytes(builder.ToString());
        using (var stream = new FileStream(_current, FileMode.Append, FileAccess.Write, FileShare.Read))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
            if (stream.Length >= MaxSegmentBytes)
            {
                _current = null;
            }
        }

        _currentCount += entries.Count;
        _totalBytes += bytes.Length;
        EnforceLimits();
    }

    /// <summary>Reads the oldest segment and seals it.</summary>
    /// <returns>Segment path and its entries, or null when nothing is pending.</returns>
    public (string Path, List<LokiEntry> Entries)? Peek()
    {
        EnforceLimits();
        if (_segments.Count == 0)
        {
            return null;
        }

        var path = _segments[0];
        if (path == _current)
        {
            _current = null;
        }

        var entries = new List<LokiEntry>();
        if (File.Exists(path))
        {
            foreach (var line in File.ReadLines(path))
            {
                try
                {
                    if (JsonSerializer.Deserialize<LokiEntry>(line) is { Body: not null, Level: not null } entry)
                    {
                        entries.Add(entry);
                    }
                }
                catch (JsonException)
                {
                    // A line cut short by a crash cannot be recovered.
                }
            }
        }

        return (path, entries);
    }

    /// <summary>Deletes a segment that Loki has accepted.</summary>
    /// <param name="path">Segment path.</param>
    public void Remove(string path)
    {
        var file = new FileInfo(path);
        if (file.Exists)
        {
            _totalBytes -= file.Length;
            file.Delete();
        }

        _segments.Remove(path);
        if (path == _current)
        {
            _current = null;
        }

        if (_segments.Count == 0)
        {
            Release();
        }
    }

    /// <summary>Releases the locks and keeps pending logs for the next start.</summary>
    public void Dispose()
    {
        foreach (var handle in _owned.Values)
        {
            handle.Dispose();
        }

        _owned.Clear();
    }

    /// <summary>Takes over subfolders that no running process holds.</summary>
    public void Adopt()
    {
        try
        {
            if (!Directory.Exists(_options.SpoolDirectory))
            {
                return;
            }

            foreach (var directory in Directory.GetDirectories(_options.SpoolDirectory).Order(StringComparer.Ordinal))
            {
                if (_owned.ContainsKey(directory))
                {
                    continue;
                }

                var handle = TryLock(directory);
                if (handle is null)
                {
                    continue;
                }

                _owned[directory] = handle;
                foreach (var file in new DirectoryInfo(directory).GetFiles("*" + Extension))
                {
                    _segments.Add(file.FullName);
                    _totalBytes += file.Length;
                }
            }

            _segments.Sort((a, b) => string.CompareOrdinal(Path.GetFileName(a), Path.GetFileName(b)));
            if (_segments.Count == 0)
            {
                Release();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Cannot read pending Loki logs in {_options.SpoolDirectory}: {ex.Message}");
        }
    }

    /// <summary>Creates and locks the subfolder of this process.</summary>
    /// <returns>Path of the subfolder.</returns>
    private string EnsureOwnDirectory()
    {
        if (_ownDirectory is not null)
        {
            return _ownDirectory;
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var directory = Path.Combine(_options.SpoolDirectory, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            if (TryLock(directory) is { } handle)
            {
                _owned[directory] = handle;
                _ownDirectory = directory;
                return directory;
            }
        }

        throw new IOException($"Cannot lock a spool folder in {_options.SpoolDirectory}.");
    }

    /// <summary>Deletes the oldest segments beyond the size or age limit.</summary>
    private void EnforceLimits()
    {
        var oldest = DateTime.UtcNow - _options.MaxSpoolAge;
        while (_segments.Count > 0)
        {
            var file = new FileInfo(_segments[0]);
            if (file.Exists && _totalBytes <= _options.MaxSpoolBytes && file.LastWriteTimeUtc >= oldest)
            {
                break;
            }

            if (file.Exists)
            {
                Console.Error.WriteLine($"Dropped pending Loki logs {file.Name}: spool limit reached.");
                _totalBytes -= file.Length;
                file.Delete();
            }

            if (file.FullName == _current)
            {
                _current = null;
            }

            _segments.RemoveAt(0);
        }

        if (_segments.Count == 0 && _owned.Count > 0)
        {
            Release();
        }
    }

    /// <summary>Removes the empty spool folders.</summary>
    private void Release()
    {
        foreach (var (directory, handle) in _owned)
        {
            handle.Dispose();
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Another process may have just taken the folder.
            }
        }

        _owned.Clear();
        _ownDirectory = null;
        _current = null;
        _totalBytes = 0;

        TryDeleteEmpty(_options.SpoolDirectory);
        if (Path.GetDirectoryName(_options.SpoolDirectory) is { } parent && Path.GetFileName(parent) == "logs")
        {
            TryDeleteEmpty(parent);
        }
    }

    /// <summary>Deletes a folder when it is empty.</summary>
    /// <param name="directory">Folder to delete.</param>
    private static void TryDeleteEmpty(string directory)
    {
        try
        {
            if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder is in use or is a mount point.
        }
    }

    /// <summary>Locks a subfolder exclusively.</summary>
    /// <param name="directory">Subfolder to lock.</param>
    /// <returns>The lock handle, or null when another process holds it.</returns>
    private static FileStream? TryLock(string directory)
    {
        try
        {
            return new FileStream(Path.Combine(directory, LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }
}
