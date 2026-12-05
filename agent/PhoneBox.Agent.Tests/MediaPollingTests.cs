using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

// Now Playing on macOS and Linux is read by starting a tool (nowplaying-cli, playerctl, osascript); it is read every
// second only while a panel or a rule asks for it.
public sealed class MediaPollingTests
{
    [Fact]
    public void ReadsEverySecondOnlyWhileSomethingAskedRecently()
    {
        const long asked = 100_000;
        Assert.False(MediaMonitor.IsIdle(asked, asked));
        Assert.False(MediaMonitor.IsIdle(asked, asked + MediaMonitor.WantedForMs - 1));
        Assert.True(MediaMonitor.IsIdle(asked, asked + MediaMonitor.WantedForMs));
        Assert.True(MediaMonitor.IdlePoll > MediaMonitor.ActivePoll);
    }

    [Fact]
    public void AControlReadsAgainWhenTheLastReadingIsOldEvenIfSomethingJustAsked()
    {
        const long read = 100_000;
        Assert.False(MediaMonitor.IsStale(read, read + MediaMonitor.FreshForMs));
        Assert.True(MediaMonitor.IsStale(read, read + MediaMonitor.FreshForMs + 1));
        Assert.True(MediaMonitor.IsStale(long.MinValue / 2, read)); // never read yet
        Assert.True(MediaMonitor.FreshForMs < MediaMonitor.IdlePoll.TotalMilliseconds);
    }

    [Fact]
    public void TheFirstRequestAfterAQuietSpellReadsAtOnce()
    {
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance);
        Assert.False(monitor.ReadingDue);
        monitor.Snapshot(); // nobody had asked before: the panel must not wait out the idle interval
        Assert.True(monitor.ReadingDue);
        monitor.Snapshot(); // asked again at once: still one reading due, and the wake does not overflow
        Assert.True(monitor.ReadingDue);
    }

    [Fact]
    public void ThePanelsStateFrameDoesNotAskForReadings()
    {
        // #523: every panel on screen gets the state frame each second; it takes the last reading with Peek,
        // so only a widget that shows the media (GET /api/media) or a rule keeps the reader at ActivePoll
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance);
        for (var i = 0; i < 3; i++) Assert.Null(monitor.Peek());
        Assert.False(monitor.ReadingDue);
        monitor.Snapshot();
        Assert.True(monitor.ReadingDue);
    }

    [Fact]
    public async Task SnapshotWakesIdleMonitorForExactlyOneReading()
    {
        var playing = true;
        var reads = 0;
        using var polled = new SemaphoreSlim(0);
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance)
        {
            ActivePollInterval = TimeSpan.FromSeconds(30),
            IdlePollInterval = TimeSpan.FromSeconds(30),
            ReadPlatform = () =>
            {
                Interlocked.Increment(ref reads);
                var snap = new MediaSnapshot("Spotify", "Track", "Artist", "Album", Volatile.Read(ref playing), 10_000, 120_000, 0, true);
                polled.Release();
                return (snap, "");
            },
        };

        await monitor.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(await polled.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(1, Volatile.Read(ref reads));

            Volatile.Write(ref playing, false);
            monitor.Snapshot(); // wakes from idle for one reading
            monitor.Snapshot(); // already active: no extra wake or reading

            Assert.True(await polled.WaitAsync(TimeSpan.FromSeconds(5)));
            var deadline = DateTimeOffset.UtcNow.AddSeconds(2);
            while (monitor.Peek()?.Playing != false && DateTimeOffset.UtcNow < deadline) await Task.Delay(5);
            Assert.False(monitor.Peek()?.Playing);

            Assert.False(await polled.WaitAsync(TimeSpan.FromMilliseconds(150)));
            Assert.Equal(2, Volatile.Read(ref reads));
        }
        finally
        {
            await monitor.StopAsync(CancellationToken.None);
        }
    }
}
