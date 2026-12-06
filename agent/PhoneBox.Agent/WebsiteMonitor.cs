using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// A site as the phone gets it: its id, name and the last check's result (up or down, the status code, the time to the
/// answer's headers, the kind of a failure and when it was checked). Never the address.
/// </summary>
public sealed record WebsiteStatus(string Id, string Name, string State, int? Code, int? Ms, string? ErrorKind, long? Checked);

/// <summary>The answer to Settings › Website status › Test. <see cref="Fingerprint"/> is the certificate the site presented, so a self-signed one can be pinned.</summary>
public sealed record WebsiteTestResult(bool Ok, int? Code, int? Ms, string? ErrorKind, string? Fingerprint);

/// <summary>
/// Checks the websites in the settings with a plain GET, each one only while a Website status widget on an enabled page or
/// an enabled "a website is down" rule uses it: every <see cref="WebsiteConfig.EverySec"/> seconds, one check at a time per
/// site however many phones look. No cookies, at most a few redirects, the certificate always checked (or pinned). The
/// body is read only for a site's "must contain" word, up to a small cap, and never leaves this computer. Only the kind of
/// a failure is kept: its text can name the address.
/// </summary>
public sealed class WebsiteMonitor(ConfigStore config, ILogger<WebsiteMonitor> log) : BackgroundService
{
    public const string WidgetType = "websites";
    public const string RuleTrigger = "website-down";
    internal const string Off = "off", Checking = "checking", Up = "up", Down = "down";
    internal const int MaxRedirects = 3;

    private sealed class Link
    {
        public required string Signature;
        public required CancellationTokenSource Stop;
        private readonly object _gate = new();
        private bool _ended;

        public void Cancel() { lock (_gate) if (!_ended) Stop.Cancel(); }
        public void End() { lock (_gate) { _ended = true; Stop.Dispose(); } }
        public volatile WebsiteStatus? Last;
        public Task? Work; // the running check, so a replacement can wait for the old one to stop
    }

    private readonly ConcurrentDictionary<string, Link> _links = new(StringComparer.Ordinal);

    /// <summary>For tests: how often the settings are read again, and a check interval below the settings' 30 s minimum.</summary>
    internal TimeSpan ConfigCheck { get; init; } = TimeSpan.FromSeconds(1);
    internal TimeSpan? CheckEvery { get; init; }

    /// <summary>The widget's answer: every site in the settings, in their order.</summary>
    public IReadOnlyList<WebsiteStatus> Snapshot() => Snapshot(config.Get().Websites);

    /// <summary>The widget's answer for <paramref name="cfg"/>, the configuration the caller also reads its switch from.</summary>
    public IReadOnlyList<WebsiteStatus> Snapshot(WebsiteConfig cfg) => cfg.Sites.Select(s =>
    {
        var link = cfg.Enabled ? _links.GetValueOrDefault(s.Id!) : null;
        if (link is null) return new WebsiteStatus(s.Id!, s.Name!, Off, null, null, null, null);
        if (link.Signature != Signature(s, cfg) || link.Last is not { } last) return new WebsiteStatus(s.Id!, s.Name!, Checking, null, null, null, null);
        return last with { Name = s.Name! };
    }).ToList();

    /// <summary>
    /// The first site that was down at its last check among <paramref name="names"/> (ids or names; empty = any), for the
    /// "a website is down" rule; null when none is. A site not checked yet is not down.
    /// </summary>
    public WebsiteStatus? FirstDown(IReadOnlyCollection<string> names)
    {
        var all = Snapshot();
        var picked = names.Count == 0 ? null : Picked(names, all.Select(s => (s.Id, s.Name)));
        return all.FirstOrDefault(s => s.State == Down && (picked is null || picked.Contains(s.Id)));
    }

    /// <summary>
    /// The ids of the sites <paramref name="wanted"/> names, in any letter case: an id first, so "home-server" is the site with
    /// that id even when another site is named "Home Server"; a name only when no site has it as its id.
    /// </summary>
    internal static HashSet<string> Picked(IEnumerable<string> wanted, IEnumerable<(string Id, string Name)> sites)
    {
        var list = sites.ToList();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var w in wanted)
        {
            var byId = list.Where(s => string.Equals(w, s.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            var hits = byId.Count > 0 ? byId : list.Where(s => string.Equals(w, s.Name, StringComparison.OrdinalIgnoreCase));
            foreach (var s in hits) ids.Add(s.Id);
        }
        return ids;
    }

    /// <summary>
    /// The sites in use: those a Website status widget on an enabled page (or in an enabled Smart Stack) lists, every one
    /// for a widget that lists none, and those an enabled "a website is down" rule names, every one for a rule that names
    /// none. Only these are checked; with neither, none is.
    /// </summary>
    internal static IEnumerable<WebsiteSite> InUse(AgentConfig c)
    {
        var wanted = new List<string>();
        var all = false;
        foreach (var w in c.Widgets(enabledPagesOnly: true).Where(w => w.Type == WidgetType))
        {
            var names = Split(w.Str("sites"), ',');
            if (names.Length == 0) all = true; else wanted.AddRange(names);
        }
        foreach (var r in c.Rules.Where(r => r.Enabled && r.When == RuleTrigger))
        {
            var names = Split(r.Match, '|');
            if (names.Length == 0) all = true; else wanted.AddRange(names);
        }
        if (all) return c.Websites.Sites;
        var picked = Picked(wanted, c.Websites.Sites.Select(s => (s.Id!, s.Name!)));
        return c.Websites.Sites.Where(s => picked.Contains(s.Id!));
    }

    internal static string[] Split(string? text, char by) =>
        (text ?? "").Split(by, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // JSON keeps the field boundaries: a '|' in an address or word cannot make two different sites look unchanged.
    internal static string Signature(WebsiteSite s, WebsiteConfig cfg) =>
        JsonSerializer.Serialize(new[] { s.Url, s.ExpectStatus?.ToString(), s.Contains, s.Fingerprint, cfg.EverySec.ToString() });

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var all = config.Get();
                var cfg = all.Websites;
                var wanted = cfg.Enabled ? InUse(all).ToDictionary(s => s.Id!, StringComparer.Ordinal) : [];
                var finished = new List<Task>();
                foreach (var (id, link) in _links)
                    if (!wanted.TryGetValue(id, out var s) || Signature(s, cfg) != link.Signature)
                    {
                        link.Cancel();
                        _links.TryRemove(id, out _);
                        if (link.Work is { } work) finished.Add(work);
                    }
                // a settings edit replaces a check only once the old one has stopped: never two for the same site
                if (finished.Count > 0) await Task.WhenAll(finished);
                foreach (var (id, s) in wanted)
                {
                    if (_links.ContainsKey(id)) continue;
                    var link = new Link { Signature = Signature(s, cfg), Stop = CancellationTokenSource.CreateLinkedTokenSource(ct) };
                    _links[id] = link;
                    var token = link.Stop.Token;
                    var every = CheckEvery ?? TimeSpan.FromSeconds(cfg.EverySec);
                    link.Work = Task.Run(async () =>
                    {
                        try { await RunAsync(s, every, link, token); }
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

    private async Task RunAsync(WebsiteSite s, TimeSpan every, Link link, CancellationToken ct)
    {
        // one client per site, made with its pin: the certificate check knows which site it is for
        using var http = NewClient(s.Fingerprint, null);
        while (!ct.IsCancellationRequested)
        {
            WebsiteStatus status;
            try { status = await CheckAsync(http, s, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            if (link.Last?.ErrorKind != status.ErrorKind || link.Last?.State != status.State)
                log.LogInformation("website {Name}: {State} {Kind}", s.Name, status.State, status.ErrorKind ?? ""); // never the address
            link.Last = status;
            try { await Task.Delay(every, ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>How long one check may take in all, the page's word included: past it, the site is down with "timeout".</summary>
    internal static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(15);

    /// <summary>
    /// One check of <paramref name="s"/>: up or down, with the status code, the time to the headers and the kind of a failure.
    /// The whole check, reading the page for its word too, ends within <paramref name="limit"/> (<see cref="CheckLimit"/>).
    /// </summary>
    internal static async Task<WebsiteStatus> CheckAsync(HttpClient http, WebsiteSite s, CancellationToken ct, TimeSpan? limit = null)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var watch = Stopwatch.StartNew();
        // HttpClient.Timeout stops at the headers with ResponseHeadersRead: a site that sends them and then stalls is
        // stopped here, so the next check of the site still comes
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(limit ?? CheckLimit);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, s.Url);
            using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            var ms = (int)Math.Min(int.MaxValue, watch.ElapsedMilliseconds);
            var code = (int)res.StatusCode;
            var expected = s.ExpectStatus is { } want ? code == want : code is >= 200 and < 400;
            if (!expected) return new(s.Id!, s.Name!, Down, code, ms, "status", now);
            if (s.Contains is { } word && !await ContainsAsync(res, word, deadline.Token)) return new(s.Id!, s.Name!, Down, code, ms, "word", now);
            return new(s.Id!, s.Name!, Up, code, ms, null, now);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // the time ran out: whatever the read threw when it was stopped (an IOException mid-body), it is a timeout
            return new(s.Id!, s.Name!, Down, null, null, deadline.IsCancellationRequested ? "timeout" : ErrorKind(e), now);
        }
    }

    /// <summary>
    /// Whether the first <see cref="WebsiteConfig.MaxBodyBytes"/> of the page hold <paramref name="word"/> (any letter case),
    /// read in the character set the answer declares; UTF-8 when it declares none or one .NET does not know.
    /// </summary>
    private static async Task<bool> ContainsAsync(HttpResponseMessage res, string word, CancellationToken ct)
    {
        await using var body = await res.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[WebsiteConfig.MaxBodyBytes];
        var read = 0;
        while (read < buffer.Length && await body.ReadAsync(buffer.AsMemory(read), ct) is var n and > 0) read += n;
        return CharSet(res.Content.Headers.ContentType?.CharSet).GetString(buffer, 0, read).Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    internal static Encoding CharSet(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Encoding.UTF8;
        name = name.Trim().Trim('"');
        // windows-1252 and the other code pages come from their provider, which may not be registered yet
        try { return Encoding.GetEncoding(name); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException) { }
        try { return CodePagesEncodingProvider.Instance.GetEncoding(name) ?? Encoding.UTF8; }
        catch (Exception e) when (e is ArgumentException or NotSupportedException) { return Encoding.UTF8; }
    }

    /// <summary>The kind of a failure, for the phone and the settings page; never its text, which can name the address.</summary>
    internal static string ErrorKind(Exception e) => e switch
    {
        _ when Find<AuthenticationException>(e) is not null => "tls",
        _ when Find<SocketException>(e) is { } s => s.SocketErrorCode switch
        {
            SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData => "dns",
            SocketError.ConnectionRefused => "refused",
            SocketError.TimedOut or SocketError.HostUnreachable or SocketError.NetworkUnreachable => "timeout",
            _ => "other",
        },
        OperationCanceledException or TimeoutException => "timeout",
        _ => "other",
    };

    private static T? Find<T>(Exception? e) where T : Exception
    {
        for (; e is not null; e = e.InnerException) if (e is T t) return t;
        return null;
    }

    /// <summary>
    /// A client for one site: a few redirects, no cookies, a timeout. The certificate is checked as the system does, or,
    /// with <paramref name="pin"/>, must be exactly the pinned one. <paramref name="seen"/>, when given, gets the
    /// fingerprint of the certificate the site presented, accepted or not (for Test).
    /// </summary>
    internal static HttpClient NewClient(string? pin, Action<string>? seen)
    {
        var pinned = pin is null ? null : Convert.FromHexString(pin);
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = MaxRedirects,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(8),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = DecompressionMethods.All,
            SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
                {
                    if (certificate is null) return false;
                    var hash = SHA256.HashData(certificate.GetRawCertData());
                    seen?.Invoke(Convert.ToHexString(hash).ToLowerInvariant());
                    return pinned is null ? errors == SslPolicyErrors.None : CryptographicOperations.FixedTimeEquals(hash, pinned);
                },
            },
        };
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneBox/" + AppPaths.Version);
        return http;
    }

    /// <summary>Settings › Test: one check of the site typed on the page, with the certificate it presented.</summary>
    internal static async Task<WebsiteTestResult> TestAsync(WebsiteSite? sent, CancellationToken ct)
    {
        if (sent is null || (!string.IsNullOrWhiteSpace(sent.Fingerprint) && MqttConfig.CleanFingerprint(sent.Fingerprint) is null)
            || WebsiteConfig.Normalized(sent) is not { } s) return new(false, null, null, "config", null);
        s.Id = "test";
        string? fingerprint = null;
        using var http = NewClient(s.Fingerprint, f => fingerprint ??= f);
        var r = await CheckAsync(http, s, ct);
        return new(r.State == Up, r.Code, r.Ms, r.ErrorKind, fingerprint);
    }
}
