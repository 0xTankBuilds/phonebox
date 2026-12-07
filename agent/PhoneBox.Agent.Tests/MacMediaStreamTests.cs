using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public sealed class MacMediaStreamTests
{
    private sealed class FakeSession
    {
        private readonly Channel<(bool End, string? Text)> _lines = Channel.CreateUnbounded<(bool, string?)>();
        internal readonly Channel<string> Writes = Channel.CreateUnbounded<string>();
        private int _readCalls;
        private readonly SemaphoreSlim _readEntered = new(0);
        internal int Stops;

        internal MacMediaStream.Session Session => new(
            async ct =>
            {
                Interlocked.Increment(ref _readCalls);
                _readEntered.Release();
                return (await _lines.Reader.ReadAsync(ct)) is { End: false } line ? line.Text : null;
            },
            (line, ct) => Writes.Writer.WriteAsync(line, ct).AsTask(),
            _ => { Interlocked.Increment(ref Stops); _lines.Writer.TryWrite((true, null)); return Task.CompletedTask; });

        internal void Reply(long sequence, string media = "null", bool available = true, bool ok = true) =>
            _lines.Writer.TryWrite((false, available
                ? $$"""{"sequence":{{sequence}},"available":true,"ok":{{ok.ToString().ToLowerInvariant()}},"media":{{media}}}"""
                : $$"""{"sequence":{{sequence}},"available":false,"ok":{{ok.ToString().ToLowerInvariant()}}}"""));

        internal void Update(string media) => Reply(0, media);
        internal void Raw(string line) => _lines.Writer.TryWrite((false, line));
        internal void Close() => _lines.Writer.TryWrite((true, null));

        internal async Task WaitForReadsAsync(int count, TimeSpan timeout)
        {
            using var cts = new CancellationTokenSource(timeout);
            while (Volatile.Read(ref _readCalls) < count)
                await _readEntered.WaitAsync(cts.Token);
        }
    }

    private static long Sequence(string request)
    {
        using var doc = JsonDocument.Parse(request);
        return doc.RootElement.GetProperty("sequence").GetInt64();
    }

    [Fact]
    public void ResolveDylibPathAndStartInfoPreferExtractedNativeDirectoryAndRejectUnsafePaths()
    {
        var files = new HashSet<string>(StringComparer.Ordinal)
        {
            "/usr/bin/perl",
            "/var/folders/pb/native/libPhoneBoxMedia.dylib",
            "/app/PhoneBox/libPhoneBoxMedia.dylib",
        };

        Assert.Equal(
            "/var/folders/pb/native/libPhoneBoxMedia.dylib",
            MacMediaStream.ResolveDylibPath("/missing:/var/folders/pb/native/:/other", "/app/PhoneBox/", files.Contains));
        Assert.Equal(
            "/app/PhoneBox/libPhoneBoxMedia.dylib",
            MacMediaStream.ResolveDylibPath("/missing", "/app/PhoneBox/", files.Contains));
        Assert.Equal(
            "/var/folders/pb/native/libPhoneBoxMedia.dylib",
            MacMediaStream.ResolveDylibPath("", "/missing", files.Contains, () => "/var/folders/pb/native/libPhoneBoxMedia.dylib"));
        Assert.Null(MacMediaStream.ResolveDylibPath("", null, _ => true, () => "/var/folders/../libPhoneBoxMedia.dylib"));
        Assert.Null(MacMediaStream.ResolveDylibPath("relative/dir:/app/../etc:/bad\\dir", "./local", _ => true));

        var start = MacMediaStream.StartInfo("/var/folders/pb/native/", "/app/PhoneBox/", files.Contains, isMacOS: true);
        Assert.NotNull(start);
        Assert.Equal("/usr/bin/perl", start!.FileName);
        Assert.Equal("-MDynaLoader", start.ArgumentList[0]);
        Assert.Equal("-e", start.ArgumentList[1]);
        Assert.Equal("/var/folders/pb/native/libPhoneBoxMedia.dylib", start.ArgumentList[3]);
        Assert.Equal("phonebox_media_run", start.ArgumentList[4]);
        Assert.Equal(System.Text.Encoding.UTF8.WebName, start.StandardInputEncoding?.WebName);
        Assert.Equal(System.Text.Encoding.UTF8.WebName, start.StandardOutputEncoding?.WebName);
        Assert.Empty(start.StandardInputEncoding!.GetPreamble());
        Assert.Empty(start.StandardOutputEncoding!.GetPreamble());

        Assert.Null(MacMediaStream.StartInfo("/var/folders/pb/native/", "/app/PhoneBox/", p => p != "/usr/bin/perl", isMacOS: true));
        Assert.Null(MacMediaStream.StartInfo("/var/folders/pb/native/", "/app/PhoneBox/", files.Contains, isMacOS: false));
    }

    [Fact]
    public async Task StartsLazilyCachesFreshReadingsInMemoryAndResyncsAfterTtl()
    {
        long now = 1_000;
        var fake = new FakeSession();
        var starts = 0;
        var readers = 0;
        await using var stream = new MacMediaStream(
            NullLogger.Instance,
            () => { starts++; return fake.Session; },
            () => now,
            body => { readers++; return Task.Run(body); },
            cacheTtlMs: 10_000);
        using var updated = new SemaphoreSlim(0);
        stream.Updated += () => updated.Release();

        Assert.Equal(0, starts);
        var first = stream.ReadAsync();
        var request = await fake.Writes.Reader.ReadAsync();
        fake.Reply(Sequence(request));
        var idle = await first;

        Assert.True(idle.Available);
        Assert.Equal("null", idle.Json);
        Assert.Equal("null", stream.Cached.Json);
        Assert.Equal(1, starts);
        Assert.Equal(1, readers);
        Assert.False(await updated.WaitAsync(TimeSpan.FromMilliseconds(50)));

        // Within cache TTL, active polls read directly from memory without talking to the helper again.
        now = 5_000;
        var cached = await stream.ReadAsync();
        Assert.True(cached.Available);
        Assert.Equal("null", cached.Json);
        Assert.False(fake.Writes.Reader.TryRead(out _));

        // Pushed notifications update the cache, reset TTL, and wake listeners only on actual changes.
        now = 9_000;
        fake.Update("{\"title\":\"Track\"}");
        Assert.True(await updated.WaitAsync(TimeSpan.FromSeconds(1)));
        Assert.Equal("{\"title\":\"Track\"}", (await stream.ReadAsync()).Json);
        Assert.False(fake.Writes.Reader.TryRead(out _));

        fake.Update("{\"title\":\"Track\"}");
        await fake.WaitForReadsAsync(4, TimeSpan.FromSeconds(1));
        Assert.Equal(0, updated.CurrentCount);

        // Once TTL elapses since the last update, ReadAsync sends one fresh heartbeat.
        now = 19_000;
        var resync = stream.ReadAsync();
        using var heartbeatTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var resyncRequest = await fake.Writes.Reader.ReadAsync(heartbeatTimeout.Token);
        fake.Reply(Sequence(resyncRequest), "{\"title\":\"Track 2\"}");
        Assert.Equal("{\"title\":\"Track 2\"}", (await resync).Json);
        Assert.Equal(1, starts);
    }

    [Fact]
    public async Task FailedStartsRetryAtTwoSecondsAndDoubleToTheSixtySecondCap()
    {
        long now = 0;
        var starts = 0;
        await using var stream = new MacMediaStream(NullLogger.Instance, () => { starts++; return null; }, () => now);

        var dueTimes = new long[] { 0, 2_000, 6_000, 14_000, 30_000, 62_000, 122_000, 182_000 };
        for (var i = 0; i < dueTimes.Length; i++)
        {
            var due = dueTimes[i];
            now = due;
            Assert.False((await stream.GetAsync()).Available);
            Assert.Equal(i + 1, starts);
            now = due + 1;
            Assert.False((await stream.GetAsync()).Available);
            Assert.Equal(i + 1, starts);
        }
    }

    [Fact]
    public async Task SequenceRefreshesAndControlsAreSerialized()
    {
        var fake = new FakeSession();
        await using var stream = new MacMediaStream(NullLogger.Instance, () => fake.Session);

        var get = stream.GetAsync();
        var getRequest = await fake.Writes.Reader.ReadAsync();
        var first = Sequence(getRequest);
        Assert.Equal(1, first);

        var play = stream.ControlAsync("playpause");
        var seek = stream.ControlAsync("seek", 12_345);
        Assert.False(fake.Writes.Reader.TryRead(out _));

        fake.Reply(first, "{\"title\":\"Before\"}");
        Assert.True((await get).Available);

        var playRequest = await fake.Writes.Reader.ReadAsync();
        using (var doc = JsonDocument.Parse(playRequest)) Assert.Equal("playpause", doc.RootElement.GetProperty("command").GetString());
        fake.Reply(Sequence(playRequest), "{\"title\":\"After\"}");
        Assert.True((await play).Ok);

        var seekRequest = await fake.Writes.Reader.ReadAsync();
        using (var doc = JsonDocument.Parse(seekRequest))
        {
            Assert.Equal("seek", doc.RootElement.GetProperty("command").GetString());
            Assert.Equal(12_345, doc.RootElement.GetProperty("value").GetInt64());
        }
        fake.Reply(Sequence(seekRequest), "{\"title\":\"After\"}");
        Assert.True((await seek).Ok);
    }

    [Fact]
    public async Task InvalidOrMissingRepliesDropTheSessionWithinTheBound()
    {
        var invalid = new FakeSession();
        await using (var stream = new MacMediaStream(NullLogger.Instance, () => invalid.Session, replyTimeout: TimeSpan.FromMilliseconds(50)))
        {
            var read = stream.GetAsync();
            await invalid.Writes.Reader.ReadAsync();
            invalid.Raw("{\"sequence\":1,\"available\":true,\"media\":[]}");
            Assert.False((await read).Available);
            Assert.False(stream.Cached.Available);
        }

        var silent = new FakeSession();
        await using (var stream = new MacMediaStream(NullLogger.Instance, () => silent.Session, replyTimeout: TimeSpan.FromMilliseconds(50)))
        {
            var read = stream.GetAsync();
            await silent.Writes.Reader.ReadAsync();
            Assert.False((await read).Available);
            Assert.Equal(1, silent.Stops);
        }
    }

    [Fact]
    public async Task ReadMacSkipsLegacyHelperWhenStreamAnswersAndPreservesFallbacks()
    {
        var fake = new FakeSession();
        var stream = new MacMediaStream(NullLogger.Instance, () => fake.Session, cacheTtlMs: 0);
        using var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance, stream) { AppPosition = _ => null };

        var legacyCalls = 0;
        var appleScriptCalls = 0;
        (MediaSnapshot?, string) Legacy() { legacyCalls++; return (new MediaSnapshot("Music", "Legacy", "", "", true, 0, 1000, 0, true), ""); }
        (MediaSnapshot?, string) AppleScript() { appleScriptCalls++; return (new MediaSnapshot("Music", "Script", "", "", false, 0, 1000, 0, true), ""); }

        // Active track from persistent stream: neither nowplaying-cli nor AppleScript runs.
        var activeRead = monitor.ReadMac(CancellationToken.None, Legacy, _ => true, AppleScript);
        fake.Reply(Sequence(await fake.Writes.Reader.ReadAsync()),
            """{"title":"夜曲","artist":"周杰伦","bundleIdentifier":"com.apple.Music","duration":200,"elapsedTime":15,"playbackRate":1,"playing":true}""");
        var active = await activeRead;
        Assert.Equal("夜曲", active.Item1?.Title);
        Assert.Equal("Music", active.Item1?.App);
        Assert.Equal(0, legacyCalls);
        Assert.Equal(0, appleScriptCalls);

        // Idle null from persistent stream with no Spotify/Music running: zero legacy or AppleScript spawns.
        var idleRead = monitor.ReadMac(CancellationToken.None, Legacy, _ => false, AppleScript);
        fake.Reply(Sequence(await fake.Writes.Reader.ReadAsync()), "null");
        Assert.Null((await idleRead).Item1);
        Assert.Equal(0, legacyCalls);
        Assert.Equal(0, appleScriptCalls);

        // Idle null while Music is running: skips nowplaying-cli, preserves Spotify/Music AppleScript fallback (#699).
        var musicRead = monitor.ReadMac(CancellationToken.None, Legacy, app => app == "Music", AppleScript);
        fake.Reply(Sequence(await fake.Writes.Reader.ReadAsync()), "null");
        Assert.Equal("Script", (await musicRead).Item1?.Title);
        Assert.Equal(0, legacyCalls);
        Assert.Equal(1, appleScriptCalls);

        // Unavailable stream falls back cleanly to legacy nowplaying-cli / mediaremote-mini.
        var unavailableRead = monitor.ReadMac(CancellationToken.None, Legacy, _ => false, AppleScript);
        fake.Reply(Sequence(await fake.Writes.Reader.ReadAsync()), available: false, ok: false);
        Assert.Equal("Legacy", (await unavailableRead).Item1?.Title);
        Assert.Equal(1, legacyCalls);
    }

    [Fact]
    public async Task StreamUpdatesWakeMediaMonitorWithoutMakingASnapshotRequest()
    {
        var fake = new FakeSession();
        var stream = new MacMediaStream(NullLogger.Instance, () => fake.Session);
        using var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance, stream);

        var get = stream.GetAsync();
        fake.Reply(Sequence(await fake.Writes.Reader.ReadAsync()));
        await get;
        Assert.False(monitor.ReadingDue);

        fake.Update("{\"title\":\"Track\"}");
        var deadline = DateTimeOffset.UtcNow.AddSeconds(1);
        while (!monitor.ReadingDue && DateTimeOffset.UtcNow < deadline) await Task.Delay(5);
        Assert.True(monitor.ReadingDue);
    }

    [Fact]
    public async Task ShutdownStopsTheOwnedSessionCancelsWaitersAndReturnsUnavailableAfterwards()
    {
        var fake = new FakeSession();
        var stream = new MacMediaStream(NullLogger.Instance, () => fake.Session);
        var pending = stream.GetAsync();
        await fake.Writes.Reader.ReadAsync();

        await stream.DisposeAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(1, fake.Stops);
        Assert.False(stream.Running);
        Assert.False((await stream.ReadAsync()).Available);
    }

    [Fact]
    public async Task LivePerlHostedHelperAnswersReadsAndStopsCleanlyOnMacOs()
    {
        if (!OperatingSystem.IsMacOS()) return;
        Assert.NotNull(MacMediaStream.StartInfo());
        // Also verify dladdr resolution works when BaseDirectory has no loose dylib (single-file publish path).
        var viaLoader = MacMediaStream.StartInfo(nativeSearchDirectories: "", baseDirectory: "/nonexistent");
        Assert.NotNull(viaLoader);
        Assert.EndsWith("/libPhoneBoxMedia.dylib", viaLoader!.ArgumentList[3], StringComparison.Ordinal);

        await using var stream = new MacMediaStream(NullLogger.Instance);
        var first = await stream.GetAsync();
        Assert.True(first.Available);
        Assert.NotNull(first.Json);
        using (var doc = JsonDocument.Parse(first.Json!))
            Assert.Contains(doc.RootElement.ValueKind, new[] { JsonValueKind.Null, JsonValueKind.Object });
        Assert.True(stream.Running);

        // Cached read and forced refresh reuse the single persistent helper.
        var cached = await stream.ReadAsync();
        Assert.True(cached.Available);
        var second = await stream.GetAsync();
        Assert.True(second.Available);
        Assert.True(stream.Running);

        await stream.DisposeAsync();
        Assert.False(stream.Running);
    }

    [Fact]
    public async Task MidSessionEofDropsSessionReconnectsAfterBackoffAndResetsBackoff()
    {
        long now = 1_000;
        var starts = 0;
        var first = new FakeSession();
        var second = new FakeSession();
        MacMediaStream.Session? NextSession() => ++starts switch
        {
            1 => first.Session,
            3 => second.Session,
            _ => null,
        };
        await using var stream = new MacMediaStream(NullLogger.Instance, NextSession, () => now);

        var initial = stream.GetAsync();
        first.Reply(Sequence(await first.Writes.Reader.ReadAsync()), "{\"title\":\"One\"}");
        var firstRead = await initial;
        Assert.True(firstRead.Available);
        Assert.Equal("{\"title\":\"One\"}", firstRead.Json);
        Assert.True(stream.Running);

        first.Close();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(1);
        while (stream.Running && DateTimeOffset.UtcNow < deadline) await Task.Delay(5);
        Assert.False(stream.Running);
        Assert.False(stream.Cached.Available);

        now = 2_999;
        Assert.False((await stream.GetAsync()).Available);
        Assert.Equal(1, starts);

        now = 3_000;
        Assert.False((await stream.GetAsync()).Available);
        Assert.Equal(2, starts);

        now = 6_999;
        Assert.False((await stream.GetAsync()).Available);
        Assert.Equal(2, starts);

        now = 7_000;
        var reconnected = stream.GetAsync();
        second.Reply(Sequence(await second.Writes.Reader.ReadAsync()), "{\"title\":\"Two\"}");
        var secondRead = await reconnected;
        Assert.True(secondRead.Available);
        Assert.Equal("{\"title\":\"Two\"}", secondRead.Json);
        Assert.Equal(3, starts);

        second.Close();
        deadline = DateTimeOffset.UtcNow.AddSeconds(1);
        while (stream.Running && DateTimeOffset.UtcNow < deadline) await Task.Delay(5);
        Assert.False(stream.Running);

        now = 8_999;
        Assert.False((await stream.GetAsync()).Available);
        Assert.Equal(3, starts);

        now = 9_000;
        Assert.False((await stream.GetAsync()).Available);
        Assert.Equal(4, starts);
    }

    [Fact]
    public async Task ControlMacSystemMediaUsesStreamWhenAvailableAndFallsBackToNowPlayingCliOnFailure()
    {
        var fake = new FakeSession();
        var stream = new MacMediaStream(NullLogger.Instance, () => fake.Session, cacheTtlMs: 0);
        using var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance, stream) { AppPosition = _ => null };

        var seed = monitor.ReadMac(CancellationToken.None);
        fake.Reply(Sequence(await fake.Writes.Reader.ReadAsync()),
            """{"title":"Track","bundleIdentifier":"com.apple.Music","playing":true}""");
        Assert.NotNull((await seed).Item1);

        var fallbacks = new List<(string Tool, string[] Args)>();
        string? RunFallback(string tool, string[] args) { fallbacks.Add((tool, args)); return ""; }

        var play = monitor.ControlMacSystemMedia("playpause", null, RunFallback);
        var playRequest = await fake.Writes.Reader.ReadAsync();
        using (var doc = JsonDocument.Parse(playRequest))
            Assert.Equal("playpause", doc.RootElement.GetProperty("command").GetString());
        fake.Reply(Sequence(playRequest), "{\"title\":\"Track\",\"playing\":false}");
        Assert.True(await play);
        Assert.Empty(fallbacks);

        var pauseFail = monitor.ControlMacSystemMedia("pause", null, RunFallback);
        var pauseRequest = await fake.Writes.Reader.ReadAsync();
        using (var doc = JsonDocument.Parse(pauseRequest))
            Assert.Equal("pause", doc.RootElement.GetProperty("command").GetString());
        fake.Reply(Sequence(pauseRequest), ok: false);
        Assert.False(await pauseFail);
        Assert.Empty(fallbacks);

        var seekFallback = monitor.ControlMacSystemMedia("seek", 12_500, RunFallback);
        var seekRequest = await fake.Writes.Reader.ReadAsync();
        using (var doc = JsonDocument.Parse(seekRequest))
        {
            Assert.Equal("seek", doc.RootElement.GetProperty("command").GetString());
            Assert.Equal(12_500, doc.RootElement.GetProperty("value").GetInt64());
        }
        fake.Reply(Sequence(seekRequest), available: false, ok: false);
        Assert.True(await seekFallback);
        Assert.Single(fallbacks);
        Assert.Equal("nowplaying-cli", fallbacks[0].Tool);
        Assert.Equal(["seek", "12.5"], fallbacks[0].Args);

        Assert.True(await monitor.ControlMacSystemMedia("pause", null, RunFallback));
        Assert.False(fake.Writes.Reader.TryRead(out _));
        Assert.Equal(2, fallbacks.Count);
        Assert.Equal("nowplaying-cli", fallbacks[1].Tool);
        Assert.Equal(["pause"], fallbacks[1].Args);
    }

    [Fact]
    public async Task ControlMacSystemMediaRejectsUnknownActionsAndDoesNotReplayAfterDispatch()
    {
        var fallbacks = new List<(string Tool, string[] Args)>();
        string? RunFallback(string tool, string[] args) { fallbacks.Add((tool, args)); return ""; }

        // Unknown actions and null seek return false without touching the stream, and dispatched controls never replay.
        var fake = new FakeSession();
        var stream = new MacMediaStream(NullLogger.Instance, () => fake.Session, cacheTtlMs: 0);
        using (var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance, stream) { AppPosition = _ => null })
        {
            var seed = monitor.ReadMac(CancellationToken.None);
            fake.Reply(Sequence(await fake.Writes.Reader.ReadAsync()),
                """{"title":"Track","bundleIdentifier":"com.apple.Music","playing":true}""");
            Assert.NotNull((await seed).Item1);

            Assert.False(await monitor.ControlMacSystemMedia("quit", null, RunFallback));
            Assert.False(await monitor.ControlMacSystemMedia("unknown", null, RunFallback));
            Assert.False(await monitor.ControlMacSystemMedia("seek", null, RunFallback));
            Assert.False(fake.Writes.Reader.TryRead(out _));
            Assert.Empty(fallbacks);

            // Stream stays available after rejected actions; helper dispatch followed by refresh failure returns ok without replay.
            var dispatched = monitor.ControlMacSystemMedia("next", null, RunFallback);
            var nextReq = await fake.Writes.Reader.ReadAsync();
            fake.Reply(Sequence(nextReq), available: false, ok: true);
            Assert.True(await dispatched);
            Assert.Empty(fallbacks);
        }

        // Mid-flight EOF after write must not replay the control via nowplaying-cli.
        var dropFake = new FakeSession();
        var dropStream = new MacMediaStream(NullLogger.Instance, () => dropFake.Session, cacheTtlMs: 0);
        using (var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance, dropStream) { AppPosition = _ => null })
        {
            var seed = monitor.ReadMac(CancellationToken.None);
            dropFake.Reply(Sequence(await dropFake.Writes.Reader.ReadAsync()),
                """{"title":"Track","bundleIdentifier":"com.apple.Music","playing":true}""");
            Assert.NotNull((await seed).Item1);

            var dropControl = monitor.ControlMacSystemMedia("playpause", null, RunFallback);
            await dropFake.Writes.Reader.ReadAsync();
            dropFake.Close();
            Assert.False(await dropControl);
            Assert.Empty(fallbacks);
        }

        // Reply timeout after write must not replay the control via nowplaying-cli.
        var silentFake = new FakeSession();
        var silentStream = new MacMediaStream(
            NullLogger.Instance, () => silentFake.Session, replyTimeout: TimeSpan.FromMilliseconds(50), cacheTtlMs: 0);
        using (var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance, silentStream) { AppPosition = _ => null })
        {
            var seed = monitor.ReadMac(CancellationToken.None);
            silentFake.Reply(Sequence(await silentFake.Writes.Reader.ReadAsync()),
                """{"title":"Track","bundleIdentifier":"com.apple.Music","playing":true}""");
            Assert.NotNull((await seed).Item1);

            var timeoutControl = monitor.ControlMacSystemMedia("playpause", null, RunFallback);
            await silentFake.Writes.Reader.ReadAsync();
            Assert.False(await timeoutControl);
            Assert.Empty(fallbacks);
        }

        // A write failure before dispatch safely falls back to nowplaying-cli.
        var readLines = Channel.CreateUnbounded<(bool End, string? Text)>();
        var writes = 0;
        var writeFailSession = new MacMediaStream.Session(
            async ct => (await readLines.Reader.ReadAsync(ct)) is { End: false } line ? line.Text : null,
            (line, ct) =>
            {
                if (Interlocked.Increment(ref writes) == 1)
                {
                    using var doc = JsonDocument.Parse(line);
                    var seq = doc.RootElement.GetProperty("sequence").GetInt64();
                    readLines.Writer.TryWrite((false,
                        $$$"""{"sequence":{{{seq}}},"available":true,"ok":true,"media":{"title":"Track","bundleIdentifier":"com.apple.Music","playing":true}}"""));
                    return Task.CompletedTask;
                }
                return Task.FromException(new IOException("broken pipe"));
            },
            _ => { readLines.Writer.TryWrite((true, null)); return Task.CompletedTask; });

        var failStream = new MacMediaStream(NullLogger.Instance, () => writeFailSession, cacheTtlMs: 0);
        using (var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance, failStream) { AppPosition = _ => null })
        {
            Assert.NotNull((await monitor.ReadMac(CancellationToken.None)).Item1);
            Assert.True(await monitor.ControlMacSystemMedia("playpause", null, RunFallback));
            Assert.Single(fallbacks);
            Assert.Equal("nowplaying-cli", fallbacks[0].Tool);
            Assert.Equal(["togglePlayPause"], fallbacks[0].Args);
        }
    }
}
