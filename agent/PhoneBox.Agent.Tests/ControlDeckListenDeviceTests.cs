using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>#879: Listen to PC audio captures the output chosen on the computer, and the system output without a
/// choice. A chosen output that is not there sends nothing: it never falls back to another one.</summary>
public sealed class ControlDeckListenDeviceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "phonebox-listen-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public ControlDeckListenDeviceTests()
    {
        Directory.CreateDirectory(_dir);
        _path = Path.Combine(_dir, "config.json");
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private ConfigStore Store(string controls)
    {
        File.WriteAllText(_path, "{\"controls\":" + controls
            + ",\"pages\":[{\"id\":\"p\",\"enabled\":true,\"widgets\":[{\"id\":\"l\",\"type\":\"pc-listen\"}]}]}");
        return new ConfigStore(_path);
    }

    private sealed class Native : IDeckNative
    {
        public readonly List<string?> Captured = [];
        public bool Missing;
        public Action? BetweenPackets;
        public async IAsyncEnumerable<DeckAudioPacket> Listen([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await foreach (var p in Listen("", ct)) yield return p;
        }
        public async IAsyncEnumerable<DeckAudioPacket> Listen(string? device, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            Captured.Add(device);
            await Task.CompletedTask;
            if (Missing) throw new ListenDeviceUnavailableException();
            yield return new(48000, 2, 32, "IeeeFloat", "first");
            BetweenPackets?.Invoke();
            yield return new(48000, 2, 32, "IeeeFloat", "second");
        }
        public DeckAudio Audio() => new(true, null, [], [], null);
        public bool Device(string id, int? volume, bool? muted, int? channel = null) => true;
        public bool Session(string id, int? volume, bool? muted) => true;
        public bool DefaultDevice(string id, int? role = null) => true;
        public IReadOnlyList<DeckMonitor> Monitors() => [];
        public bool Brightness(string id, int value) => true;
        public IReadOnlyList<DeckItem> PowerPlans() => [];
        public Task<bool> PlatformAction(string kind, string target, string? argument, int value, CancellationToken ct) => Task.FromResult(true);
        public Task<IReadOnlyList<DeckMedia>> Media(CancellationToken ct) => Task.FromResult<IReadOnlyList<DeckMedia>>([]);
        public Task<bool> MediaAction(string id, string action, long value, CancellationToken ct) => Task.FromResult(true);
        public void Play(string id, string file, string? device, int volume) { }
        public void StopSound(string? id) { }
        public IReadOnlyList<DeckItem> MidiPorts() => [];
        public void Midi(int port, string message, int value) { }
        public void Dispose() { }
    }

    private static async Task<(int Status, string Body)> Listen(ControlDeck deck)
    {
        var context = new DefaultHttpContext();
        var body = new MemoryStream();
        context.Response.Body = body;
        await deck.Listen(null, ListenTestConfig.Widget, context.Response, CancellationToken.None);
        return (context.Response.StatusCode, System.Text.Encoding.UTF8.GetString(body.ToArray()));
    }

    [Theory]
    [InlineData("""{"allowListening":true}""", "")]
    [InlineData("""{"allowListening":true,"listenDevice":"  {0.0.0.00000000}.{cable}  "}""", "{0.0.0.00000000}.{cable}")]
    // a hand-edited value that is not text is no choice
    [InlineData("""{"allowListening":true,"listenDevice":7}""", "")]
    [InlineData("""{"allowListening":true,"listenDevice":null}""", "")]
    public async Task TheChosenOutputIsCaptured(string controls, string expected)
    {
        if (!OperatingSystem.IsWindows()) return; // listening is Windows only
        var native = new Native();
        using var deck = new ControlDeck(Store(controls), native, NullLogger<ControlDeck>.Instance);
        var (status, body) = await Listen(deck);
        Assert.Equal(200, status);
        Assert.Equal(expected, Assert.Single(native.Captured));
        Assert.Contains("second", body);
    }

    [Fact]
    public async Task AChosenOutputThatIsNotThereSendsNothing()
    {
        if (!OperatingSystem.IsWindows()) return;
        var native = new Native { Missing = true };
        using var deck = new ControlDeck(Store("""{"allowListening":true,"listenDevice":"gone"}"""), native, NullLogger<ControlDeck>.Instance);
        var (status, body) = await Listen(deck);
        Assert.Equal(503, status);
        Assert.Equal("", body);
        Assert.Equal("gone", Assert.Single(native.Captured));
    }

    [Fact]
    public async Task ChangingTheOutputEndsTheRunningStream()
    {
        if (!OperatingSystem.IsWindows()) return;
        var store = Store("""{"allowListening":true,"listenDevice":"one"}""");
        var native = new Native();
        native.BetweenPackets = () => store.Get().Controls.ListenDevice = "two";
        using var deck = new ControlDeck(store, native, NullLogger<ControlDeck>.Instance);
        var (_, body) = await Listen(deck);
        Assert.Contains("first", body);
        Assert.DoesNotContain("second", body);
    }

    [Fact]
    public async Task AnOverlongIdIsKeptSoItFailsInsteadOfBecomingTheDefaultOutput()
    {
        var id = new string('x', 600);
        var store = Store("{\"allowListening\":true,\"listenDevice\":\"" + id + "\"}");
        Assert.Equal(id, store.Get().Controls.ListenDevice);
        if (!OperatingSystem.IsWindows()) return;
        var native = new Native { Missing = true };
        using var deck = new ControlDeck(store, native, NullLogger<ControlDeck>.Instance);
        Assert.Equal(503, (await Listen(deck)).Status);
        Assert.Equal(id, Assert.Single(native.Captured));
    }

    [Fact]
    public void AChosenOutputThatFailsWhileStartingIsUnavailable()
    {
        var gone = new System.Runtime.InteropServices.COMException("device invalidated");
        var ex = Assert.Throws<ListenDeviceUnavailableException>(() => ListenStartup.Step<int>("cable", () => throw gone));
        Assert.Same(gone, ex.InnerException);
        Assert.Equal(1, ListenStartup.Step("cable", () => 1));
    }

    [Fact]
    public void TheDefaultOutputAndACancelKeepTheirOwnErrors()
    {
        Assert.Throws<InvalidOperationException>(() => ListenStartup.Step<int>("", () => throw new InvalidOperationException()));
        Assert.Throws<OperationCanceledException>(() => ListenStartup.Step<int>("cable", () => throw new OperationCanceledException()));
    }

    [Fact]
    public async Task LinuxDoesNotReadTheWindowsChoice()
    {
        if (!OperatingSystem.IsLinux()) return;
        var native = new Native();
        using var deck = new ControlDeck(Store("""{"linuxListening":true,"listenDevice":"{windows-id}"}"""), native, NullLogger<ControlDeck>.Instance);
        Assert.Equal(200, (await Listen(deck)).Status);
        Assert.Equal("", Assert.Single(native.Captured));
    }

    [Fact]
    public async Task ThePhoneDoesNotGetTheChosenOutput()
    {
        var store = Store("""{"allowListening":true,"listenDevice":"{secret-endpoint}"}""");
        using var deck = new ControlDeck(store, new Native(), NullLogger<ControlDeck>.Instance);
        // the controls state is what the phone reads
        Assert.DoesNotContain("secret-endpoint", JsonSerializer.Serialize(await deck.Snapshot(default)));
        Assert.DoesNotContain("secret-endpoint", JsonSerializer.Serialize(store.Get().ToPublic()));
    }
}
