using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// What a Klipper printer widget gets for one printer: its name, the connection's state (and only the kind of an error),
/// and the job as the printer last reported it. Never the address or the API key.
/// </summary>
public sealed record KlipperPrinterStatus(string Name, string State, string? ErrorKind, long? Updated, KlipperJob? Job);

/// <summary>
/// One tool head: its number (0 for <c>extruder</c>, 1 for <c>extruder1</c>…, so the phone labels it T0, T1… even when a
/// head without a temperature is left out), its temperature, its target, the filament loaded in it (Snapmaker U1) and
/// whether it is the one in use.
/// </summary>
public sealed record KlipperTool(int Index, double? Temp, double? Target, string? Color, string? Material, bool Active);

/// <summary>
/// The printer's state. <paramref name="RemainingSec"/> is the agent's estimate of the time left when it read the
/// printer (<paramref name="RemainingAt"/>, unix ms), so the phone counts down and works out the finish time itself.
/// <paramref name="Status"/> is Klipper's print state (standby, printing, paused, complete, cancelled, error), or
/// Klipper's own state (startup, shutdown, error) when it is not ready.
/// </summary>
public sealed record KlipperJob(
    string Status, int? Percent, double? RemainingSec, long? RemainingAt, double? ElapsedSec, int? Layer, int? Layers,
    string? File, string? Message, double? Bed, double? BedTarget, double? Chamber, IReadOnlyList<KlipperTool> Tools);

/// <summary>The answer to Settings › Klipper › Test: whether Moonraker answered, and Klipper's state.</summary>
public sealed record KlipperTestResult(bool Ok, string? ErrorKind, string? KlippyState, string? Version);

/// <summary>What the slicer wrote into the file, from Moonraker's metadata (Snapmaker Orca, OrcaSlicer, PrusaSlicer…).</summary>
internal sealed record KlipperFileInfo(double? EstimatedSec, int? Layers);

/// <summary>Turns Moonraker's answers into a <see cref="KlipperJob"/>. Pure, so the tests feed it saved answers.</summary>
internal static class KlipperReport
{
    /// <summary>The objects asked for on every poll; the tool heads and the chamber sensor are added per printer.</summary>
    internal static readonly string[] BaseObjects = ["webhooks", "print_stats", "display_status", "virtual_sdcard", "heater_bed", "toolhead", "print_task_config"];

    /// <summary>The tool heads ("extruder", "extruder1"…) and a chamber sensor from the printer's object list, in order.</summary>
    /// <summary>The tool head's number from Klipper's name for it: 0 for <c>extruder</c>, N for <c>extruderN</c>.</summary>
    internal static int ToolNumber(string extruder) => extruder.Length == 8 ? 0 : int.Parse(extruder.AsSpan(8), CultureInfo.InvariantCulture);

    internal static (List<string> Extruders, string? Chamber) Pick(IEnumerable<string> objects)
    {
        var list = objects.ToList();
        var extruders = list.Where(o => o == "extruder" || (o.StartsWith("extruder", StringComparison.Ordinal) && int.TryParse(o.AsSpan(8), NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            .OrderBy(ToolNumber).Take(8).ToList();
        // the Snapmaker U1 calls its chamber "cavity"; others name a sensor or a heater after the chamber
        var chamber = list.FirstOrDefault(o => o == "temperature_sensor cavity")
            ?? list.FirstOrDefault(o => (o.StartsWith("temperature_sensor ", StringComparison.Ordinal) || o.StartsWith("heater_generic ", StringComparison.Ordinal))
                && o.Contains("chamber", StringComparison.OrdinalIgnoreCase));
        return (extruders, chamber);
    }

    /// <summary>The query string for <c>/printer/objects/query</c>.</summary>
    internal static string Query(IEnumerable<string> extruders, string? chamber) =>
        string.Join('&', BaseObjects.Concat(extruders).Concat(chamber is null ? [] : [chamber]).Select(Uri.EscapeDataString));

    /// <summary>The job from one <c>result.status</c>; null when the answer is not one.</summary>
    internal static KlipperJob? Parse(JsonElement status, IReadOnlyList<string> extruders, string? chamber, KlipperFileInfo? file, long now)
    {
        if (status.ValueKind != JsonValueKind.Object) return null;
        var ps = Obj(status, "print_stats");
        var klippy = Text(Obj(status, "webhooks"), "state", 16);
        var state = klippy is null or "ready" ? Text(ps, "state", 16) ?? "standby" : klippy;
        var printing = state is "printing" or "paused";

        // progress: display_status's, which is the slicer's own (M73, time based) when it sends one and how far the file
        // has been read otherwise; an M73 P0 is a real 0. virtual_sdcard only when display_status gives none
        var display = Num(Obj(status, "display_status"), "progress");
        var sd = Num(Obj(status, "virtual_sdcard"), "progress");
        var p = display ?? sd;
        p = p is { } v ? Math.Clamp(v, 0, 1) : null;

        double? elapsed = Num(ps, "print_duration");
        double? remaining = null;
        if (printing)
        {
            // the slicer's estimate less the time printed, blended into the pace so far as the print goes on: early the
            // slicer knows best, later the printer's real speed (tool changes, cooling) does
            var slicer = file?.EstimatedSec is > 0 && elapsed is { } e1 ? Math.Max(0, file.EstimatedSec.Value - e1) : (double?)null;
            var pace = p is > 0.01 and < 1 && elapsed is > 0 ? elapsed.Value * (1 - p.Value) / p.Value : (double?)null;
            remaining = (slicer, pace) switch
            {
                ({ } s, { } r) => (1 - p!.Value) * s + p.Value * r,
                ({ } s, null) => s,
                (null, { } r) => r,
                _ => null,
            };
            if (remaining is { } left) remaining = Math.Round(Math.Max(0, left));
        }

        var info = Obj(ps, "info");
        var layer = Int(info, "current_layer");
        var layers = Int(info, "total_layer") ?? file?.Layers;

        var active = Text(Obj(status, "toolhead"), "extruder", 32);
        var task = Obj(status, "print_task_config");
        var colors = Array(task, "filament_color_rgba");
        var materials = Array(task, "filament_type");
        var present = Array(task, "filament_exist");
        var tools = extruders.Select(name =>
        {
            var x = Obj(status, name);
            var i = ToolNumber(name);
            var loaded = present is null || i >= present.Count || present[i].ValueKind != JsonValueKind.False;
            return new KlipperTool(i, Temp(x, "temperature"), Temp(x, "target"),
                loaded ? Color(colors, i) : null, loaded ? Item(materials, i, 12) : null, name == active);
        }).Where(t => t.Temp is not null).ToList();
        // a printer with one tool head shows no chips: the nozzle is just "the nozzle"
        var bed = Obj(status, "heater_bed");

        return new KlipperJob(
            state,
            p is { } pr ? (int)Math.Floor(pr * 100) : null,
            remaining,
            remaining is null ? null : now,
            elapsed is { } e ? Math.Round(e) : null,
            layer, layers,
            FileName(Text(ps, "filename", 255)),
            // the reason of an error or a cancel, as Klipper says it ("Move out of range"…); nothing of the print otherwise
            state is "error" or "shutdown" or "startup" ? Text(ps, "message", 160) ?? Text(Obj(status, "webhooks"), "state_message", 160) : null,
            Temp(bed, "temperature"), Temp(bed, "target"),
            chamber is null ? null : Temp(Obj(status, chamber), "temperature"),
            tools);
    }

    /// <summary>The slicer's estimate and layer count from <c>/server/files/metadata</c>.</summary>
    internal static KlipperFileInfo? ParseFile(JsonElement result)
    {
        if (result.ValueKind != JsonValueKind.Object) return null;
        return new KlipperFileInfo(Num(result, "estimated_time"), Int(result, "layer_count"));
    }

    /// <summary>The name the phone shows: no folders, no ".gcode".</summary>
    internal static string? FileName(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var name = path[(path.LastIndexOf('/') + 1)..];
        if (name.EndsWith(".gcode", StringComparison.OrdinalIgnoreCase)) name = name[..^6];
        return name.Length == 0 ? null : name.Length > 120 ? name[..120] : name;
    }

    private static string? Color(List<JsonElement>? list, int i)
    {
        // "RRGGBBAA" as the Snapmaker U1 sends it; only the colour goes to the phone
        if (Item(list, i, 8) is not { Length: >= 6 } hex || !hex[..6].All(char.IsAsciiHexDigit)) return null;
        return "#" + hex[..6].ToUpperInvariant();
    }

    private static string? Item(List<JsonElement>? list, int i, int max) =>
        list is not null && i < list.Count && list[i].ValueKind == JsonValueKind.String ? Clean(list[i].GetString(), max) : null;

    private static List<JsonElement>? Array(JsonElement? o, string name) =>
        o is { } e && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray()] : null;

    private static JsonElement? Obj(JsonElement? o, string name) =>
        o is { ValueKind: JsonValueKind.Object } e && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static string? Text(JsonElement? o, string name, int max) =>
        o is { } e && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? Clean(v.GetString(), max) : null;

    private static string? Clean(string? text, int max)
    {
        var s = new string((text ?? "").Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return s.Length == 0 ? null : s.Length > max ? s[..max] : s;
    }

    private static double? Num(JsonElement? o, string name)
    {
        if (o is not { } e || !e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out var d)) return null;
        return double.IsFinite(d) && Math.Abs(d) < 1e9 ? d : null;
    }

    /// <summary>A temperature, to a tenth of a degree.</summary>
    private static double? Temp(JsonElement? o, string name) => Num(o, name) is { } d ? Math.Round(d, 1) : null;

    private static int? Int(JsonElement? o, string name) => Num(o, name) is { } d and >= 0 and <= int.MaxValue ? (int)d : null;
}

/// <summary>
/// Polls the Klipper printers in the settings through Moonraker's HTTP API, each one only while a Klipper printer widget on
/// an enabled page shows it. It reads <c>/printer/objects/list</c> once, then <c>/printer/objects/query</c> every few
/// seconds and the file's metadata when the file changes; it sends no G-code and calls nothing that changes the printer.
/// Only the kind of an error is kept: its text names the printer's address.
/// </summary>
public sealed class KlipperMonitor(ConfigStore config, ILogger<KlipperMonitor> log) : BackgroundService
{
    public const string WidgetType = "klipper";
    internal const string Off = "off", Connecting = "connecting", Connected = "connected", Error = "error";
    internal const int MaxBodyBytes = 1024 * 1024;

    private sealed class Link
    {
        public required string Signature;
        public required CancellationTokenSource Stop;
        private readonly object _gate = new();
        private bool _ended;

        /// <summary>Stops the run; a run that already ended (and disposed its source) is left alone.</summary>
        public void Cancel() { lock (_gate) if (!_ended) Stop.Cancel(); }

        /// <summary>
        /// Called once the run has returned: disposes the source, which also takes its registration off the host's
        /// stopping token (a removed or changed printer would otherwise leave one behind until the agent exits).
        /// </summary>
        public void End() { lock (_gate) { _ended = true; Stop.Dispose(); } }
        public volatile string State = Connecting;
        public volatile string? ErrorKind;
        public long Updated;
        public volatile KlipperJob? Job;
    }

    private readonly ConcurrentDictionary<string, Link> _links = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>For tests: how often a shown printer is asked, and the first wait after a failure.</summary>
    internal TimeSpan PollEvery { get; init; } = TimeSpan.FromSeconds(5);
    internal TimeSpan FirstRetry { get; init; } = TimeSpan.FromSeconds(5);
    internal TimeSpan ConfigCheck { get; init; } = TimeSpan.FromSeconds(1);
    /// <summary>How long after a failed metadata read it is asked again, doubling up to <see cref="MetadataRetryMax"/>.</summary>
    internal TimeSpan MetadataRetry { get; init; } = TimeSpan.FromSeconds(30);
    internal TimeSpan MetadataRetryMax { get; init; } = TimeSpan.FromMinutes(5);

    private static readonly HttpClient Http = NewClient(Dns.GetHostAddressesAsync);

    /// <summary>The client the monitor asks printers with; a test passes one with its own resolver.</summary>
    internal HttpClient Client { get; init; } = Http;

    /// <summary>
    /// The local addresses of <paramref name="host"/>: a literal is checked as it is, a name is resolved once. With none,
    /// <see cref="NotLocalException"/> is thrown before anything is sent.
    /// </summary>
    internal static async Task<List<IPAddress>> LocalAddressesAsync(string host, Func<string, CancellationToken, Task<IPAddress[]>> resolve, CancellationToken ct)
    {
        var addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await resolve(host, ct);
        var local = addresses.Where(KlipperConfig.IsLocal).ToList();
        return local.Count > 0 ? local : throw new NotLocalException();
    }

    internal static HttpClient NewClient(Func<string, CancellationToken, Task<IPAddress[]>> resolve)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(4),
            // the printer is on the local network: a name that resolves to no local address is refused before anything is
            // sent. Its local addresses are tried in turn (an unreachable IPv6 one before the IPv4 one that answers), all
            // within ConnectTimeout
            ConnectCallback = async (ctx, token) =>
            {
                var local = await LocalAddressesAsync(ctx.DnsEndPoint.Host, resolve, token);
                for (var i = 0; ; i++)
                {
                    var socket = new Socket(local[i].AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(local[i], ctx.DnsEndPoint.Port), token);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (SocketException) when (i < local.Count - 1)
                    {
                        socket.Dispose(); // the next address; a cancel or the timeout ends it
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                }
            },
        };
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = MaxBodyBytes };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneBox/" + AppPaths.Version);
        return http;
    }

    internal sealed class NotLocalException() : IOException("not a local address");

    /// <summary>The widget's answer: every printer in the settings, in their order.</summary>
    public IReadOnlyList<KlipperPrinterStatus> Snapshot() => Snapshot(config.Get().Klipper);

    /// <summary>The widget's answer for <paramref name="cfg"/>, the configuration the caller also reads its switch from.</summary>
    public IReadOnlyList<KlipperPrinterStatus> Snapshot(KlipperConfig cfg)
    {
        return cfg.Printers.Select(p =>
        {
            var link = cfg.Enabled ? _links.GetValueOrDefault(Key(p)) : null;
            if (link is null) return new KlipperPrinterStatus(p.Name!, Off, null, null, null);
            // the printer's address or key changed and the old link isn't replaced yet: its report is another printer's
            if (link.Signature != Signature(p)) return new KlipperPrinterStatus(p.Name!, Connecting, null, null, null);
            var at = Interlocked.Read(ref link.Updated);
            return new KlipperPrinterStatus(p.Name!, link.State, link.ErrorKind, at > 0 ? at : null, link.Job);
        }).ToList();
    }

    /// <summary>The printers a Klipper printer widget on an enabled page (or in an enabled Smart Stack) shows: every one for
    /// a widget with no printer name, else the one with that name. Only these are polled; with no such widget, none is.</summary>
    internal static IEnumerable<KlipperPrinter> Shown(AgentConfig c)
    {
        var names = c.Widgets(enabledPagesOnly: true).Where(w => w.Type == WidgetType).Select(w => (w.Str("printer") ?? "").Trim()).ToList();
        if (names.Count == 0) return [];
        if (names.Contains("")) return c.Klipper.Printers;
        return c.Klipper.Printers.Where(p => names.Contains(p.Name!, StringComparer.OrdinalIgnoreCase));
    }

    private static string Key(KlipperPrinter p) => p.Name!;
    private static string Signature(KlipperPrinter p) => $"{p.Host}|{p.Port}|{p.ApiKey}";

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var all = config.Get();
                var wanted = all.Klipper.Enabled ? Shown(all).ToDictionary(Key, p => p, StringComparer.OrdinalIgnoreCase) : [];
                foreach (var (key, link) in _links)
                    if (!wanted.TryGetValue(key, out var p) || Signature(p) != link.Signature)
                    {
                        link.Cancel();
                        _links.TryRemove(key, out _);
                    }
                foreach (var (key, p) in wanted)
                {
                    if (_links.ContainsKey(key)) continue;
                    var link = new Link { Signature = Signature(p), Stop = CancellationTokenSource.CreateLinkedTokenSource(ct) };
                    _links[key] = link;
                    var token = link.Stop.Token;
                    _ = Task.Run(async () =>
                    {
                        try { await RunAsync(p, link, token); }
                        finally { link.End(); }
                    }, CancellationToken.None);
                }
                await Task.Delay(ConfigCheck, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            foreach (var link in _links.Values) link.Cancel();
            _links.Clear();
        }
    }

    private async Task RunAsync(KlipperPrinter p, Link link, CancellationToken ct)
    {
        var wait = FirstRetry;
        List<string>? extruders = null;
        string? chamber = null, query = null, lastFile = null;
        KlipperFileInfo? file = null;
        var fileWait = MetadataRetry;
        long fileRetryAt = 0; // when to ask again for a file whose metadata read failed, not one that has none
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (query is null)
                {
                    using var list = await GetAsync(Client, p, "/printer/objects/list", ct);
                    var names = list.RootElement.GetProperty("result").GetProperty("objects").EnumerateArray()
                        .Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!);
                    (extruders, chamber) = KlipperReport.Pick(names);
                    query = KlipperReport.Query(extruders, chamber);
                }
                using var doc = await GetAsync(Client, p, "/printer/objects/query?" + query, ct);
                var seen = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); // the time of this status, not of the metadata read after it
                var status = doc.RootElement.GetProperty("result").GetProperty("status");
                var filename = status.TryGetProperty("print_stats", out var ps) && ps.TryGetProperty("filename", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null;
                if (filename != lastFile)
                {
                    lastFile = filename;
                    file = null;
                    fileWait = MetadataRetry;
                    fileRetryAt = string.IsNullOrEmpty(filename) ? 0 : seen; // ask now
                }
                if (fileRetryAt != 0 && seen >= fileRetryAt)
                {
                    // a file with no metadata is final (the pace alone gives the time left); a failed read is asked again later
                    var (info, final) = await FileInfoAsync(Client, p, filename!, ct);
                    file = info;
                    fileRetryAt = final ? 0 : seen + (long)fileWait.TotalMilliseconds;
                    if (!final) fileWait = TimeSpan.FromMilliseconds(Math.Min(MetadataRetryMax.TotalMilliseconds, fileWait.TotalMilliseconds * 2));
                }
                link.Job = KlipperReport.Parse(status, extruders!, chamber, file, seen);
                Interlocked.Exchange(ref link.Updated, seen);
                link.ErrorKind = null;
                link.State = Connected;
                wait = FirstRetry;
                await Task.Delay(PollEvery, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                var kind = ErrorKind(e);
                if (link.ErrorKind != kind) log.LogInformation("Klipper printer {Name}: {Kind}", p.Name, kind); // never the address
                link.ErrorKind = kind;
                link.State = Error;
                query = null; // a restarted printer may have other objects
                lastFile = null; // and the file read again: its metadata is not carried over to an answer without one
                file = null;
                fileRetryAt = 0;
                try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { return; }
                wait = TimeSpan.FromSeconds(Math.Min(60, wait.TotalSeconds * 2));
            }
        }
    }

    /// <summary>A file's slicer metadata, and whether that answer is final: a file with none (a 404, or no "result") is;
    /// a read that failed (a timeout, a dropped connection, a server error) is not, and is asked again later.</summary>
    private static async Task<(KlipperFileInfo? Info, bool Final)> FileInfoAsync(HttpClient http, KlipperPrinter p, string filename, CancellationToken ct)
    {
        try
        {
            using var doc = await GetAsync(http, p, "/server/files/metadata?filename=" + Uri.EscapeDataString(filename), ct);
            return (KlipperReport.ParseFile(doc.RootElement.GetProperty("result")), true);
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound)
        {
            return (null, true); // a file printed from elsewhere may have no metadata: the time left then comes from the pace alone
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or JsonException)
        {
            return (null, true); // an answer without usable metadata
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return (null, false);
        }
    }

    private static async Task<JsonDocument> GetAsync(HttpClient http, KlipperPrinter p, string pathAndQuery, CancellationToken ct)
    {
        var host = p.Host!.Contains(':') ? $"[{p.Host}]" : p.Host;
        using var req = new HttpRequestMessage(HttpMethod.Get, $"http://{host}:{p.Port}{pathAndQuery}");
        if (p.ApiKey is { } key) req.Headers.TryAddWithoutValidation("X-Api-Key", key);
        using var res = await http.SendAsync(req, ct);
        if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new HttpRequestException("auth", null, res.StatusCode);
        res.EnsureSuccessStatusCode();
        await using var body = await res.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(body, cancellationToken: ct);
    }

    /// <summary>The kind of a failure, for the phone and the settings page; never its text, which names the address.</summary>
    internal static string ErrorKind(Exception e) => e switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => "auth",
        HttpRequestException { StatusCode: not null } => "http",
        _ when Find<NotLocalException>(e) is not null => "notLocal",
        _ when Find<SocketException>(e) is { } s => s.SocketErrorCode switch
        {
            SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData => "dns",
            SocketError.ConnectionRefused => "refused",
            SocketError.TimedOut or SocketError.HostUnreachable or SocketError.NetworkUnreachable => "timeout",
            _ => "other",
        },
        TaskCanceledException or TimeoutException => "timeout",
        JsonException or KeyNotFoundException or InvalidOperationException => "notMoonraker",
        _ => "other",
    };

    private static T? Find<T>(Exception? e) where T : Exception
    {
        for (; e is not null; e = e.InnerException) if (e is T t) return t;
        return null;
    }

    /// <summary>
    /// Settings › Test with what the page sent: the saved key stands in for one left out. A printer the settings would drop
    /// is answered without a request: notLocal for an address off the local network (it would vanish on Save without a
    /// word otherwise), config for anything else.
    /// </summary>
    internal static Task<KlipperTestResult> TestTypedAsync(KlipperPrinter sent, KlipperConfig stored, CancellationToken ct, HttpClient? http = null) =>
        KlipperConfig.ForTest(sent, stored) is { } p
            ? TestAsync(p, ct, http)
            : Task.FromResult(new KlipperTestResult(false, KlipperConfig.IsPublicLiteral(sent.Host) ? "notLocal" : "config", null, null));

    /// <summary>Settings › Test: asks Moonraker for <c>/server/info</c> once.</summary>
    internal static async Task<KlipperTestResult> TestAsync(KlipperPrinter? p, CancellationToken ct, HttpClient? http = null)
    {
        if (p is null) return new(false, "config", null, null);
        try
        {
            using var doc = await GetAsync(http ?? Http, p, "/server/info", ct);
            var r = doc.RootElement.GetProperty("result");
            string? S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            // Moonraker names itself in both; a server that answers 200 without them is something else on that port
            if (S("klippy_state") is not { } state || S("moonraker_version") is not { } version) return new(false, "notMoonraker", null, null);
            return new(true, null, state[..Math.Min(state.Length, 32)], version[..Math.Min(version.Length, 64)]);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return new(false, ErrorKind(e), null, null);
        }
    }
}
