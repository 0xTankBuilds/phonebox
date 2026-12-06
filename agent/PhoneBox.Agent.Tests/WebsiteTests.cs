using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

/// <summary>
/// Website status: a plain GET decides up or down, a site is checked only while a widget or an enabled rule uses it, and
/// the address never reaches the phone.
/// </summary>
public sealed class WebsiteTests : IDisposable
{
    private readonly string _configPath = Path.Combine(Path.GetTempPath(), $"phonebox-websites-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        try { File.Delete(_configPath); } catch (IOException) { }
    }

    private static WebsiteSite Site(string url, string name = "Site", int? expect = null, string? contains = null, string? pin = null) =>
        new() { Id = "site", Name = name, Url = url, ExpectStatus = expect, Contains = contains, Fingerprint = pin };

    [Fact(DisplayName = "Sites need an http or https address, get unique names and ids, at most eight, and a check every 30 s or more")]
    public void ConfigRules()
    {
        var c = WebsiteConfig.Normalized(new WebsiteConfig
        {
            Enabled = true,
            EverySec = 5,
            Sites = [
                new() { Name = "Home", Url = " https://home.example/health?token=abc " },
                new() { Name = "FTP", Url = "ftp://files.example" },
                new() { Name = "Login", Url = "https://user:pass@site.example" },
                new() { Name = "Relative", Url = "/status" },
                new() { Name = "Home", Url = "http://192.168.1.10:8096", ExpectStatus = 999, Fingerprint = "AB:" + new string('c', 62) },
                new() { Url = "https://nas.example" },
                new() { Name = "Jellyfin Server!", Url = "http://10.0.0.2", ExpectStatus = 401, Contains = "  Jellyfin  " },
                new() { Name = "4", Url = "http://a.example" }, new() { Name = "5", Url = "http://b.example" },
                new() { Name = "6", Url = "http://c.example" }, new() { Name = "7", Url = "http://d.example" },
                new() { Name = "8", Url = "http://e.example" }, new() { Name = "9", Url = "http://f.example" },
            ],
        });
        Assert.Equal(WebsiteConfig.MinEverySec, c.EverySec);
        Assert.Equal(["Home", "Home 2", "Website", "Jellyfin Server!", "4", "5", "6", "7"], c.Sites.Select(s => s.Name));
        Assert.Equal(["home", "home-2", "website", "jellyfin-server", "4", "5", "6", "7"], c.Sites.Select(s => s.Id));
        Assert.Equal("https://home.example/health?token=abc", c.Sites[0].Url);
        Assert.Null(c.Sites[1].ExpectStatus); // not a status code
        Assert.Equal("ab" + new string('c', 62), c.Sites[1].Fingerprint);
        Assert.Equal(401, c.Sites[3].ExpectStatus);
        Assert.Equal("Jellyfin", c.Sites[3].Contains);
        Assert.Equal(WebsiteConfig.DefaultEverySec, WebsiteConfig.Normalized(new WebsiteConfig()).EverySec);
        Assert.Equal(WebsiteConfig.MaxEverySec, WebsiteConfig.Normalized(new WebsiteConfig { EverySec = 99999 }).EverySec);
    }

    [Fact(DisplayName = "A blank draft is discarded, but a populated site with a bad address or pin is rejected")]
    public void InvalidSites()
    {
        Assert.Null(WebsiteConfig.Invalid(new WebsiteConfig { Sites = [new WebsiteSite()] }));
        Assert.Null(WebsiteConfig.Invalid(new WebsiteConfig { Sites = [Site("https://ok.example")] }));
        Assert.Equal("A site has no http or https address", WebsiteConfig.Invalid(new WebsiteConfig { Sites = [new WebsiteSite { Name = "FTP", Url = "ftp://files.example" }] }));
        Assert.Equal("A site's pinned certificate is not a SHA-256 fingerprint",
            WebsiteConfig.Invalid(new WebsiteConfig { Sites = [Site("https://ok.example", pin: new string('c', 63))] }));
    }

    [Fact(DisplayName = "A signature keeps fields apart when an address or word contains a separator")]
    public void SignatureKeepsFieldsApart()
    {
        var cfg = new WebsiteConfig { EverySec = 60 };
        var a = Site("http://a.example/|200", contains: "foo");
        var b = Site("http://a.example/", expect: 200, contains: "|foo");
        Assert.NotEqual(WebsiteMonitor.Signature(a, cfg), WebsiteMonitor.Signature(b, cfg));
        Assert.Equal(WebsiteMonitor.Signature(a, cfg), WebsiteMonitor.Signature(Site(a.Url!, contains: a.Contains), cfg));
    }

    [Fact(DisplayName = "The settings file's section is \"websites\", off unless it says true, and the address stays out of the phone's config")]
    public void SavedSection()
    {
        var store = new ConfigStore(_configPath);
        Assert.False(store.Get().Websites.Enabled);
        Assert.Null(store.Save("""{ "websites": { "enabled": true, "sites": [ { "name": "Home", "url": "https://home.example/?token=s3cret" } ] } }"""));
        Assert.True(store.Get().Websites.Configured);
        Assert.Equal("home", store.Get().Websites.Sites.Single().Id);
        Assert.DoesNotContain("s3cret", JsonSerializer.Serialize(store.Get().ToPublic()));
        Assert.DoesNotContain("home.example", JsonSerializer.Serialize(store.Get().ToPublic()));
    }

    [Fact(DisplayName = "Only /api/websites is reachable from the phone; the test stays on this computer")]
    public void LanAllowList()
    {
        Assert.True(Lan.AllowedOverLan(new PathString("/api/websites")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/websites/test")));
    }

    [Fact(DisplayName = "Any 2xx or 3xx is up unless a status is expected; anything else is down with its code")]
    public async Task StatusCodes()
    {
        await using var web = new FakeSite();
        using var http = WebsiteMonitor.NewClient(null, null);
        var ok = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/ok")), CancellationToken.None);
        Assert.Equal(("up", 200, (string?)null), (ok.State, ok.Code, ok.ErrorKind));
        Assert.NotNull(ok.Ms);
        Assert.NotNull(ok.Checked);
        var notModified = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/304")), CancellationToken.None);
        Assert.Equal(("up", 304), (notModified.State, notModified.Code));
        var down = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/503")), CancellationToken.None);
        Assert.Equal(("down", 503, "status"), (down.State, down.Code, down.ErrorKind));
        var expected = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/401"), expect: 401), CancellationToken.None);
        Assert.Equal(("up", 401), (expected.State, expected.Code));
        var unexpected = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/ok"), expect: 401), CancellationToken.None);
        Assert.Equal(("down", "status"), (unexpected.State, unexpected.ErrorKind));
        Assert.All(web.Methods, m => Assert.Equal("GET", m));
    }

    [Fact(DisplayName = "The must-contain word is looked for in the first 64 KB only, in any letter case")]
    public async Task Word()
    {
        await using var web = new FakeSite();
        using var http = WebsiteMonitor.NewClient(null, null);
        Assert.Equal("up", (await WebsiteMonitor.CheckAsync(http, Site(web.Url("/ok"), contains: "all GOOD"), CancellationToken.None)).State);
        var missing = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/ok"), contains: "maintenance"), CancellationToken.None);
        Assert.Equal(("down", 200, "word"), (missing.State, missing.Code, missing.ErrorKind));
        // the word sits past the cap: it is never read
        var late = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/big"), contains: "needle"), CancellationToken.None);
        Assert.Equal(("down", "word"), (late.State, late.ErrorKind));
    }

    [Fact(DisplayName = "A few redirects are followed, a loop is not, and no cookie is ever sent back")]
    public async Task RedirectsAndCookies()
    {
        await using var web = new FakeSite();
        using var http = WebsiteMonitor.NewClient(null, null);
        var moved = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/moved"), contains: "all good"), CancellationToken.None);
        Assert.Equal(("up", 200), (moved.State, moved.Code));
        var loop = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/loop")), CancellationToken.None);
        Assert.Equal(302, loop.Code); // the redirect it stopped at (still a 3xx: up, as the issue agreed)
        Assert.True(web.Paths.Count(p => p == "/loop") <= WebsiteMonitor.MaxRedirects + 1);
        await WebsiteMonitor.CheckAsync(http, Site(web.Url("/cookie")), CancellationToken.None);
        await WebsiteMonitor.CheckAsync(http, Site(web.Url("/cookie")), CancellationToken.None);
        Assert.All(web.Cookies, c => Assert.Null(c));
    }

    [Fact(DisplayName = "Nothing listening is \"refused\", and an address that is not a site is a config error in Test")]
    public async Task Failures()
    {
        using var http = WebsiteMonitor.NewClient(null, null);
        var port = TestPorts.Reserve();
        var refused = await WebsiteMonitor.CheckAsync(http, Site($"http://127.0.0.1:{port}/"), CancellationToken.None);
        Assert.Equal(("down", "refused", (int?)null), (refused.State, refused.ErrorKind, refused.Code));
        Assert.Equal("config", (await WebsiteMonitor.TestAsync(new WebsiteSite { Url = "ftp://x.example" }, CancellationToken.None)).ErrorKind);
        Assert.Equal("config", (await WebsiteMonitor.TestAsync(null, CancellationToken.None)).ErrorKind);
    }

    [Fact(DisplayName = "A self-signed certificate is refused unless it is the pinned one; Test shows its fingerprint")]
    public async Task PinnedCertificate()
    {
        using var cert = MqttTestBroker.Certificate();
        var fingerprint = MqttTestBroker.Fingerprint(cert);
        await using var tls = new FakeTlsSite(cert);
        var url = $"https://127.0.0.1:{tls.Port}/";

        var refused = await WebsiteMonitor.TestAsync(new WebsiteSite { Name = "NAS", Url = url }, CancellationToken.None);
        Assert.False(refused.Ok);
        Assert.Equal("tls", refused.ErrorKind);
        Assert.Equal(fingerprint, refused.Fingerprint); // what Settings offers to pin

        var pinned = await WebsiteMonitor.TestAsync(new WebsiteSite { Name = "NAS", Url = url, Fingerprint = fingerprint }, CancellationToken.None);
        Assert.True(pinned.Ok);
        Assert.Equal(200, pinned.Code);

        var other = await WebsiteMonitor.TestAsync(new WebsiteSite { Name = "NAS", Url = url, Fingerprint = new string('0', 64) }, CancellationToken.None);
        Assert.Equal("tls", other.ErrorKind);
    }

    [Fact(DisplayName = "A site is checked only while a widget or an enabled rule uses it, and the phone never gets its address")]
    public async Task ChecksOnlyWhileUsed()
    {
        await using var web = new FakeSite();
        var store = new ConfigStore(_configPath);
        string Config(string widgets, string rules = "[]") => $$"""
            { "websites": { "enabled": true, "sites": [
                { "name": "Home", "url": "{{web.Url("/ok")}}?token=s3cret" },
                { "name": "Down", "url": "{{web.Url("/503")}}" } ] },
              "rules": {{rules}},
              "pages": [ { "id": "p", "title": "P", "widgets": [ {{widgets}} ] } ] }
            """;
        const string clock = """{ "type": "clock", "x": 0, "y": 0, "w": 4, "h": 3 }""";
        Assert.Null(store.Save(Config(clock)));
        var monitor = new WebsiteMonitor(store, NullLogger<WebsiteMonitor>.Instance)
        {
            ConfigCheck = TimeSpan.FromMilliseconds(50), CheckEvery = TimeSpan.FromMilliseconds(100),
        };
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(400);
            Assert.Empty(web.Paths); // nothing uses a site: nothing is asked
            Assert.All(monitor.Snapshot(), s => Assert.Equal("off", s.State));

            // a widget that lists Home only: Down is never asked
            Assert.Null(store.Save(Config("""{ "type": "websites", "x": 0, "y": 0, "w": 4, "h": 3, "options": { "sites": "home" } }""")));
            await Until(() => monitor.Snapshot()[0].State == "up");
            Assert.Equal("off", monitor.Snapshot()[1].State);
            Assert.DoesNotContain("/503", web.Paths);

            var phone = JsonSerializer.Serialize(new { enabled = true, sites = monitor.Snapshot() });
            Assert.DoesNotContain("127.0.0.1", phone);
            Assert.DoesNotContain("s3cret", phone);
            var fields = JsonNode.Parse(phone)!["sites"]!.AsArray().SelectMany(x => x!.AsObject().Select(kv => kv.Key)).Distinct().Order();
            Assert.Equal(["Checked", "Code", "ErrorKind", "Id", "Ms", "Name", "State"], fields);

            // an enabled rule that names Down: it is checked too, and the rule sees it down
            Assert.Null(store.Save(Config(clock, """[ { "name": "Down", "when": "website-down", "match": "Down", "then": "notify" } ]""")));
            await Until(() => monitor.Snapshot()[1].State == "down");
            Assert.Equal("off", monitor.Snapshot()[0].State);
            Assert.Equal("Down", monitor.FirstDown(["down"])!.Name);
            Assert.Equal("Down", monitor.FirstDown([])!.Name);
            Assert.Null(monitor.FirstDown(["home"]));

            // the rule turned off: nothing is asked any more
            Assert.Null(store.Save(Config(clock, """[ { "name": "Down", "enabled": false, "when": "website-down", "then": "notify" } ]""")));
            await Until(() => monitor.Snapshot().All(s => s.State == "off"));
            await Task.Delay(200);
            var count = web.Paths.Count;
            await Task.Delay(400);
            Assert.Equal(count, web.Paths.Count);
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact(DisplayName = "Widgets and rules pick sites by id or name; one that names none uses them all")]
    public void InUse()
    {
        var store = new ConfigStore(_configPath);
        Assert.Null(store.Save("""
            { "websites": { "enabled": true, "sites": [ { "name": "Home", "url": "http://a.example" }, { "name": "NAS box", "url": "http://b.example" }, { "name": "Blog", "url": "http://c.example" } ] },
              "rules": [ { "name": "r", "when": "website-down", "match": "nas-box", "then": "notify" } ],
              "pages": [ { "id": "p", "title": "P", "widgets": [ { "type": "websites", "x": 0, "y": 0, "w": 4, "h": 3, "options": { "sites": " HOME , nobody " } } ] },
                         { "id": "q", "title": "Q", "enabled": false, "widgets": [ { "type": "websites", "x": 0, "y": 0, "w": 4, "h": 3 } ] } ] }
            """));
        Assert.Equal(["home", "nas-box"], WebsiteMonitor.InUse(store.Get()).Select(s => s.Id));
        Assert.Null(store.Save("""
            { "websites": { "enabled": true, "sites": [ { "name": "Home", "url": "http://a.example" }, { "name": "Blog", "url": "http://c.example" } ] },
              "rules": [ { "name": "r", "when": "website-down", "then": "notify" } ] }
            """));
        Assert.Equal(["home", "blog"], WebsiteMonitor.InUse(store.Get()).Select(s => s.Id));
    }

    [Fact(DisplayName = "A site that sends its headers and then stalls is down with \"timeout\" once the check's time is up")]
    public async Task StallAfterHeaders()
    {
        await using var web = new FakeSite();
        using var http = WebsiteMonitor.NewClient(null, null);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var r = await WebsiteMonitor.CheckAsync(http, Site(web.Url("/stall"), contains: "never"), CancellationToken.None, TimeSpan.FromMilliseconds(500));
        Assert.Equal(("down", "timeout"), (r.State, r.ErrorKind));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), watch.Elapsed.ToString());
        // the caller stopping is not a timeout: it ends the check
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WebsiteMonitor.CheckAsync(http, Site(web.Url("/stall"), contains: "never"), stop.Token));
    }

    [Fact(DisplayName = "The page is read in the character set it declares, UTF-8 when it declares none it knows")]
    public async Task CharacterSet()
    {
        await using var web = new FakeSite();
        using var http = WebsiteMonitor.NewClient(null, null);
        Assert.Equal("up", (await WebsiteMonitor.CheckAsync(http, Site(web.Url("/latin1"), contains: "café"), CancellationToken.None)).State);
        Assert.Equal("up", (await WebsiteMonitor.CheckAsync(http, Site(web.Url("/cp1252"), contains: "CAFÉ"), CancellationToken.None)).State);
        Assert.Equal(1252, WebsiteMonitor.CharSet("windows-1252").CodePage);
        Assert.Same(Encoding.UTF8, WebsiteMonitor.CharSet("no-such-charset"));
        Assert.Same(Encoding.UTF8, WebsiteMonitor.CharSet(null));
    }

    [Fact(DisplayName = "Saved ids stay when another site is removed, typed names are never taken by a number, a renamed site gets a new id")]
    public void StableIds()
    {
        WebsiteConfig Norm(params WebsiteSite[] sites) => WebsiteConfig.Normalized(new WebsiteConfig { Sites = [.. sites] });
        var first = Norm(new() { Name = "Status!", Url = "http://a.example" }, new() { Name = "Status?", Url = "http://b.example" });
        Assert.Equal(["status", "status-2"], first.Sites.Select(s => s.Id));
        // the first one removed: the second keeps the id a rule may name
        Assert.Equal("status-2", Norm(first.Sites[1]).Sites.Single().Id);
        // "Spare" renamed to "Home" next to a "Home 2": it takes "Home 3", the typed "Home 2" keeps its name
        var names = Norm(new() { Name = "Home", Url = "http://a.example" }, new() { Name = "Home", Url = "http://b.example" }, new() { Name = "Home 2", Url = "http://c.example" });
        Assert.Equal(["Home", "Home 3", "Home 2"], names.Sites.Select(s => s.Name));
        // an id that does not fit the name any more (the site was renamed by hand) or is taken twice is made again
        var renamed = Norm(new() { Id = "blog", Name = "Shop", Url = "http://a.example" }, new() { Id = "cart-02", Name = "Cart", Url = "http://b.example" },
            new() { Id = "a", Name = "A!", Url = "http://c.example" }, new() { Id = "a", Name = "A?", Url = "http://d.example" });
        Assert.Equal(["shop", "cart", "a", "a-2"], renamed.Sites.Select(s => s.Id));
    }

    [Fact(DisplayName = "An entry picks the site with that id before a site with that name")]
    public void IdBeforeName()
    {
        (string, string)[] sites = [("home-server", "Home Server"), ("home-server-2", "home-server")];
        Assert.Equal(["home-server"], WebsiteMonitor.Picked(["HOME-SERVER"], sites));
        Assert.Equal(["home-server"], WebsiteMonitor.Picked(["home server"], sites));
        Assert.Equal(["home-server-2"], WebsiteMonitor.Picked(["home-server-2"], sites));
        Assert.Empty(WebsiteMonitor.Picked(["nobody"], sites));
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition());
    }

    /// <summary>A small web server on loopback with a few fixed answers.</summary>
    private sealed class FakeSite : IAsyncDisposable
    {
        private readonly HttpListener _server = TestPorts.Listen();
        private readonly Task _loop;
        private readonly ConcurrentQueue<string> _paths = new();
        private readonly ConcurrentQueue<string> _methods = new();
        private readonly ConcurrentQueue<string?> _cookies = new();
        public List<string> Paths => [.. _paths];
        public List<string> Methods => [.. _methods];
        public List<string?> Cookies => [.. _cookies];

        public FakeSite() => _loop = Task.Run(Serve);

        public string Url(string path) => _server.Prefixes.Single().TrimEnd('/') + path;

        private async Task Serve()
        {
            while (_server.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _server.GetContextAsync(); } catch { return; }
                var path = ctx.Request.Url!.AbsolutePath;
                _paths.Enqueue(path);
                _methods.Enqueue(ctx.Request.HttpMethod);
                var res = ctx.Response;
                var body = "<html>All good</html>";
                var encoding = Encoding.UTF8;
                if (path == "/stall")
                {
                    // the headers and a first piece of the page, then nothing: the check must give up on its own
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            res.SendChunked = true;
                            await res.OutputStream.WriteAsync("<html>"u8.ToArray());
                            await res.OutputStream.FlushAsync();
                            await Task.Delay(TimeSpan.FromSeconds(20));
                            res.Close();
                        }
                        catch { }
                    });
                    continue;
                }
                switch (path)
                {
                    case "/304": res.StatusCode = 304; body = ""; break;
                    case "/401": res.StatusCode = 401; break;
                    case "/503": res.StatusCode = 503; body = "maintenance"; break;
                    case "/moved": res.StatusCode = 302; res.RedirectLocation = "/ok"; body = ""; break;
                    case "/loop": res.StatusCode = 302; res.RedirectLocation = "/loop"; body = ""; break;
                    case "/cookie": _cookies.Enqueue(ctx.Request.Headers["Cookie"]); res.AppendHeader("Set-Cookie", "session=abc; Path=/"); break;
                    case "/big": body = new string('x', WebsiteConfig.MaxBodyBytes + 100) + "needle"; break;
                    case "/latin1": res.ContentType = "text/html; charset=iso-8859-1"; body = "<html>Café ouvert</html>"; encoding = Encoding.Latin1; break;
                    case "/cp1252": res.ContentType = "text/html; charset=\"windows-1252\""; body = "<html>Café ouvert</html>"; encoding = Encoding.Latin1; break;
                }
                var bytes = encoding.GetBytes(body);
                try { if (bytes.Length > 0) await res.OutputStream.WriteAsync(bytes); res.Close(); } catch { }
            }
        }

        public async ValueTask DisposeAsync()
        {
            try { _server.Close(); } catch (HttpListenerException) { }
            try { await _loop; } catch { }
        }
    }

    /// <summary>An https site with its own certificate: answers 200 to any request.</summary>
    private sealed class FakeTlsSite : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly X509Certificate2 _cert;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public FakeTlsSite(X509Certificate2 cert)
        {
            _cert = cert;
            _listener.Start();
            _loop = Task.Run(Serve);
        }

        private async Task Serve()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_stop.Token); } catch { return; }
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        try
                        {
                            await using var ssl = new SslStream(client.GetStream());
                            await ssl.AuthenticateAsServerAsync(_cert);
                            var buffer = new byte[4096];
                            var seen = "";
                            while (!seen.Contains("\r\n\r\n") && await ssl.ReadAsync(buffer) is var n && n > 0) seen += Encoding.ASCII.GetString(buffer, 0, n);
                            await ssl.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"u8.ToArray());
                        }
                        catch { } // the client refused the certificate
                    }
                });
            }
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            _listener.Stop();
            try { await _loop; } catch { }
        }
    }
}
