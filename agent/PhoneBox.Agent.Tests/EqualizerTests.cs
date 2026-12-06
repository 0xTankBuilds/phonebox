using System.Text.Json;
using System.Diagnostics;
using PhoneBox.Agent;
using Xunit;

/// <summary>The ten-band equalizer against a fake sound server (never the real PipeWire or the user's default output).</summary>
public sealed class EqualizerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "phonebox-eq-" + Guid.NewGuid().ToString("N"));
    public EqualizerTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    /// <summary>Plays the part of pipewire, pw-dump, pw-cli and pactl; the sink exists once "pipewire" was started.</summary>
    private sealed class FakeSystem(params string[] missing) : IEqualizerSystem
    {
        public static readonly string Dump = """[{"id":7,"type":"PipeWire:Interface:Client","info":{}},{"id":42,"type":"PipeWire:Interface:Node","info":{"props":{"node.name":"phonebox_eq_sink"}}}]""";
        public readonly List<string> Calls = [];
        public bool SinkUp;
        public string DefaultSink = "alsa_output.speakers";
        public int? SpawnedPid;
        public long Start = 777;
        public bool NoDefault;      // pactl cannot say which output is the default
        public bool FailRoute;      // selecting the equalizer's sink fails
        public bool FailRestore;    // selecting any other output fails
        public string[] Sinks = ["alsa_output.speakers", "alsa_output.headphones"];
        /// <summary>Called when pw-dump is asked, so a test can act while the equalizer is busy.</summary>
        public Action? OnDump;
        /// <summary>Called when the chain is spawned.</summary>
        public Action? OnSpawn;
        public bool Has(string tool) => !missing.Contains(tool);
        public string? Run(string tool, params string[] args)
        {
            Calls.Add(tool + " " + string.Join(' ', args));
            if (tool == "pw-dump") { OnDump?.Invoke(); return SinkUp ? Dump : "[]"; }
            if (tool == "pactl" && args is ["get-default-sink"]) return NoDefault ? "" : DefaultSink + "\n";
            if (tool == "pactl" && args is ["list", "short", "sinks"]) return string.Join('\n', Sinks.Select((n, i) => $"{i}\t{n}\tPipeWire\ts32le 2ch 48000Hz\tRUNNING"));
            if (tool == "pactl" && args is ["set-default-sink", var name])
            {
                if (name == AudioEqualizer.SinkName ? FailRoute : FailRestore) return null;
                DefaultSink = name;
            }
            return "";
        }
        public int? Spawn(string tool, params string[] args) { Calls.Add("spawn " + tool + " " + string.Join(' ', args)); SinkUp = true; OnSpawn?.Invoke(); return SpawnedPid = 4242; }
        // the same pid with another start time is another process that took the number
        public bool IsOurs(int pid, string config, long? startTime) => SinkUp && pid == SpawnedPid && (startTime is null || startTime == Start);
        public long? StartTime(int pid) => pid == SpawnedPid ? Start : null;
        /// <summary>How long a killed chain keeps going before it is gone, like a real process asked to stop.</summary>
        public int LingerMs;
        public void Kill(int pid)
        {
            Calls.Add("kill " + pid);
            if (LingerMs == 0) SinkUp = false;
            else Task.Delay(LingerMs).ContinueWith(_ => SinkUp = false);
        }
    }

    // the periodic look at the sound server runs at once here, so State() answers from a fresh look like before
    private AudioEqualizer Make(FakeSystem system) => new(system, _dir, () => 1_000_000, work => work());

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3.2, 3)]
    [InlineData(3.3, 3.5)]
    [InlineData(20, 12)]
    [InlineData(-20, -12)]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 0)]
    public void GainsAreKeptInHalfDecibelStepsWithinTheLimit(double given, double expected) =>
        Assert.Equal(expected, AudioEqualizer.Clamp(given));

    [Fact]
    public void FindsTheEqualizersNodeInAPipewireDump()
    {
        Assert.Equal(AudioEqualizer.SinkName, "phonebox_eq_sink");
        Assert.Equal(42, AudioEqualizer.NodeIdIn(FakeSystem.Dump));
        Assert.Null(AudioEqualizer.NodeIdIn("""[{"id":5,"type":"PipeWire:Interface:Node","info":{"props":{"node.name":"other"}}}]"""));
        Assert.Null(AudioEqualizer.NodeIdIn("not json"));
    }

    [Fact]
    public void TheLiveParametersSetEveryBandOnBothChannels()
    {
        var text = AudioEqualizer.ParamsFor([0, 0, 4, 0, 0, 0, 0, 0, 0, -12.5 + 0.5]);
        Assert.StartsWith("{ params = [", text);
        Assert.Contains("\"eqL2:Gain\" 4.0", text);
        Assert.Contains("\"eqR2:Gain\" 4.0", text);
        Assert.Contains("\"eqR9:Gain\" -12.0", text);
        Assert.Equal(20, text.Split("\"eq").Length - 1);
    }

    [Fact]
    public void TheChainConfigurationHasTenBandsPerChannelAndThePlaybackTarget()
    {
        var conf = AudioEqualizer.BuildConfig([0, 0, 3, 0, 0, 0, 0, 0, 0, 0], "alsa_output.speakers");
        Assert.Equal(20, conf.Split("label = bq_peaking").Length - 1);
        Assert.Contains("\"Freq\" = 125 \"Q\" = 1.41 \"Gain\" = 3.0", conf);
        Assert.Contains($"node.name = \"{AudioEqualizer.SinkName}\" media.class = Audio/Sink", conf);
        Assert.Contains("target.object = \"alsa_output.speakers\"", conf);
        Assert.DoesNotContain("target.object", AudioEqualizer.BuildConfig(new double[10], null));
    }

    [Fact]
    public void WithoutPipewireToolsTheEqualizerSaysSo()
    {
        var eq = Make(new FakeSystem("pw-cli"));
        var state = eq.State();
        Assert.False(state.Available);
        Assert.False(state.Enabled);
        Assert.NotNull(state.Error);
        Assert.False(eq.Enable());
        Assert.False(eq.SetBand(0, 3));
    }

    [Fact]
    public void AnEqualizerAlreadyRunningIsReportedOnAtTheFirstLook()
    {
        if (!OperatingSystem.IsLinux()) return;
        var eq = Make(new FakeSystem { SinkUp = true });
        Assert.True(eq.State().Enabled);
        Assert.False(Make(new FakeSystem()).State().Enabled);
    }

    [Fact]
    public void TurningItOnStartsTheChainPlaysIntoThePreviousOutputAndMakesItTheDefault()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem();
        var eq = Make(system);
        Assert.True(eq.Enable());
        Assert.Contains($"spawn pipewire -c {eq.ConfigPath}", system.Calls);
        Assert.Contains("target.object = \"alsa_output.speakers\"", File.ReadAllText(eq.ConfigPath));
        Assert.Equal(AudioEqualizer.SinkName, system.DefaultSink);
        Assert.True(eq.State().Enabled);
    }

    [Fact]
    public void TurningItOffGivesTheOutputBackAndStopsOnlyItsOwnProcess()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem();
        var eq = Make(system);
        Assert.True(eq.Enable());
        Assert.True(eq.Disable());
        Assert.Equal("alsa_output.speakers", system.DefaultSink);
        Assert.Contains("kill 4242", system.Calls);
    }

    [Fact]
    public void AFaderMovesWhileTheSoundPlaysAndTheCurveSurvivesARestart()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem();
        var eq = Make(system);
        Assert.True(eq.Enable());
        system.Calls.Clear();
        Assert.True(eq.SetBand(5, 6.2));
        Assert.Single(system.Calls, c => c.StartsWith("pw-cli s 42 Props") && c.Contains("\"eqL5:Gain\" 6.0"));
        Assert.Equal(6.0, eq.State().Gains[5]);
        Assert.Equal(6.0, Make(system).State().Gains[5]); // read back from the saved file
        Assert.True(eq.Reset());
        Assert.All(eq.State().Gains, g => Assert.Equal(0, g));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public void ABandThatDoesNotExistIsRefused(int band)
    {
        var eq = Make(new FakeSystem());
        Assert.False(eq.SetBand(band, 3));
    }

    [Fact]
    public void AFaderMovedBeforeTheEqualizerIsOnIsKeptForWhenItStarts()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem();
        var eq = Make(system);
        Assert.True(eq.SetBand(2, 4));
        Assert.DoesNotContain(system.Calls, c => c.StartsWith("pw-cli"));
        Assert.True(eq.Enable());
        Assert.Contains("\"Gain\" = 4.0", File.ReadAllText(eq.ConfigPath));
    }

    [Fact]
    public void RestoringAfterARestartStartsTheChainOnlyIfItWasOn()
    {
        if (!OperatingSystem.IsLinux()) return;
        var first = new FakeSystem();
        Assert.True(Make(first).Enable());
        var later = new FakeSystem { DefaultSink = "alsa_output.speakers" }; // a new sound server: no sink yet
        Make(later).RestoreIfWanted();
        Assert.Contains(later.Calls, c => c.StartsWith("spawn pipewire"));

        var off = new FakeSystem();
        var eq = Make(off); Assert.True(eq.Disable()); // saved as off
        var after = new FakeSystem();
        Make(after).RestoreIfWanted();
        Assert.DoesNotContain(after.Calls, c => c.StartsWith("spawn"));
    }

    [Fact]
    public void TheStateIsNotHeldUpByAStartInProgress()
    {
        if (!OperatingSystem.IsLinux()) return;
        // pw-dump hangs while the chain starts: a snapshot of the controls must still answer at once
        using var release = new ManualResetEventSlim();
        using var inDump = new ManualResetEventSlim();
        var system = new FakeSystem { OnDump = () => { inDump.Set(); release.Wait(15000); } };
        var eq = new AudioEqualizer(system, _dir, () => 1_000_000); // the real background look
        // dedicated threads: a blocked start must not compete with the snapshot for a pool thread on a busy machine
        var start = Task.Factory.StartNew(() => eq.Enable(), TaskCreationOptions.LongRunning);
        Assert.True(inDump.Wait(10000));
        var state = Task.Factory.StartNew(() => eq.State(), TaskCreationOptions.LongRunning);
        Assert.True(state.Wait(4000), "State() waited for the start");
        Assert.True(state.Result.Available);
        release.Set();
        Assert.True(start.Wait(15000));
    }

    [Fact]
    public void AStartThatIsNeverConfirmedGivesUpAfterOneDeadlineAndStopsItsChain()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem();
        system.OnSpawn = () => system.SinkUp = false; // the chain starts but the sink never appears
        var eq = Make(system);
        var clock = Stopwatch.StartNew();
        Assert.False(eq.Enable());
        Assert.InRange(clock.ElapsedMilliseconds, 2500, 8000);
        Assert.Contains("kill 4242", system.Calls);
        Assert.NotEqual(AudioEqualizer.SinkName, system.DefaultSink);
        Assert.False(eq.State().Enabled);
    }

    [Fact]
    public void ARequestCancelledDuringTheStartStopsTheChainAndLeavesTheOutputAlone()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var cts = new CancellationTokenSource();
        var system = new FakeSystem();
        system.OnSpawn = () => cts.Cancel(); // the phone gave up while the chain was starting
        var eq = Make(system);
        Assert.False(eq.Enable(cts.Token));
        Assert.Contains("kill 4242", system.Calls);
        Assert.Equal("alsa_output.speakers", system.DefaultSink); // never made the default
        Assert.False(eq.State().Enabled);
        Assert.False(JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, "equalizer.json"))).RootElement.GetProperty("Enabled").GetBoolean());
    }

    [Fact]
    public void TurningOffWaitsForTheChainToGoSoTurningOnStartsANewOne()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem { LingerMs = 300 };
        var eq = Make(system);
        Assert.True(eq.Enable());
        Assert.True(eq.Disable());
        Assert.False(system.SinkUp, "turned off while the old chain was still there");
        Assert.True(eq.Enable());
        Assert.Equal(2, system.Calls.Count(c => c.StartsWith("spawn ")));
    }

    [Fact]
    public void ARecycledProcessIdIsNeverKilled()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem();
        var eq = Make(system);
        Assert.True(eq.Enable());
        Assert.Equal(777, JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, "equalizer.json"))).RootElement.GetProperty("PidStart").GetInt64());
        system.Start = 999; // our chain is gone and another process now has the number
        system.Calls.Clear();
        Assert.True(eq.Disable());
        Assert.DoesNotContain(system.Calls, c => c.StartsWith("kill"));
    }

    [Theory]
    [InlineData("pipewire\0-c\0/data/equalizer.conf\0", true)]
    [InlineData("/usr/bin/pipewire\0-c\0/data/equalizer.conf\0", true)]
    [InlineData("vim\0/data/equalizer.conf\0", false)]
    [InlineData("pipewire\0-c\0/data/equalizer.conf.bak\0", false)]
    [InlineData("pipewire\0-c\0/other/equalizer.conf\0", false)]
    [InlineData("pipewire\0--config\0/data/equalizer.conf\0", false)]
    [InlineData("pipewire-pulse\0-c\0/data/equalizer.conf\0", false)]
    [InlineData("", false)]
    public void OnlyThePipewireChainRunWithTheExactConfigurationIsOurs(string cmdline, bool ours) =>
        Assert.Equal(ours, RealEqualizerSystem.CommandLineIsOurs(cmdline, "/data/equalizer.conf"));

    [Theory]
    [InlineData("4242 (pipewire) S 1 4242 4242 0 -1 4194560 100 0 0 0 1 1 0 0 20 0 3 0 987654 1000 100", 987654L)]
    [InlineData("4242 (my (odd) name) S 1 4242 4242 0 -1 4194560 100 0 0 0 1 1 0 0 20 0 3 0 55 1000 100", 55L)]
    [InlineData("garbage", null)]
    [InlineData("4242 (x) S 1 2", null)]
    public void TheStartTimeIsFieldTwentyTwoOfProcStat(string stat, long? expected) =>
        Assert.Equal(expected, RealEqualizerSystem.StartTicksIn(stat));

    [Fact]
    public void AnOffCommandThatArrivesWhileRestoringIsNotOverwritten()
    {
        if (!OperatingSystem.IsLinux()) return;
        var first = new FakeSystem();
        Assert.True(Make(first).Enable()); // saved as on
        var later = new FakeSystem { DefaultSink = "alsa_output.speakers" }; // a new sound server: no sink yet
        var eq = Make(later);
        Task? off = null;
        later.OnDump = () => { off ??= Task.Factory.StartNew(() => eq.Disable(), TaskCreationOptions.LongRunning); Thread.Sleep(200); }; // the off command comes in during the restore
        eq.RestoreIfWanted();
        Assert.NotNull(off);
        Assert.True(off!.Wait(15000));
        Assert.False(JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, "equalizer.json"))).RootElement.GetProperty("Enabled").GetBoolean());
        Assert.False(eq.State().Enabled);
    }

    // a killed child can stay a zombie until it is reaped, and /proc/<pid> can vanish between two reads
    private static bool Alive(int pid)
    {
        try { return !File.ReadAllText($"/proc/{pid}/stat").Contains(") Z"); }
        catch { return false; }
    }

    [Fact]
    public void AChainKeepsItsOutputPipesAndSurvivesWritingToThem()
    {
        if (!OperatingSystem.IsLinux() || Sh.Which("sh") is null) return;
        var system = new RealEqualizerSystem();
        // writes to stdout and stderr after the equalizer returned: with the pipes closed that is a SIGPIPE
        var pid = system.Spawn("sh", "-c", "sleep 0.3; echo out; echo err >&2; sleep 30");
        Assert.NotNull(pid);
        try
        {
            Thread.Sleep(1000);
            Assert.True(Alive(pid!.Value), "the chain died when it wrote to its pipes");
        }
        finally { system.Kill(pid!.Value); }
        Assert.True(SpinWait.SpinUntil(() => !Alive(pid!.Value), 5000), "Kill did not stop the chain");
    }

    [Fact]
    public void WithoutAKnownOutputNothingStartsAndTheDefaultIsLeftAlone()
    {
        if (!OperatingSystem.IsLinux()) return;
        // playback pinned to no output could be routed into the equalizer's own sink and feed back
        var system = new FakeSystem { NoDefault = true };
        var eq = Make(system);
        Assert.False(eq.Enable());
        Assert.DoesNotContain(system.Calls, c => c.StartsWith("spawn"));
        Assert.DoesNotContain(system.Calls, c => c.StartsWith("pactl set-default-sink"));
        Assert.False(eq.State().Enabled);
    }

    [Fact]
    public void WhenTheEqualizersSinkIsAlreadyTheDefaultTheLastKnownOutputIsUsed()
    {
        if (!OperatingSystem.IsLinux()) return;
        var first = new FakeSystem();
        Assert.True(Make(first).Enable()); // remembers alsa_output.speakers
        var later = new FakeSystem { DefaultSink = AudioEqualizer.SinkName }; // the chain died, the default still points at it
        var eq = Make(later);
        Assert.True(eq.Enable());
        Assert.Contains("target.object = \"alsa_output.speakers\"", File.ReadAllText(eq.ConfigPath));
    }

    [Fact]
    public void IfTheOutputDoesNotSwitchTheStartIsUndoneAndNotReportedAsOn()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem { FailRoute = true };
        var eq = Make(system);
        Assert.False(eq.Enable());
        Assert.Contains("kill 4242", system.Calls);
        Assert.Equal("alsa_output.speakers", system.DefaultSink);
        Assert.False(eq.State().Enabled);
        Assert.False(JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, "equalizer.json"))).RootElement.GetProperty("Enabled").GetBoolean());
    }

    [Fact]
    public void IfTheOutputIsThereButCannotBeRestoredTheEqualizerStaysOnToTryAgain()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem();
        var eq = Make(system);
        Assert.True(eq.Enable());
        system.FailRestore = true; // alsa_output.speakers is listed but selecting it fails
        system.Calls.Clear();
        Assert.False(eq.Disable());
        Assert.DoesNotContain(system.Calls, c => c.StartsWith("kill"));
        Assert.True(eq.State().Enabled);
        system.FailRestore = false;
        Assert.True(eq.Disable()); // and it works once the output can be selected
        Assert.Contains("kill 4242", system.Calls);
    }

    [Fact]
    public void AnOutputThatIsGoneCannotBeRestoredButTheEqualizerStillTurnsOff()
    {
        if (!OperatingSystem.IsLinux()) return;
        var system = new FakeSystem();
        var eq = Make(system);
        Assert.True(eq.Enable());
        system.FailRestore = true;
        system.Sinks = ["alsa_output.headphones"]; // the speakers were unplugged
        Assert.True(eq.Disable());
        Assert.Contains("kill 4242", system.Calls);
        Assert.False(eq.State().Enabled);
    }
}
