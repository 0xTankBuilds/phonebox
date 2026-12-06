using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>What the phone's Equalizer widget shows.</summary>
public sealed record EqualizerState(bool Available, bool Enabled, string? Error, IReadOnlyList<int> Freqs, IReadOnlyList<double> Gains, double Limit);

/// <summary>The tools the equalizer drives, so a test can run it without touching the real sound server.</summary>
internal interface IEqualizerSystem
{
    bool Has(string tool);
    /// <summary>Standard output of a finished tool, or null when it is missing, fails or takes too long.</summary>
    string? Run(string tool, params string[] args);
    /// <summary>Starts a long-running tool and returns its process id, or null when it did not start.</summary>
    int? Spawn(string tool, params string[] args);
    /// <summary>Whether the process with this id is the equalizer's own chain: the pipewire program started with exactly
    /// this configuration file and, when known, the start time recorded at spawn (a recycled id is another process).</summary>
    bool IsOurs(int pid, string configPath, long? startTime);
    /// <summary>The process's start time (an opaque number that does not change while it runs), or null when unknown.</summary>
    long? StartTime(int pid);
    void Kill(int pid);
}

internal sealed class RealEqualizerSystem : IEqualizerSystem
{
#if WINDOWS
    // Linux only: Sh lives in Unix/, which the Windows build leaves out, and State() says "unavailable" before any tool is used
    public bool Has(string tool) => false;
    public string? Run(string tool, params string[] args) => null;
    public int? Spawn(string tool, params string[] args) => null;
    public bool IsOurs(int pid, string configPath, long? startTime) => false;
    public long? StartTime(int pid) => null;
    public void Kill(int pid) { }
#else
    // The processes this agent started, kept for as long as they run: disposing a Process closes its pipes, and a chain
    // that writes to a closed pipe can be killed by SIGPIPE.
    private readonly ConcurrentDictionary<int, Process> _children = new();

    public bool Has(string tool) => Sh.Which(tool) is not null;
    public string? Run(string tool, params string[] args) => Sh.RunWithTimeout(3000, tool, args);

    public int? Spawn(string tool, params string[] args)
    {
        if (Sh.Which(tool) is not { } path) return null;
        Process? process = null;
        var pid = 0; // read once: the exit handler may dispose the process at any moment after it starts
        try
        {
            var psi = new ProcessStartInfo(path) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
                RedirectStandardError = true, WorkingDirectory = AppPaths.NeutralCwd };
            foreach (var a in args) psi.ArgumentList.Add(a);
            process = Process.Start(psi);
            if (process is null) return null;
            var id = pid = process.Id;
            _children[id] = process; // before the exit handler can look for it
            // nobody reads these pipes: the sound server's chatter must not fill them and stall it
            process.OutputDataReceived += static (_, _) => { };
            process.ErrorDataReceived += static (_, _) => { };
            process.BeginOutputReadLine(); process.BeginErrorReadLine();
            // the handler is there before the events are on, and the pipes are set up before it can dispose the process
            process.Exited += (_, _) => Release(id);
            process.EnableRaisingEvents = true;
            // it may have exited before the events were on; if the handler already released it there is nothing left to do
            try { if (process.HasExited) Release(id); } catch (InvalidOperationException) { }
            return id;
        }
        catch
        {
            try { process?.Kill(); } catch { }
            if (process is not null) { _children.TryRemove(pid, out _); process.Dispose(); }
            return null;
        }
    }

    private void Release(int id) { if (_children.TryRemove(id, out var done)) done.Dispose(); }

    public bool IsOurs(int pid, string configPath, long? startTime)
    {
        try
        {
            if (!CommandLineIsOurs(File.ReadAllText($"/proc/{pid}/cmdline"), configPath)) return false;
            return startTime is not { } wanted || StartTime(pid) == wanted;
        }
        catch { return false; }
    }

    public long? StartTime(int pid)
    {
        try { return StartTicksIn(File.ReadAllText($"/proc/{pid}/stat")); }
        catch { return null; }
    }

    public void Kill(int pid)
    {
        try
        {
            if (_children.TryGetValue(pid, out var child)) child.Kill();
            else Process.GetProcessById(pid).Kill();
        }
        catch { }
    }
#endif

    /// <summary>Whether a /proc cmdline (arguments separated by NUL) is the pipewire program run with exactly
    /// <c>-c configPath</c>: the program's name and the whole path, not a substring of any process that mentions the file.</summary>
    internal static bool CommandLineIsOurs(string cmdline, string configPath)
    {
        var args = cmdline.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (args.Length < 3 || Path.GetFileName(args[0]) != "pipewire") return false;
        for (var i = 1; i + 1 < args.Length; i++)
            if (args[i] == "-c" && args[i + 1] == configPath) return true;
        return false;
    }

    /// <summary>The start time (field 22, in clock ticks since boot) of a /proc/pid/stat line. The command name is the
    /// second field and may hold spaces and parentheses, so the fields are counted from the last closing parenthesis.</summary>
    internal static long? StartTicksIn(string stat)
    {
        var close = stat.LastIndexOf(')');
        if (close < 0 || close + 2 > stat.Length) return null;
        var fields = stat[(close + 2)..].Split(' ');
        return fields.Length > 19 && long.TryParse(fields[19], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ? ticks : null;
    }
}

/// <summary>
/// A ten-band graphic equalizer for everything the computer plays (Linux with PipeWire). It runs a PipeWire filter chain
/// of peaking filters as a sound output named "PhoneBox EQ", plays that into the output that was the default before,
/// and makes it the default; a band's gain is changed while the sound plays (pw-cli), so nothing restarts when a fader
/// moves. Windows and macOS have no such sound server: the widget says so instead of drawing faders that do nothing.
/// </summary>
public sealed class AudioEqualizer
{
    public static readonly int[] Freqs = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
    /// <summary>Gain limit of a band in dB, either way.</summary>
    public const double Limit = 12;
    public const double Step = 0.5;
    internal const string SinkName = "phonebox_eq_sink";
    internal const string OutputName = "phonebox_eq_out";
    private const double Q = 1.41; // about one octave wide: neighbouring bands overlap into a smooth curve
    private const int CheckEveryMs = 4000;
    /// <summary>How long a start may take in all: one deadline for every look at the sound server, not one per look.</summary>
    private const int StartupMs = 3000;
    private const int StopWaitMs = 2000;

    private readonly IEqualizerSystem _system;
    private readonly string _dir;
    private readonly Func<long> _now;
    // _gate serializes everything that talks to the sound server and may take seconds (a start, a stop, a fader). What the
    // phone reads is a copy under _view, which nothing holds for long, so a snapshot never waits for the sound server.
    private readonly Lock _gate = new();
    private readonly Lock _view = new();
    private readonly Action<Action> _background;
    private Saved _saved;
    private int? _nodeId;
    private bool _enabled;
    private double[] _shownGains;
    private bool _refreshing;
    private long? _checkedAt;

    private sealed class Saved
    {
        public bool Enabled { get; set; }
        public double[] Gains { get; set; } = new double[10];
        public string? PreviousOutput { get; set; }
        public int? Pid { get; set; }
        /// <summary>The chain's start time when it was spawned: tells it from a later process that got the same id.</summary>
        public long? PidStart { get; set; }
    }

    public AudioEqualizer() : this(new RealEqualizerSystem(), AppPaths.LocalDir, () => Environment.TickCount64) { }

    /// <param name="background">Runs the periodic look at the sound server; a test passes one that runs it at once.</param>
    internal AudioEqualizer(IEqualizerSystem system, string dir, Func<long> now, Action<Action>? background = null)
    {
        _system = system; _dir = dir; _now = now;
        // a thread of its own: the look waits on external tools and must not hold a pool thread the rest of the agent needs
        _background = background ?? (work => _ = Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));
        _saved = Load();
        _shownGains = [.. _saved.Gains];
    }

    private string StatePath => Path.Combine(_dir, "equalizer.json");
    internal string ConfigPath => Path.Combine(_dir, "equalizer.conf");

    internal bool Supported => OperatingSystem.IsLinux() && _system.Has("pipewire") && _system.Has("pw-cli") && _system.Has("pw-dump") && _system.Has("pactl");

    private Saved Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Saved>(File.ReadAllText(StatePath));
            if (s?.Gains is { Length: 10 }) { s.Gains = [.. s.Gains.Select(Clamp)]; return s; }
        }
        catch { }
        return new Saved();
    }

    private void Persist()
    {
        try { Directory.CreateDirectory(_dir); AppPaths.WriteAllTextPrivate(StatePath, JsonSerializer.Serialize(_saved)); }
        catch { }
    }

    internal static double Clamp(double gain) =>
        double.IsFinite(gain) ? Math.Round(Math.Clamp(gain, -Limit, Limit) / Step) * Step : 0;

    /// <summary>The state for the phone, from what is already known: it never waits for a start in progress or for the
    /// sound server. Whether the sink exists is looked up in the background at most every few seconds (the phone asks
    /// for the controls state several times a second); a start or a stop publishes its own result at once.</summary>
    public EqualizerState State()
    {
        if (!Supported)
        {
            double[] gains; lock (_view) gains = _shownGains;
            return new(false, false, OperatingSystem.IsLinux() ? "The equalizer needs PipeWire (pipewire, pw-cli, pw-dump and pactl)" : "The equalizer is available on Linux only", Freqs, gains, Limit);
        }
        LookIfDue();
        lock (_view) return new(true, _enabled, null, Freqs, _shownGains, Limit);
    }

    private void LookIfDue()
    {
        lock (_view)
        {
            var now = _now();
            if (_refreshing || (_checkedAt is { } last && now - last < CheckEveryMs && now >= last)) return;
            _refreshing = true;
        }
        _background(() =>
        {
            try { Look(); }
            catch { }
            finally { lock (_view) _refreshing = false; }
        });
    }

    /// <summary>Looks for the sink and publishes whether it is there. Skipped while a start, a stop or a fader holds the
    /// sound server: that one publishes its own result.</summary>
    internal void Look()
    {
        if (!_gate.TryEnter()) return;
        try { Publish(FindNode() is not null); }
        finally { _gate.Exit(); }
    }

    private void Publish(bool enabled)
    {
        lock (_view) { _enabled = enabled; _checkedAt = _now(); }
    }

    private void PublishGains()
    {
        lock (_view) _shownGains = [.. _saved.Gains];
    }

    /// <summary>Turns the equalizer on at agent start when it was on before (the sound server forgets it at a restart).
    /// Deciding and starting are one step under the lock: an off command that comes in between cannot be overwritten.</summary>
    public void RestoreIfWanted()
    {
        lock (_gate)
        {
            if (_saved.Enabled && Supported && FindNode() is null) EnableLocked(default);
        }
    }

    /// <summary>Turns it on. A cancellation before the start is confirmed stops the chain it started and changes nothing
    /// else; after that the equalizer is on.</summary>
    public bool Enable(CancellationToken ct = default)
    {
        lock (_gate) return EnableLocked(ct);
    }

    private bool EnableLocked(CancellationToken ct)
    {
        if (!Supported) return false;
        var started = false;
        if (FindNode() is null)
        {
            // Playback is pinned to a real output: without one the session manager could route it into the equalizer's own
            // sink and feed it back. If the default is not known (or is already our sink) the last known output is used,
            // and with none at all nothing starts.
            var output = CurrentDefaultOutput();
            var target = output is not null && output != SinkName ? output : _saved.PreviousOutput;
            if (target is null) return false;
            _saved.PreviousOutput = target;
            if (!StartChain(ct)) return false;
            started = true;
        }
        if (_system.Run("pactl", "set-default-sink", SinkName) is null)
        {
            // the output did not switch, so nothing plays through the equalizer: this start did not happen
            if (started && _saved.Pid is { } pid) Abandon(pid);
            return false;
        }
        _saved.Enabled = true; Persist();
        Publish(true);
        return ApplyGains();
    }

    public bool Disable()
    {
        lock (_gate)
        {
            if (!Supported) return false;
            if (_saved.PreviousOutput is { } previous)
            {
                // An output that is there but could not be selected keeps the equalizer on and the sound where it is, to try
                // again; one that is gone (unplugged) cannot be restored, and the sound server picks another default.
                if (_system.Run("pactl", "set-default-sink", previous) is null && SinkExists(previous)) return false;
                _saved.PreviousOutput = null;
            }
            if (_saved.Pid is { } pid && _system.IsOurs(pid, ConfigPath, _saved.PidStart)) Stop(pid, _saved.PidStart);
            _saved.Enabled = false; _saved.Pid = null; _saved.PidStart = null; _nodeId = null; Persist();
            Publish(false);
            return true;
        }
    }

    /// <summary>Sets one band; the gain is kept in 0.5 dB steps within the limit.</summary>
    public bool SetBand(int band, double gain)
    {
        if (band < 0 || band >= Freqs.Length || !double.IsFinite(gain)) return false;
        lock (_gate)
        {
            if (!Supported) return false;
            _saved.Gains[band] = Clamp(gain); Persist(); PublishGains();
            return FindNode() is null || ApplyGains();
        }
    }

    public bool Reset()
    {
        lock (_gate)
        {
            if (!Supported) return false;
            _saved.Gains = new double[Freqs.Length]; Persist(); PublishGains();
            return FindNode() is null || ApplyGains();
        }
    }

    /// <summary>Whether a sound output of this name exists. When the list cannot be read it is assumed to, so a failure to
    /// restore is retried rather than skipped.</summary>
    private bool SinkExists(string name)
    {
        var list = _system.Run("pactl", "list", "short", "sinks");
        return list is null || list.Split('\n').Any(line => line.Split('\t') is { Length: > 1 } fields && fields[1] == name);
    }

    private string? CurrentDefaultOutput()
    {
        var info = _system.Run("pactl", "get-default-sink")?.Trim();
        return string.IsNullOrEmpty(info) ? null : info;
    }

    private bool StartChain(CancellationToken ct)
    {
        try { Directory.CreateDirectory(_dir); AppPaths.WriteAllTextPrivate(ConfigPath, BuildConfig(_saved.Gains, _saved.PreviousOutput)); }
        catch { return false; }
        // an old process of ours that is still alive but has no sink (a crashed chain) is replaced
        if (_saved.Pid is { } old && _system.IsOurs(old, ConfigPath, _saved.PidStart)) Stop(old, _saved.PidStart);
        _saved.Pid = _system.Spawn("pipewire", "-c", ConfigPath);
        _saved.PidStart = null;
        if (_saved.Pid is not { } pid) return false;
        _saved.PidStart = _system.StartTime(pid);
        Persist(); // its identity is kept from here on, so a restart of the agent can still tell it from another process
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < StartupMs && !ct.IsCancellationRequested)
        {
            if (FindNode() is not null) return !ct.IsCancellationRequested || Abandon(pid);
            ct.WaitHandle.WaitOne(100);
        }
        return Abandon(pid);
    }

    /// <summary>Kills a chain of ours and waits, for a moment, until it is gone: killing only asks it to stop, and while it
    /// is still going its sink can be found, so a turn on right after a turn off would take it for a running chain.</summary>
    private void Stop(int pid, long? start)
    {
        _system.Kill(pid);
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < StopWaitMs && _system.IsOurs(pid, ConfigPath, start)) Thread.Sleep(25);
    }

    /// <summary>A chain that did not come up in time, or whose request was cancelled, is not left running half way.</summary>
    private bool Abandon(int pid)
    {
        Stop(pid, _saved.PidStart);
        _saved.Pid = null; _saved.PidStart = null; _nodeId = null; Persist();
        return false;
    }

    private int? FindNode()
    {
        var dump = _system.Run("pw-dump");
        _nodeId = dump is null ? null : NodeIdIn(dump);
        return _nodeId;
    }

    internal static int? NodeIdIn(string pwDump)
    {
        try
        {
            using var doc = JsonDocument.Parse(pwDump);
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.TryGetProperty("type", out var type) && type.GetString() == "PipeWire:Interface:Node"
                    && item.TryGetProperty("info", out var info) && info.TryGetProperty("props", out var props)
                    && props.TryGetProperty("node.name", out var name) && name.GetString() == SinkName)
                    return item.GetProperty("id").GetInt32();
            }
        }
        catch { }
        return null;
    }

    private bool ApplyGains()
    {
        if (_nodeId is not { } id) return false;
        return _system.Run("pw-cli", "s", id.ToString(CultureInfo.InvariantCulture), "Props", ParamsFor(_saved.Gains)) is not null;
    }

    /// <summary>The Props argument that sets every band on both channels.</summary>
    internal static string ParamsFor(IReadOnlyList<double> gains)
    {
        var text = new StringBuilder("{ params = [");
        foreach (var side in "LR")
            for (var i = 0; i < gains.Count; i++)
                text.Append(CultureInfo.InvariantCulture, $" \"eq{side}{i}:Gain\" {gains[i]:0.0}");
        return text.Append(" ] }").ToString();
    }

    /// <summary>The filter chain's own PipeWire configuration (what pipewire's filter-chain service loads), with the gains
    /// the bands start at and the output it plays into (null: whatever PipeWire picks).</summary>
    internal static string BuildConfig(IReadOnlyList<double> gains, string? target)
    {
        var nodes = new List<string>();
        var links = new List<string>();
        foreach (var side in "LR")
            for (var i = 0; i < Freqs.Length; i++)
            {
                nodes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{{ type = builtin name = eq{side}{i} label = bq_peaking control = {{ \"Freq\" = {Freqs[i]} \"Q\" = {Q:0.00} \"Gain\" = {gains[i]:0.0} }} }}"));
                if (i > 0) links.Add($"{{ output = \"eq{side}{i - 1}:Out\" input = \"eq{side}{i}:In\" }}");
            }
        var tgt = target is null ? "" : $" target.object = \"{target.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
        return $$"""
            # Written by PhoneBox for its Equalizer widget; it is rewritten whenever the equalizer starts.
            context.properties = { log.level = 0 }
            context.spa-libs = {
                audio.convert.* = audioconvert/libspa-audioconvert
                support.*       = support/libspa-support
            }
            context.modules = [
                { name = libpipewire-module-rt args = { } flags = [ ifexists nofail ] }
                { name = libpipewire-module-protocol-native }
                { name = libpipewire-module-client-node }
                { name = libpipewire-module-adapter }
                { name = libpipewire-module-filter-chain
                  args = {
                    node.description = "PhoneBox EQ"
                    media.name = "PhoneBox EQ"
                    filter.graph = {
                        nodes = [
                            {{string.Join("\n                ", nodes)}}
                        ]
                        links = [
                            {{string.Join("\n                ", links)}}
                        ]
                        inputs  = [ "eqL0:In" "eqR0:In" ]
                        outputs = [ "eqL{{Freqs.Length - 1}}:Out" "eqR{{Freqs.Length - 1}}:Out" ]
                    }
                    audio.channels = 2
                    audio.position = [ FL FR ]
                    capture.props  = { node.name = "{{SinkName}}" media.class = Audio/Sink }
                    playback.props = { node.name = "{{OutputName}}" node.passive = true{{tgt}} }
                  }
                }
            ]
            """;
    }
}
