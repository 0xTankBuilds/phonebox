using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// One persistent macOS Now Playing helper (<c>libPhoneBoxMedia.dylib</c> hosted in Apple-signed <c>/usr/bin/perl</c>)
/// shared by reads and controls (#695). Subscribes to MediaRemote notifications so active polling reads from memory
/// between changes instead of spawning a short-lived helper per reading.
/// </summary>
internal sealed class MacMediaStream : IDisposable, IAsyncDisposable
{
    private const string PerlPath = "/usr/bin/perl";
    private const string NativeLibraryName = "PhoneBoxMedia";
    private const string DylibName = "libPhoneBoxMedia.dylib";
    private const string EntrySymbol = "phonebox_media_run";

    [DllImport(NativeLibraryName, EntryPoint = "phonebox_media_path")]
    private static extern nint NativePath();
    private const string PerlLoader =
        "my ($lib, $sym) = @ARGV; " +
        "my $h = DynaLoader::dl_load_file($lib, 0) or die DynaLoader::dl_error(); " +
        "my $f = DynaLoader::dl_find_symbol($h, $sym) or die \"missing $sym\"; " +
        "DynaLoader::dl_install_xsub('main::run', $f); " +
        "main::run();";
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    internal const long DefaultCacheTtlMs = 10_000;

    internal readonly record struct Reading(bool Available, string? Json, bool Ok = true, bool Dispatched = false);

    internal sealed class Session(
        Func<CancellationToken, ValueTask<string?>> readLine,
        Func<string, CancellationToken, Task> writeLine,
        Func<CancellationToken, Task> stop)
    {
        internal ValueTask<string?> ReadLineAsync(CancellationToken ct) => readLine(ct);
        internal Task WriteLineAsync(string line, CancellationToken ct) => writeLine(line, ct);
        internal Task StopAsync(CancellationToken ct) => stop(ct);
    }

    private readonly ILogger _log;
    private readonly Func<Session?> _startSession;
    private readonly Func<long> _clock;
    private readonly Func<Func<Task>, Task> _startReader;
    private readonly TimeSpan _replyTimeout;
    private readonly long _cacheTtlMs;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _requests = new(1, 1);
    private readonly Lock _gate = new();
    private readonly Dictionary<long, TaskCompletionSource<Reading>> _waiters = [];
    private Session? _session;
    private Task? _reader;
    private long _sequence;
    private long _retryAt;
    private int _retrySeconds = 2;
    private bool _disposed;
    private bool _cacheValid;
    private long _cacheAt;
    private string? _cachedJson;

    internal event Action? Updated;
    internal bool Running { get { lock (_gate) return _session is not null; } }
    internal Reading Cached { get { lock (_gate) return new(_cacheValid, _cachedJson); } }

    internal MacMediaStream(
        ILogger log,
        Func<Session?>? startSession = null,
        Func<long>? clock = null,
        Func<Func<Task>, Task>? startReader = null,
        TimeSpan? replyTimeout = null,
        long cacheTtlMs = DefaultCacheTtlMs)
    {
        _log = log;
        _startSession = startSession ?? StartSession;
        _clock = clock ?? (() => Environment.TickCount64);
        _startReader = startReader ?? (body => Task.Run(body));
        _replyTimeout = replyTimeout ?? TimeSpan.FromSeconds(2);
        _cacheTtlMs = cacheTtlMs;
    }

    /// <summary>
    /// Returns the latest cached reading while the helper is healthy and fresh; otherwise refreshes from the helper
    /// (starting it lazily on first use and resyncing periodically as a liveness heartbeat).
    /// </summary>
    internal Task<Reading> ReadAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_disposed) return Task.FromResult(new Reading(false, null, false));
            if (_session is not null && _cacheValid && _clock() - _cacheAt < _cacheTtlMs)
                return Task.FromResult(new Reading(true, _cachedJson));
        }
        return RequestAsync("get", null, ct);
    }

    /// <summary>Forces an immediate round-trip reading from the helper.</summary>
    internal Task<Reading> GetAsync(CancellationToken ct = default) => RequestAsync("get", null, ct);

    /// <summary>Sends a playback control (<c>playpause</c>, <c>pause</c>, <c>next</c>, <c>prev</c>, <c>seek</c>) to the helper.</summary>
    internal Task<Reading> ControlAsync(string command, long? value = null, CancellationToken ct = default) =>
        command is "playpause" or "pause" or "next" or "prev" || (command == "seek" && value is not null)
            ? RequestAsync(command, value, ct)
            : Task.FromResult(new Reading(false, null, false));

    private async Task<Reading> RequestAsync(string command, long? value, CancellationToken ct)
    {
        lock (_gate) if (_disposed) return new(false, null, false);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stop.Token);
        await _requests.WaitAsync(linked.Token);
        try
        {
            var session = EnsureSession();
            if (session is null) return new(false, null, false);

            var sequence = Interlocked.Increment(ref _sequence);
            var waiter = new TaskCompletionSource<Reading>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate)
            {
                if (_disposed || !ReferenceEquals(_session, session)) return new(false, null, false);
                _waiters[sequence] = waiter;
            }

            var request = value is { } number
                ? JsonSerializer.Serialize(new { sequence, command, value = number })
                : JsonSerializer.Serialize(new { sequence, command });
            var sent = false;
            try
            {
                await session.WriteLineAsync(request, linked.Token);
                sent = true;
                return await waiter.Task.WaitAsync(_replyTimeout, linked.Token);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested || _stop.IsCancellationRequested)
            {
                lock (_gate) _waiters.Remove(sequence);
                throw;
            }
            catch (Exception ex)
            {
                lock (_gate) _waiters.Remove(sequence);
                DropSession(session, ex);
                return new(false, null, false, Dispatched: sent);
            }
        }
        finally { _requests.Release(); }
    }

    private Session? EnsureSession()
    {
        lock (_gate)
        {
            if (_disposed) return null;
            if (_session is not null) return _session;
            if (_clock() < _retryAt) return null;
            try
            {
                _session = _startSession();
                if (_session is null) { ScheduleRetry(); return null; }
                var session = _session;
                _reader = _startReader(() => ReadLoopAsync(session));
                return session;
            }
            catch (Exception ex)
            {
                _log.LogDebug("mac media helper: {Message}", ex.Message);
                _session = null;
                ScheduleRetry();
                return null;
            }
        }
    }

    private async Task ReadLoopAsync(Session session)
    {
        Exception? failure = null;
        try
        {
            while (!_stop.IsCancellationRequested && await session.ReadLineAsync(_stop.Token) is { } line)
                if (!Accept(session, line)) throw new InvalidDataException("invalid helper response");
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (Exception ex) { failure = ex; }
        finally { DropSession(session, failure); }
    }

    private bool Accept(Session session, string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("sequence", out var sequenceValue) || !sequenceValue.TryGetInt64(out var sequence)
                || !root.TryGetProperty("available", out var availableValue)
                || availableValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;

            var available = availableValue.GetBoolean();
            var ok = !root.TryGetProperty("ok", out var okValue) || okValue.ValueKind == JsonValueKind.True;
            string? json = null;
            if (available)
            {
                if (!root.TryGetProperty("media", out var media)
                    || media.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null)) return false;
                json = media.GetRawText();
            }

            TaskCompletionSource<Reading>? waiter = null;
            var changed = false;
            lock (_gate)
            {
                if (!ReferenceEquals(_session, session)) return true;
                if (available)
                {
                    changed = !_cacheValid || !string.Equals(_cachedJson, json, StringComparison.Ordinal);
                    _cacheValid = true;
                    _cachedJson = json;
                    _cacheAt = _clock();
                    _retryAt = 0;
                    _retrySeconds = 2;
                }
                else
                {
                    _cacheValid = false;
                    _cachedJson = null;
                }
                if (sequence > 0 && _waiters.Remove(sequence, out waiter)) { }
            }
            waiter?.TrySetResult(new(available, json, ok, Dispatched: available || ok));
            if (sequence == 0 && changed) Updated?.Invoke();
            return true;
        }
        catch (JsonException) { return false; }
    }

    private void DropSession(Session session, Exception? failure)
    {
        List<TaskCompletionSource<Reading>> waiters;
        lock (_gate)
        {
            if (!ReferenceEquals(_session, session)) return;
            _session = null;
            _cacheValid = false;
            _cachedJson = null;
            waiters = [.. _waiters.Values];
            _waiters.Clear();
            if (!_disposed) ScheduleRetry();
        }
        if (failure is not null) _log.LogDebug("mac media helper: {Message}", failure.Message);
        foreach (var waiter in waiters) waiter.TrySetResult(new(false, null, false, Dispatched: true));
        _ = StopSessionAsync(session);
    }

    private void ScheduleRetry()
    {
        _retryAt = _clock() + _retrySeconds * 1000L;
        _retrySeconds = Math.Min(_retrySeconds * 2, 60);
    }

    private static bool IsAbsolutePosix(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/') || path.Contains('\\')) return false;
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
            if (part is "." or "..") return false;
        return true;
    }

    private static string? CandidateDylib(string? directory, Func<string, bool> fileExists)
    {
        if (string.IsNullOrWhiteSpace(directory)) return null;
        var trimmed = directory.TrimEnd('/');
        if (!IsAbsolutePosix(trimmed)) return null;
        var path = trimmed + "/" + DylibName;
        return fileExists(path) ? path : null;
    }

    /// <summary>
    /// Locates <c>libPhoneBoxMedia.dylib</c> in <c>NATIVE_DLL_SEARCH_DIRECTORIES</c>, <see cref="AppContext.BaseDirectory"/>,
    /// or via the .NET native bundle loader (<c>dladdr</c> inside <c>libPhoneBoxMedia.dylib</c>, which resolves the
    /// self-extracted path of a single-file macOS publish).
    /// </summary>
    internal static string? ResolveDylibPath(
        string? nativeSearchDirectories,
        string? baseDirectory,
        Func<string, bool> fileExists,
        Func<string?>? loadedPath = null)
    {
        if (!string.IsNullOrEmpty(nativeSearchDirectories))
        {
            foreach (var dir in nativeSearchDirectories.Split(':', StringSplitOptions.RemoveEmptyEntries))
                if (CandidateDylib(dir, fileExists) is { } found) return found;
        }
        if (CandidateDylib(baseDirectory, fileExists) is { } baseDylib) return baseDylib;
        var resolved = loadedPath?.Invoke();
        return IsAbsolutePosix(resolved) && fileExists(resolved!) ? resolved : null;
    }

    private static string? TryReadLoadedDylibPath()
    {
        try { return Marshal.PtrToStringUTF8(NativePath()); }
        catch { return null; }
    }

    /// <summary>
    /// Launch parameters for one <c>/usr/bin/perl</c> host loading <c>libPhoneBoxMedia.dylib</c> via <c>DynaLoader</c>:
    /// Apple-signed platform binaries retain MediaRemote access on macOS 15.4+ while avoiding AppKit / WindowServer.
    /// </summary>
    internal static ProcessStartInfo? StartInfo(
        string? nativeSearchDirectories = null,
        string? baseDirectory = null,
        Func<string, bool>? fileExists = null,
        bool? isMacOS = null,
        Func<string?>? loadedPath = null)
    {
        if (!(isMacOS ?? OperatingSystem.IsMacOS())) return null;
        var exists = fileExists ?? File.Exists;
        if (!exists(PerlPath)) return null;
        var dylib = ResolveDylibPath(
            nativeSearchDirectories ?? AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string,
            baseDirectory ?? AppContext.BaseDirectory,
            exists,
            loadedPath ?? (fileExists is null ? TryReadLoadedDylibPath : null));
        if (dylib is null) return null;

        var start = new ProcessStartInfo(PerlPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8NoBom,
            StandardOutputEncoding = Utf8NoBom,
            WorkingDirectory = AppPaths.NeutralCwd,
        };
        start.ArgumentList.Add("-MDynaLoader");
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add(PerlLoader);
        start.ArgumentList.Add(dylib);
        start.ArgumentList.Add(EntrySymbol);
        return start;
    }

    private static Session? StartSession()
    {
        if (StartInfo() is not { } start) return null;
        Process? process = null;
        try
        {
            process = Process.Start(start);
            if (process is null) return null;
            _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            return new(
                ct => process.StandardOutput.ReadLineAsync(ct),
                async (line, ct) =>
                {
                    await process.StandardInput.WriteLineAsync(line.AsMemory(), ct);
                    await process.StandardInput.FlushAsync(ct);
                },
                async ct =>
                {
                    try { process.StandardInput.Close(); } catch { }
                    try { await process.WaitForExitAsync(ct); }
                    catch (OperationCanceledException)
                    {
                        try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                    }
                    process.Dispose();
                });
        }
        catch
        {
            try { if (process is { HasExited: false }) process.Kill(entireProcessTree: true); } catch { }
            process?.Dispose();
            return null;
        }
    }

    private static async Task StopSessionAsync(Session session)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        try { await session.StopAsync(timeout.Token); } catch { }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        Session? session;
        Task? reader;
        List<TaskCompletionSource<Reading>> waiters;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            session = _session;
            _session = null;
            reader = _reader;
            waiters = [.. _waiters.Values];
            _waiters.Clear();
        }
        _stop.Cancel();
        foreach (var waiter in waiters) waiter.TrySetCanceled(_stop.Token);
        if (session is not null) await StopSessionAsync(session);
        if (reader is not null) try { await reader.WaitAsync(TimeSpan.FromSeconds(1)); } catch { }
    }
}
