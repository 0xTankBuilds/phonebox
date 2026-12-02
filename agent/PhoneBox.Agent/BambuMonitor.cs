using System.Buffers;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MQTTnet;
using MQTTnet.Protocol;

namespace PhoneBox.Agent;

/// <summary>
/// What a Bambu printer widget gets for one printer: its name, the connection's state (and only the kind of an error),
/// and the job as the printer last reported it. Never the address, the serial number or the access code.
/// </summary>
public sealed record BambuPrinterStatus(string Name, string State, string? ErrorKind, long? Updated, BambuJob? Job);

/// <summary>
/// The printer's report. <paramref name="RemainingAt"/> is when <paramref name="RemainingMin"/> arrived (unix ms), so the
/// phone counts down and works out the finish time itself between reports.
/// </summary>
public sealed record BambuJob(
    string? Status, int? Percent, double? RemainingMin, long? RemainingAt, int? Layer, int? Layers, string? File,
    double? Nozzle, double? NozzleTarget, double? Bed, double? BedTarget, double? Chamber, long? ErrorCode);

/// <summary>The answer to Settings › Bambu › Test: whether the printer took the login, and its certificate's fingerprint.</summary>
public sealed record BambuTestResult(bool Ok, string? ErrorKind, string? Fingerprint);

/// <summary>
/// The fields of a printer's report that a widget shows, merged message by message: an A1 or a P1 sends only what changed,
/// an X1 or an H2 the whole state, so a field a message leaves out keeps its last value.
/// </summary>
internal sealed class BambuReport(bool chamberSensor = false)
{
    // The A1 and P1 series have no chamber sensor but still send "chamber_temper" (a fixed 5 on an A1): it counts only for a
    // printer that has one (the X1 series, see ChamberSensor). The H2 series sends its chamber under "device" (ctc).
    private readonly bool _chamberSensor = chamberSensor;
    private readonly Lock _lock = new();
    private string? _status, _file;
    private int? _percent, _layer, _layers;
    private double? _remaining; // minutes: whole as the printer sends them, with a fraction once a pause took off the time printed
    private long? _remainingAt, _error;
    private double? _nozzle, _nozzleTarget, _bed, _bedTarget, _chamber;

    public bool Any { get; private set; }

    /// <summary>Takes one report message (<c>{"print": {...}}</c>); anything else, or anything malformed, changes nothing.</summary>
    public void Merge(byte[] json, long now)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("print", out var p) || p.ValueKind != JsonValueKind.Object) return;
            lock (_lock)
            {
                Any = true;
                if (Text(p, "gcode_state", 16) is { } status)
                {
                    status = status.ToUpperInvariant();
                    // the countdown runs only while printing: when the state changes, the time printed since the last time left
                    // came in is taken off it, and it goes on from now (a pause does not count, a resumed print starts here)
                    if (status != _status && _remaining is { } left)
                    {
                        if (_status == "RUNNING" && _remainingAt is { } since && now > since)
                            _remaining = Math.Max(0, left - (now - since) / 60000.0); // not rounded: short runs add up
                        _remainingAt = now;
                    }
                    _status = status;
                }
                if (Text(p, "subtask_name", 120) is { } file) _file = file;
                if (Int(p, "mc_percent") is { } percent) _percent = Math.Clamp(percent, 0, 100);
                if (Int(p, "mc_remaining_time") is { } remaining) { _remaining = Math.Max(0, remaining); _remainingAt = now; }
                if (Int(p, "layer_num") is { } layer) _layer = Math.Max(0, layer);
                if (Int(p, "total_layer_num") is { } layers) _layers = Math.Max(0, layers);
                if (Long(p, "print_error") is { } error) _error = error;
                _nozzle = Num(p, "nozzle_temper") ?? _nozzle;
                _nozzleTarget = Num(p, "nozzle_target_temper") ?? _nozzleTarget;
                _bed = Num(p, "bed_temper") ?? _bed;
                _bedTarget = Num(p, "bed_target_temper") ?? _bedTarget;
                if (_chamberSensor) _chamber = Num(p, "chamber_temper") ?? _chamber;
                // the H2 series reports its temperatures under "device", each as one number: the target in the high 16 bits
                if (p.TryGetProperty("device", out var device) && device.ValueKind == JsonValueKind.Object) MergeDevice(device);
            }
        }
    }

    private void MergeDevice(JsonElement d)
    {
        if (Path(d, "extruder", "info") is { ValueKind: JsonValueKind.Array } nozzles)
        {
            // two nozzles: the one in use (bits 4-7 of the extruder's state), else the first
            var active = Path(d, "extruder", "state") is { } st && Long(st) is { } state ? (int)((state >> 4) & 0xF) : 0;
            JsonElement? pick = null;
            foreach (var n in nozzles.EnumerateArray())
            {
                if (n.ValueKind != JsonValueKind.Object) continue;
                pick ??= n;
                if (n.TryGetProperty("id", out var id) && Long(id) == active) { pick = n; break; }
            }
            if (pick is { } nozzle && nozzle.TryGetProperty("temp", out var t) && Long(t) is { } packed) (_nozzle, _nozzleTarget) = Unpack(packed);
        }
        if (Path(d, "bed", "info", "temp") is { } bed && Long(bed) is { } b) (_bed, _bedTarget) = Unpack(b);
        if (Path(d, "ctc", "info", "temp") is { } ctc && Long(ctc) is { } c) _chamber = Unpack(c).Current;
    }

    private static (double Current, double Target) Unpack(long packed) => (packed & 0xFFFF, (packed >> 16) & 0xFFFF);

    public BambuJob? Job()
    {
        lock (_lock)
            return Any ? new(_status, _percent, _remaining is { } m ? Math.Round(m, 2) : null, _remainingAt, _layer, _layers, _file, _nozzle, _nozzleTarget, _bed, _bedTarget, _chamber, _error is 0 ? null : _error) : null;
    }

    private static JsonElement? Path(JsonElement e, params string[] names)
    {
        foreach (var n in names)
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(n, out e)) return null;
        return e;
    }

    private static string? Text(JsonElement p, string name, int max)
    {
        if (!p.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String) return null;
        var s = new string(v.GetString()!.Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return s.Length == 0 ? null : s.Length > max ? s[..max] : s;
    }

    // firmware sends numbers, and some fields as text ("45"): both are read, anything else is left out
    private static double? Num(JsonElement p, string name) => p.TryGetProperty(name, out var v) ? Num(v) : null;
    private static double? Num(JsonElement v)
    {
        var d = v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) ? n
            : v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s
            : double.NaN;
        return double.IsFinite(d) && Math.Abs(d) < 1e12 ? Math.Round(d, 1) : null;
    }
    private static int? Int(JsonElement p, string name) => Num(p, name) is { } d && d is >= int.MinValue and <= int.MaxValue ? (int)d : null;
    private static long? Long(JsonElement p, string name) => p.TryGetProperty(name, out var v) ? Long(v) : null;
    private static long? Long(JsonElement v) => Num(v) is { } d ? (long)d : null;
}

/// <summary>
/// The connections to the Bambu Lab printers in the settings, one per printer, while the section is on. Each one logs in
/// to the printer's own MQTT server on the local network, subscribes to its reports and asks once for a full one; it
/// publishes nothing else, so it cannot start, stop or change a print. Like the MQTT connection, a failure is retried
/// with a longer wait each time, and only the kind of an error is kept: its text names the printer's address.
/// </summary>
public sealed class BambuMonitor(ConfigStore config, ILogger<BambuMonitor> log) : BackgroundService
{
    internal const int Port = 8883;
    private const string User = "bblp";
    private static readonly SemaphoreSlim TestGate = new(1, 1);

    private sealed class Link
    {
        public required string Signature;
        public required CancellationTokenSource Stop;
        /// <summary>Cancels the link's run; a source already disposed (its run ended with the agent) has nothing left to stop.</summary>
        public void Cancel() { try { Stop.Cancel(); } catch (ObjectDisposedException) { } }
        public volatile string State = MqttConnection.Connecting;
        public volatile string? ErrorKind;
        public long LastMessage;
        public required BambuReport Report;
    }

    private readonly ConcurrentDictionary<string, Link> _links = new(StringComparer.Ordinal);
    private readonly TimeSpan _firstWait = TimeSpan.FromSeconds(5);
    // a connection counts as working (and the wait goes back to the first one) only once it has stayed up this long, so a
    // printer that accepts and then drops at once is not asked again every few seconds (as MqttConnection does)
    private readonly TimeSpan _stableAfter = TimeSpan.FromSeconds(60);
    private readonly int _port = Port;

    /// <summary>For tests: a printer on another port, a shorter first wait and, if given, a shorter time before a
    /// connection counts as working (internal, so the container does not pick it).</summary>
    internal BambuMonitor(ConfigStore config, ILogger<BambuMonitor> log, int port, TimeSpan firstWait, TimeSpan? stableAfter = null) : this(config, log)
    {
        _port = port;
        _firstWait = firstWait;
        if (stableAfter is { } stable) _stableAfter = stable;
    }

    /// <summary>The widget's answer: every printer in the settings, in their order.</summary>
    public IReadOnlyList<BambuPrinterStatus> Snapshot()
    {
        var cfg = config.Get().Bambu;
        return cfg.Printers.Select(p =>
        {
            var link = cfg.Enabled ? _links.GetValueOrDefault(p.Serial!) : null;
            if (link is null) return new BambuPrinterStatus(p.Name!, MqttConnection.Off, null, null, null);
            var at = Interlocked.Read(ref link.LastMessage);
            return new BambuPrinterStatus(p.Name!, link.State, link.ErrorKind, at > 0 ? at : null, link.Report.Job());
        }).ToList();
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var all = config.Get();
                var cfg = all.Bambu;
                var wanted = cfg.Enabled ? Shown(all).ToDictionary(p => p.Serial!, p => p) : [];
                // a printer removed, changed or no longer shown is closed; a new or changed one starts with an empty report
                foreach (var (serial, link) in _links)
                    if (!wanted.TryGetValue(serial, out var p) || Signature(p) != link.Signature) { link.Cancel(); _links.TryRemove(serial, out _); }
                foreach (var (serial, p) in wanted)
                    if (!_links.ContainsKey(serial))
                    {
                        var link = new Link { Signature = Signature(p), Stop = CancellationTokenSource.CreateLinkedTokenSource(ct), Report = new(ChamberSensor(p.Serial!)) };
                        _links[serial] = link;
                        // the source is disposed once its run has ended, so a removed printer leaves no registration on the host's token
                        _ = Task.Run(() => RunAsync(p, link, link.Stop.Token), CancellationToken.None)
                            .ContinueWith(_ => link.Stop.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    }
                await Task.Delay(2000, ct);
            }
        }
        catch (OperationCanceledException) { }
        finally { foreach (var link in _links.Values) link.Cancel(); _links.Clear(); }
    }

    /// <summary>The printers a Bambu Lab printer widget on an enabled page (or in an enabled Smart Stack) shows: every one for
    /// a widget with no printer name, else the one with that name. Only these are connected; with no such widget, none is.</summary>
    internal static IEnumerable<BambuPrinter> Shown(AgentConfig c)
    {
        var names = c.Widgets(enabledPagesOnly: true).Where(w => w.Type == WidgetType).Select(w => (w.Str("printer") ?? "").Trim()).ToList();
        if (names.Count == 0) return [];
        if (names.Contains("")) return c.Bambu.Printers;
        return c.Bambu.Printers.Where(p => names.Contains(p.Name!, StringComparer.OrdinalIgnoreCase));
    }

    public const string WidgetType = "bambu";

    /// <summary>Whether "chamber_temper" is a real reading: the X1 series (X1 Carbon serials start with 00M, X1E with 03W).
    /// The A1 and P1 series send a placeholder; the H2 series and the X2D report the chamber under "device".</summary>
    internal static bool ChamberSensor(string serial) => serial.StartsWith("00M", StringComparison.Ordinal) || serial.StartsWith("03W", StringComparison.Ordinal);

    private static string Signature(BambuPrinter p) => JsonSerializer.Serialize(p);

    /// <summary>One printer: connect, listen until the connection drops, wait, again; until the settings change or the agent stops.</summary>
    private async Task RunAsync(BambuPrinter printer, Link link, CancellationToken ct)
    {
        var wait = _firstWait;
        string? lastKind = null;
        while (!ct.IsCancellationRequested)
        {
            System.Diagnostics.Stopwatch? up = null;
            try
            {
                // never without a pin and a code: the printer's certificate cannot be checked by its address
                if (printer.Fingerprint is null || printer.AccessCode is null) throw new MqttFailure("config");
                link.State = MqttConnection.Connecting;
                var checkedPrinter = await LocalOnlyAsync(printer, ct);
                await ListenAsync(checkedPrinter, link, ct, () => { up = System.Diagnostics.Stopwatch.StartNew(); if (lastKind is not null) log.LogInformation("bambu: {Name} connected", printer.Name); lastKind = null; });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                var kind = ex is MqttFailure f ? f.Kind : "other";
                link.State = MqttConnection.Error;
                link.ErrorKind = kind;
                if (kind != lastKind) log.LogInformation("bambu: {Name}: connection failed ({Kind})", printer.Name, kind);
                lastKind = kind;
                if (up is { } u && u.Elapsed >= _stableAfter) wait = _firstWait; // it worked for a while: start the waits over
                try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { break; }
                wait = TimeSpan.FromSeconds(Math.Min(wait.TotalSeconds * 2, 60));
            }
        }
    }

    private async Task ListenAsync(BambuPrinter printer, Link link, CancellationToken ct, Action connected)
    {
        var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var report = $"device/{printer.Serial}/report";
        var options = Options(printer, _port);
        var trust = new MqttTrust(options);
        IMqttClient client;
        try
        {
            client = await MqttConnection.OpenAsync(options, "", ct, c =>
            {
                c.DisconnectedAsync += _ => { lost.TrySetResult(); return Task.CompletedTask; };
                c.ApplicationMessageReceivedAsync += e =>
                {
                    // the report is the only topic subscribed to; a message over 1 MB is not a report
                    if (e.ApplicationMessage.Topic == report && e.ApplicationMessage.Payload.Length <= 1 << 20)
                    {
                        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        link.Report.Merge(e.ApplicationMessage.Payload.ToArray(), now);
                        Interlocked.Exchange(ref link.LastMessage, now);
                    }
                    return Task.CompletedTask;
                };
            }, trust);
        }
        // the printer presented another certificate than the pinned one (a firmware update, or another machine at its
        // address): told apart from any other failure of the secure connection, which stays "tls"
        catch (MqttFailure) when (ChangedCertificate(trust, printer)) { throw new MqttFailure("pinChanged"); }
        using var owned = client;
        try
        {
            var sub = await client.SubscribeAsync(new MqttClientSubscribeOptionsBuilder()
                .WithTopicFilter(f => f.WithTopic(report).WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtMostOnce)).Build(), ct);
            // a printer that refuses the report topic (a wrong serial number) has nothing to show: not connected
            if (sub.Items.Count == 0 || sub.Items.Any(i => (int)i.ResultCode >= 0x80)) throw new MqttFailure("config");
            // an A1 or a P1 sends only what changes: ask once for everything, so the widget has a whole picture at once
            await client.PublishAsync(new MqttApplicationMessageBuilder().WithTopic($"device/{printer.Serial}/request")
                .WithPayload("""{"pushing":{"sequence_id":"0","command":"pushall","version":1,"push_target":1}}""").Build(), ct);
            link.State = MqttConnection.Connected;
            link.ErrorKind = null;
            connected();
            await lost.Task.WaitAsync(ct);
        }
        finally
        {
            if (client.IsConnected)
            {
                using var closing = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await client.DisconnectAsync(new MqttClientDisconnectOptions(), closing.Token); } catch { /* the printer did not answer the goodbye */ }
            }
        }
        ct.ThrowIfCancellationRequested();
        throw new MqttFailure("other"); // dropped by the printer or the network
    }

    /// <summary>
    /// The printer must be on the local network: a name that resolves to an address on the internet is refused before
    /// anything is sent ("notLocal"), as an internet address is refused in the settings. A name that does not resolve is
    /// reported as "dns". Answers the printer with the checked address to connect to.
    /// </summary>
    internal static async Task<BambuPrinter> LocalOnlyAsync(BambuPrinter printer, CancellationToken ct)
    {
        var host = printer.Host!;
        IPAddress[] addresses;
        if (IPAddress.TryParse(host, out var ip)) addresses = [ip];
        else
        {
            try { addresses = await Dns.GetHostAddressesAsync(host, ct); }
            catch (SocketException) { throw new MqttFailure("dns"); }
        }
        if (addresses.Length == 0) throw new MqttFailure("dns");
        if (addresses.Any(WidgetFeedProxy.IsPublicAddress)) throw new MqttFailure("notLocal");
        // the connection goes to the address checked here, not to a second lookup of the name (the certificate is pinned,
        // so the address does not have to match it)
        return new BambuPrinter { Name = printer.Name, Host = addresses[0].ToString(), Serial = printer.Serial, AccessCode = printer.AccessCode, Fingerprint = printer.Fingerprint };
    }

    /// <summary>The MQTT settings for a printer: its own server, TLS pinned to its certificate, the fixed user and its code.</summary>
    internal static MqttConfig Options(BambuPrinter p, int port = Port) => new()
    {
        Enabled = true, Host = p.Host, Port = port, Tls = true, PinnedFingerprint = p.Fingerprint,
        Username = User, Password = p.AccessCode ?? "", KeepAliveSec = 30, CleanSession = true,
        // one id per computer and printer: a second agent elsewhere does not knock this one off
        ClientId = "phonebox-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.MachineName + "/" + p.Serial)))[..12].ToLowerInvariant(),
    };

    /// <summary>
    /// Settings › Test: logs in once, so the page can say whether the address, serial and code work, and closes the connection.
    /// A printer with no pin yet trusts the certificate on first use (the user starts it, against the address they typed) and
    /// answers its fingerprint for the page to pin. A printer with a pin accepts only that certificate: another one is refused
    /// before anything is sent and answered as "pinChanged" with its fingerprint, which the page pins only when the user says so.
    /// </summary>
    public static async Task<BambuTestResult> TestAsync(BambuPrinter? printer, CancellationToken ct, int port = Port)
    {
        if (printer is null) return new(false, "config", null);
        if (printer.Fingerprint is not null && printer.AccessCode is null) return new(false, "auth", null);
        await TestGate.WaitAsync(ct);
        try
        {
            try { printer = await LocalOnlyAsync(printer, ct); }
            catch (MqttFailure f) { return new(false, f.Kind, null); }
            // no pin yet: only the TLS handshake, to read the certificate for the page to show and pin. The access code goes
            // on the next Test, to that certificate only, so it never reaches one nobody has seen
            if (printer.Fingerprint is null)
            {
                try { return new(false, "unpinned", await ReadCertificateAsync(printer.Host!, port, ct)); }
                catch (MqttFailure f) { return new(false, f.Kind, null); }
            }
            var trust = new MqttTrust(Options(printer, port));
            try
            {
                using var client = await MqttConnection.OpenAsync(Options(printer, port), "-test", ct, trust: trust);
                if (client.IsConnected)
                {
                    using var closing = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    try { await client.DisconnectAsync(new MqttClientDisconnectOptions(), closing.Token); } catch { /* connected is the answer */ }
                }
                return new(true, null, trust.Seen);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (MqttFailure) when (ChangedCertificate(trust, printer)) { return new(false, "pinChanged", trust.Seen); }
            catch (MqttFailure f) { return new(false, f.Kind, null); }
        }
        finally { TestGate.Release(); }
    }

    /// <summary>Whether a failed connection is the printer presenting a certificate other than the pinned one.</summary>
    private static bool ChangedCertificate(MqttTrust trust, BambuPrinter printer) =>
        trust.Rejected && trust.Seen is { } seen && seen != printer.Fingerprint;

    /// <summary>
    /// The SHA-256 fingerprint (lower-case hex, as <see cref="MqttTrust.Seen"/>) of the certificate the printer presents:
    /// a TLS handshake and nothing more, no MQTT and no access code. Throws <see cref="MqttFailure"/> with a kind.
    /// </summary>
    internal static async Task<string> ReadCertificateAsync(string host, int port, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        string? seen = null;
        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(host, port, timeout.Token);
            await using var tls = new SslStream(tcp.GetStream(), leaveInnerStreamOpen: false, (_, certificate, _, _) =>
            {
                if (certificate is not null) seen = Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData())).ToLowerInvariant();
                return seen is not null; // read, not trusted: the connection is closed right after
            });
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, timeout.Token);
        }
        catch (Exception) when (seen is not null && !ct.IsCancellationRequested) { } // the certificate was read; the rest does not matter
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
            throw new MqttFailure(ex is OperationCanceledException ? "timeout" : MqttConnection.KindOf(ex, certificateRefused: false));
        }
        return seen ?? throw new MqttFailure("tls");
    }
}
