using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>The answer to Settings › OctoPrint › Test: whether OctoPrint answered, its version and the printer's state.</summary>
public sealed record OctoPrintTestResult(bool Ok, string? ErrorKind, string? Version, string? State);

/// <summary>
/// Turns OctoPrint's <c>/api/job</c> and <c>/api/printer</c> answers into a <see cref="KlipperJob"/>, the shape the
/// printer widgets on the phone already draw. Pure, so the tests feed it saved answers.
/// </summary>
internal static class OctoPrintReport
{
    /// <summary>
    /// The job's state in the printer widgets' words (printing, paused, complete, cancelled, error, standby) from OctoPrint's
    /// state text, plus "offline" for an OctoPrint that has no connection to its printer. <paramref name="completion"/>
    /// tells a finished job (OctoPrint keeps it at 100 %) from an idle printer.
    /// </summary>
    internal static string Status(string? state, double? completion, bool hasFile)
    {
        var s = state ?? "";
        if (s.StartsWith("Error", StringComparison.OrdinalIgnoreCase) || s.Contains("after error", StringComparison.OrdinalIgnoreCase)) return "error";
        if (s.StartsWith("Paus", StringComparison.OrdinalIgnoreCase)) return "paused"; // Pausing, Paused
        if (s.StartsWith("Cancel", StringComparison.OrdinalIgnoreCase)) return "cancelled";
        if (s.StartsWith("Printing", StringComparison.OrdinalIgnoreCase) || s.StartsWith("Starting", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("Resuming", StringComparison.OrdinalIgnoreCase) || s.StartsWith("Finishing", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("Sending", StringComparison.OrdinalIgnoreCase) || s.StartsWith("Transferring", StringComparison.OrdinalIgnoreCase)) return "printing";
        if (s.StartsWith("Operational", StringComparison.OrdinalIgnoreCase) || s.StartsWith("Ready", StringComparison.OrdinalIgnoreCase))
            return hasFile && completion is >= 100 ? "complete" : "standby";
        // Offline, Opening serial connection, Detecting…, Connecting, Closed: OctoPrint runs, the printer is not connected
        return "offline";
    }

    /// <summary>The job from <c>/api/job</c> and, when the printer is connected, <c>/api/printer</c>; null when the answer is not one.</summary>
    internal static KlipperJob? Parse(JsonElement job, JsonElement? printer, long now)
    {
        if (job.ValueKind != JsonValueKind.Object) return null;
        var progress = Obj(job, "progress");
        var info = Obj(job, "job");
        var file = Obj(info, "file");
        var name = Text(file, "display", 255) ?? Text(file, "name", 255) ?? Text(file, "path", 255);
        var completion = Num(progress, "completion");
        var status = Status(Text(job, "state", 64), completion, name is not null);
        var printing = status is "printing" or "paused";

        var p = completion is { } c ? Math.Clamp(c, 0, 100) : (double?)null;
        double? elapsed = Num(progress, "printTime");
        double? remaining = null;
        if (printing)
        {
            // OctoPrint's own estimate first (its analysis, blended with the pace so far); else the pace alone
            remaining = Num(progress, "printTimeLeft");
            if (remaining is null && p is > 1 and < 100 && elapsed is > 0) remaining = elapsed.Value * (100 - p.Value) / p.Value;
            if (remaining is { } left) remaining = Math.Round(Math.Max(0, left));
        }

        var temps = printer is { ValueKind: JsonValueKind.Object } pr ? Obj(pr, "temperature") : null;
        var tools = new List<KlipperTool>();
        if (temps is { } t)
            foreach (var prop in t.EnumerateObject())
            {
                if (!prop.Name.StartsWith("tool", StringComparison.Ordinal)
                    || !int.TryParse(prop.Name.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index > 7) continue;
                if (Temp(prop.Value, "actual") is not { } actual) continue;
                tools.Add(new KlipperTool(index, actual, Temp(prop.Value, "target"), null, null, false));
            }
        tools.Sort((a, b) => a.Index.CompareTo(b.Index));
        var bed = Obj(temps, "bed");
        var chamber = Obj(temps, "chamber");

        return new KlipperJob(
            status,
            p is { } pc && status is not "standby" and not "offline" ? (int)Math.Floor(pc) : null,
            remaining,
            remaining is null ? null : now,
            elapsed is { } e ? Math.Round(e) : null,
            null, null, // OctoPrint itself does not know the layers
            KlipperReport.FileName(name),
            status is "error" ? Text(job, "error", 160) ?? Text(job, "state", 160) : null,
            Temp(bed, "actual"), Temp(bed, "target"),
            Temp(chamber, "actual"),
            tools);
    }

    private static JsonElement? Obj(JsonElement? o, string name) =>
        o is { ValueKind: JsonValueKind.Object } e && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static string? Text(JsonElement? o, string name, int max)
    {
        if (o is not { ValueKind: JsonValueKind.Object } e || !e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String) return null;
        var s = new string((v.GetString() ?? "").Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return s.Length == 0 ? null : s.Length > max ? s[..max] : s;
    }

    private static double? Num(JsonElement? o, string name)
    {
        if (o is not { ValueKind: JsonValueKind.Object } e || !e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out var d)) return null;
        return double.IsFinite(d) && Math.Abs(d) < 1e9 ? d : null;
    }

    /// <summary>A temperature, to a tenth of a degree.</summary>
    private static double? Temp(JsonElement? o, string name) => Num(o, name) is { } d ? Math.Round(d, 1) : null;
}

/// <summary>
/// Polls the OctoPrint printers in the settings through OctoPrint's REST API, each one only while an OctoPrint printer widget
/// on an enabled page shows it: <c>/api/job</c> and <c>/api/printer</c> every few seconds. It sends no command and calls
/// nothing that changes the printer. Only the kind of an error is kept: its text names the printer's address.
/// </summary>
public sealed class OctoPrintMonitor(ConfigStore config, ILogger<OctoPrintMonitor> log) : BackgroundService
{
    public const string WidgetType = "octoprint";
    internal const string Off = "off", Connecting = "connecting", Connected = "connected", Error = "error";

    private sealed class Link
    {
        public required string Signature;
        public required CancellationTokenSource Stop;
        private readonly object _gate = new();
        private bool _ended;

        public void Cancel() { lock (_gate) if (!_ended) Stop.Cancel(); }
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

    /// <summary>The same client as the Klipper printers': local addresses only, no redirects, no proxy, 1 MB at most.</summary>
    private static readonly HttpClient Http = KlipperMonitor.NewClient(Dns.GetHostAddressesAsync);

    /// <summary>The client the monitor asks printers with; a test passes one with its own resolver.</summary>
    internal HttpClient Client { get; init; } = Http;

    /// <summary>The widget's answer: every printer in the settings, in their order.</summary>
    public IReadOnlyList<KlipperPrinterStatus> Snapshot() => Snapshot(config.Get().OctoPrint);

    /// <summary>The widget's answer for <paramref name="cfg"/>, the configuration the caller also reads its switch from.</summary>
    public IReadOnlyList<KlipperPrinterStatus> Snapshot(OctoPrintConfig cfg)
    {
        return cfg.Printers.Select(p =>
        {
            var link = cfg.Enabled ? _links.GetValueOrDefault(Key(p)) : null;
            if (link is null) return new KlipperPrinterStatus(p.Name!, Off, null, null, null);
            if (link.Signature != Signature(p)) return new KlipperPrinterStatus(p.Name!, Connecting, null, null, null);
            var at = Interlocked.Read(ref link.Updated);
            return new KlipperPrinterStatus(p.Name!, link.State, link.ErrorKind, at > 0 ? at : null, link.Job);
        }).ToList();
    }

    /// <summary>The printers an OctoPrint printer widget on an enabled page (or in an enabled Smart Stack) shows: every one for
    /// a widget with no printer name, else the one with that name. Only these are polled; with no such widget, none is.</summary>
    internal static IEnumerable<OctoPrintPrinter> Shown(AgentConfig c)
    {
        var names = c.Widgets(enabledPagesOnly: true).Where(w => w.Type == WidgetType).Select(w => (w.Str("printer") ?? "").Trim()).ToList();
        if (names.Count == 0) return [];
        if (names.Contains("")) return c.OctoPrint.Printers;
        return c.OctoPrint.Printers.Where(p => names.Contains(p.Name!, StringComparer.OrdinalIgnoreCase));
    }

    private static string Key(OctoPrintPrinter p) => p.Name!;
    private static string Signature(OctoPrintPrinter p) => $"{p.Host}|{p.Port}|{p.ApiKey}";

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var all = config.Get();
                var wanted = all.OctoPrint.Enabled ? Shown(all).ToDictionary(Key, p => p, StringComparer.OrdinalIgnoreCase) : [];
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

    private async Task RunAsync(OctoPrintPrinter p, Link link, CancellationToken ct)
    {
        var wait = FirstRetry;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var job = await GetAsync(Client, p, "/api/job", ct);
                var seen = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                using var printer = await PrinterAsync(Client, p, ct);
                link.Job = OctoPrintReport.Parse(job.RootElement, printer?.RootElement, seen);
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
                if (link.ErrorKind != kind) log.LogInformation("OctoPrint printer {Name}: {Kind}", p.Name, kind); // never the address
                link.ErrorKind = kind;
                link.State = Error;
                try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { return; }
                wait = TimeSpan.FromSeconds(Math.Min(60, wait.TotalSeconds * 2));
            }
        }
    }

    /// <summary>The temperatures and the printer's state; null while OctoPrint has no connection to the printer (409).</summary>
    private static async Task<JsonDocument?> PrinterAsync(HttpClient http, OctoPrintPrinter p, CancellationToken ct)
    {
        try { return await GetAsync(http, p, "/api/printer?exclude=sd,history", ct); }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Conflict) { return null; }
    }

    private static async Task<JsonDocument> GetAsync(HttpClient http, OctoPrintPrinter p, string pathAndQuery, CancellationToken ct)
    {
        var host = p.Host!.Contains(':') ? $"[{p.Host}]" : p.Host;
        using var req = new HttpRequestMessage(HttpMethod.Get, $"http://{host}:{p.Port}{pathAndQuery}");
        if (p.ApiKey is { } key) req.Headers.TryAddWithoutValidation("X-Api-Key", key);
        using var res = await http.SendAsync(req, ct);
        if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new HttpRequestException("auth", null, res.StatusCode);
        res.EnsureSuccessStatusCode();
        await using var body = await res.Content.ReadAsStreamAsync(ct);
        var doc = await JsonDocument.ParseAsync(body, cancellationToken: ct);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) { doc.Dispose(); throw new JsonException("not an object"); }
        return doc;
    }

    /// <summary>The kind of a failure, as for the Klipper printers; an answer that is not OctoPrint's is "notOctoPrint".</summary>
    internal static string ErrorKind(Exception e) => KlipperMonitor.ErrorKind(e) switch
    {
        "notMoonraker" => "notOctoPrint",
        var kind => kind,
    };

    /// <summary>
    /// Settings › Test with what the page sent: the saved key stands in for one left out. A printer the settings would drop
    /// is answered without a request: notLocal for an address off the local network, config for anything else.
    /// </summary>
    internal static Task<OctoPrintTestResult> TestTypedAsync(OctoPrintPrinter sent, OctoPrintConfig stored, CancellationToken ct, HttpClient? http = null) =>
        OctoPrintConfig.ForTest(sent, stored) is { } p
            ? TestAsync(p, ct, http)
            : Task.FromResult(new OctoPrintTestResult(false, KlipperConfig.IsPublicLiteral(sent.Host) ? "notLocal" : "config", null, null));

    /// <summary>Settings › Test: asks <c>/api/version</c> (which needs a valid key) and then the job's state, once.</summary>
    internal static async Task<OctoPrintTestResult> TestAsync(OctoPrintPrinter? p, CancellationToken ct, HttpClient? http = null)
    {
        if (p is null) return new(false, "config", null, null);
        if (p.ApiKey is null) return new(false, "auth", null, null); // OctoPrint answers nothing useful without one
        try
        {
            http ??= Http;
            string? version;
            using (var doc = await GetAsync(http, p, "/api/version", ct))
            {
                var r = doc.RootElement;
                // OctoPrint names itself in "text" ("OctoPrint 1.10.3") and gives its API version; anything else is not it
                if (!r.TryGetProperty("api", out var api) || api.ValueKind != JsonValueKind.String
                    || !r.TryGetProperty("server", out var server) || server.ValueKind != JsonValueKind.String)
                    return new(false, "notOctoPrint", null, null);
                var v = server.GetString()!;
                version = v[..Math.Min(v.Length, 32)];
            }
            using var job = await GetAsync(http, p, "/api/job", ct);
            var state = job.RootElement.TryGetProperty("state", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            return new(true, null, version, state is null ? null : state[..Math.Min(state.Length, 48)]);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return new(false, ErrorKind(e), null, null);
        }
    }
}
