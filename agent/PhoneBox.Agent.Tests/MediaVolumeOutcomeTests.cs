using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

// The Now Playing volume row: a per-widget gate, and a tri-state result so a failed app write never changes master.
public class MediaVolumeGateTests
{
    private static AgentConfig ConfigWith(bool enabled, bool? volume)
    {
        var w = new WidgetConfig { Type = "media" };
        if (volume is { } v) w.Set("volume", v);
        return new AgentConfig { Pages = [new PageConfig { Id = "p", Enabled = enabled, Widgets = [w] }] };
    }

    [Fact]
    public void AppVolumeIsOffUntilTheWidgetOptsIn() =>
        Assert.False(ControlDeck.MediaVolumeAllowed(ConfigWith(true, null)));

    [Fact]
    public void TheOptionTurnsItOn() =>
        Assert.True(ControlDeck.MediaVolumeAllowed(ConfigWith(true, true)));

    [Fact]
    public void FalseKeepsItOff() =>
        Assert.False(ControlDeck.MediaVolumeAllowed(ConfigWith(true, false)));

    [Fact]
    public void ADisabledPageDoesNot() =>
        Assert.False(ControlDeck.MediaVolumeAllowed(ConfigWith(false, true)));

    [Fact]
    public void PublisherWordsDoNotSelectAnotherApp()
    {
        var words = ControlDeck.IdWords("Contoso.Music_123!App");
        Assert.DoesNotContain("contoso", words);
        Assert.Contains("contoso.music", words);
        Assert.Contains("music", words);
    }

    [Fact]
    public void VlcStillMatches() => Assert.Contains("vlc", ControlDeck.IdWords("VideoLAN.VLC"));
}

public class MediaVolumeWriteTests : IDisposable
{
    private sealed class Native : IDeckNative
    {
        public DeckAudio? Next;
        public bool SessionOk = true;
        public bool ThrowOnReadback;
        public int AudioCalls;
        public readonly List<(string Id, int? Volume, bool? Muted)> Writes = [];

        public DeckAudio Audio()
        {
            AudioCalls++;
            if (ThrowOnReadback && AudioCalls > 1) throw new InvalidOperationException("readback");
            return Next ?? new DeckAudio(true, null, [], [], null);
        }

        public bool Session(string id, int? volume, bool? muted)
        {
            Writes.Add((id, volume, muted));
            if (!SessionOk) return false;
            if (Next is { } a)
                Next = a with { Sessions = a.Sessions.Select(s => s.Id == id ? s with { Volume = volume ?? s.Volume, Muted = muted ?? s.Muted } : s).ToList() };
            return true;
        }
        public bool Device(string id, int? volume, bool? muted, int? channel = null) => true;
        public bool DefaultDevice(string id, int? role = null) => true;
        public IReadOnlyList<DeckMonitor> Monitors() => [];
        public bool Brightness(string id, int value) => false;
        public IReadOnlyList<DeckItem> PowerPlans() => [];
        public Task<bool> PlatformAction(string kind, string target, string? argument, int value, CancellationToken ct) => Task.FromResult(true);
        public Task<IReadOnlyList<DeckMedia>> Media(CancellationToken ct) => Task.FromResult<IReadOnlyList<DeckMedia>>([]);
        public Task<bool> MediaAction(string id, string action, long value, CancellationToken ct) => Task.FromResult(true);
        public void Play(string id, string file, string? device, int volume) { }
        public void StopSound(string? id) { }
        public IReadOnlyList<DeckItem> MidiPorts() => [];
        public void Midi(int port, string message, int value) { }
        public async IAsyncEnumerable<DeckAudioPacket> Listen([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask;
            yield break;
        }
        public void Dispose() { }
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "phonebox-media-volume-" + Guid.NewGuid().ToString("N"));
    private readonly Native _native = new();

    public MediaVolumeWriteTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "config.json"), "{}");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private ControlDeck Deck() => new(new ConfigStore(Path.Combine(_dir, "config.json")), _native, NullLogger<ControlDeck>.Instance);

    private static MediaSnapshot Chrome() =>
        new("Chrome", "Song", "Artist", "Album", true, 0, 1000, 0, true) { SourceId = "Chrome" };

    private static DeckAudio WithChrome() =>
        new(true, null, [], [new DeckSession("chrome", "Google Chrome", 100, "dev", 50, false, 0, "chrome")], null);

    [Fact]
    public void NoSessionIsNotAFailedWrite()
    {
        _native.Next = new DeckAudio(true, null, [], [], null);
        using var deck = Deck();
        Assert.Equal(MediaVolumeOutcome.NoSession, deck.SetMediaAppVolume(Chrome(), 40, null).Outcome);
    }

    [Fact]
    public void ARefusedWriteIsFailed()
    {
        _native.Next = WithChrome();
        _native.SessionOk = false;
        using var deck = Deck();
        Assert.Equal(MediaVolumeOutcome.Failed, deck.SetMediaAppVolume(Chrome(), 40, null).Outcome);
    }

    [Fact]
    public void AnAppliedWriteReturnsTheNewVolume()
    {
        _native.Next = WithChrome();
        using var deck = Deck();
        var result = deck.SetMediaAppVolume(Chrome(), 40, null);
        Assert.Equal(MediaVolumeOutcome.Applied, result.Outcome);
        Assert.Equal(40, result.Audio?.Volume);
    }

    [Fact]
    public void AReadbackFailureAfterAWriteStaysApplied()
    {
        _native.Next = WithChrome();
        _native.ThrowOnReadback = true;
        using var deck = Deck();
        var result = deck.SetMediaAppVolume(Chrome(), 40, null);
        Assert.Equal(MediaVolumeOutcome.Applied, result.Outcome);
        Assert.Equal(40, result.Audio?.Volume);
    }
}
