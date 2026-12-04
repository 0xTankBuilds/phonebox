using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// Settings › Phone connection › Wi-Fi ADB (#1213) against a fake adb that logs its arguments and the line it read from
/// standard input (never the real adb, and never a phone). Every test that gets past the checks first makes sure the
/// agent's own lookup lands on the fake.
/// </summary>
[Collection("adb session")] // WifiAdb reads the static session-ending window that SessionEndingTests flips
public sealed class WifiAdbTests : IDisposable
{
    private const string Code = "246810";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pb-wifiadb-" + Guid.NewGuid().ToString("N"));
    private readonly CaptureLog _log = new();

    public WifiAdbTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { File.WriteAllText(Path.Combine(_dir, "release"), ""); } catch (IOException) { }
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("192.168.1.20")]                 // no port
    [InlineData("192.168.1.20:")]
    [InlineData(":5555")]
    [InlineData("192.168.1.20:0")]
    [InlineData("192.168.1.20:65536")]
    [InlineData("192.168.1.20:-1")]
    [InlineData("192.168.1.20:+5555")]
    [InlineData("192.168.1.256:5555")]
    [InlineData("1:5555")]                       // IPAddress reads "1" as 0.0.0.1
    [InlineData("192.168.1:5555")]               // ... and this as 192.168.0.1
    [InlineData("0x7f.0.0.1:5555")]
    [InlineData("010.1.1.1:5555")]               // a leading zero: octal to some parsers, decimal to others
    [InlineData("0.0.0.0:5555")]
    [InlineData("255.255.255.255:5555")]
    [InlineData("224.0.0.251:5353")]
    [InlineData("[::]:5555")]
    [InlineData("[ff02::fb]:5353")]
    [InlineData("8.8.8.8:5555")]                 // the internet: Wireless debugging is on the phone's own network
    [InlineData("100.128.0.1:5555")]             // just past Tailscale's range
    [InlineData("[2001:db8::7]:37000")]
    [InlineData("[64:ff9b::c0a8:114]:5555")]     // NAT64 reaches internet addresses
    [InlineData("fe80::1:5555")]                 // IPv6 needs its brackets
    [InlineData("[fe80::1%eth0]:5555")]
    [InlineData("[fe80::1%2]:5555")]
    [InlineData("phone.local:5555")]             // no host names
    [InlineData("localhost:5555")]
    [InlineData("adb-R58M12345._adb-tls-connect._tcp")]
    [InlineData("-s:5555")]
    [InlineData("--help")]
    [InlineData("-L tcp:5037 192.168.1.20:5555")]
    [InlineData("192.168.1.20:5555 -a")]
    [InlineData("192.168.1.20:5555\n-a")]
    [InlineData("192.168.1.20:5555;calc")]
    [InlineData("tcp:192.168.1.20:5555")]
    [InlineData("vsock:3:5555")]
    [InlineData("١٩٢.١٦٨.١.٢٠:5555")]           // digits of another script
    [InlineData("192.168.1.20:٥٥٥٥")]
    public void AnythingButAnIpAndPortIsRefused(string? address)
    {
        Assert.False(WifiAdb.TryEndpoint(address, out var parsed));
        Assert.Equal("", parsed);
    }

    [Theory]
    [InlineData(" 192.168.1.20:37000 ", "192.168.1.20:37000")]
    [InlineData("10.0.0.5:5555", "10.0.0.5:5555")]
    [InlineData("100.101.102.103:1", "100.101.102.103:1")]
    [InlineData("127.0.0.1:65535", "127.0.0.1:65535")]
    [InlineData("[FE80::1]:41000", "[fe80::1]:41000")]
    [InlineData("[fd12:3456::7]:37000", "[fd12:3456::7]:37000")]
    [InlineData("169.254.10.20:5555", "169.254.10.20:5555")]
    [InlineData("172.16.0.9:5555", "172.16.0.9:5555")]
    public void AnIpAndPortIsPassedOnInItsPlainForm(string address, string expected)
    {
        Assert.True(WifiAdb.TryEndpoint(address, out var parsed));
        Assert.Equal(expected, parsed);
    }

    [Theory]
    [InlineData("123456", true)]
    [InlineData("000000", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("12345", false)]
    [InlineData("1234567", false)]
    [InlineData("12345a", false)]
    [InlineData(" 12345", false)]
    [InlineData("-12345", false)]
    [InlineData("١٢٣٤٥٦", false)]
    public void ThePairingCodeIsSixAsciiDigits(string? code, bool valid) => Assert.Equal(valid, WifiAdb.IsCode(code));

    /// <summary>adb's own answers (packages/modules/adb: client/adb_wifi.cpp, client/transport_emulator.cpp).</summary>
    [Theory]
    [InlineData("Enter pairing code: Successfully paired to 192.168.1.20:37000 [guid=adb-R58M12345-AbCdEf]", null)]
    [InlineData("Enter pairing code: Failed: Wrong password or connection was dropped.", "wrongCode")]
    [InlineData("Enter pairing code: Failed: Unable to start pairing client.", "unreachable")]
    [InlineData("Enter pairing code: Failed: unable to create pairing client.", "pairFailed")]
    [InlineData("error: No pairing code provided", "pairFailed")]
    [InlineData("", "pairFailed")]
    public void AdbsPairingAnswersMapToShortKinds(string output, string? kind) => Assert.Equal(kind, WifiAdb.PairFailure(output));

    [Theory]
    [InlineData("connected to 192.168.1.20:41000", null)]
    [InlineData("already connected to 192.168.1.20:41000\n", null)]
    [InlineData("failed to authenticate to 192.168.1.20:41000", "notPaired")]
    [InlineData("failed to connect to '192.168.1.20:41000': Connection refused", "unreachable")]
    [InlineData("failed to connect to 192.168.1.20:41000", "unreachable")]
    [InlineData("cannot connect to 192.168.1.20:41000: No connection could be made (10061)", "unreachable")]
    [InlineData("error: protocol fault (couldn't read status): connection reset", "connectFailed")]
    [InlineData("", "connectFailed")]
    public void AdbsConnectAnswersMapToShortKinds(string output, string? kind) => Assert.Equal(kind, WifiAdb.ConnectFailure(output));

    [Fact]
    public void TheRoutesAreReachableOnlyFromThisComputer()
    {
        foreach (var path in new[] { "/api/adb/wifi/pair", "/api/adb/wifi/connect", "/api/adb", "/api/adb/wifi" })
        {
            Assert.False(Lan.AllowedOverLan(new PathString(path)), path);
            Assert.False(UsbLink.Allowed("POST", new PathString(path)), path);
            Assert.False(UsbLink.Allowed("GET", new PathString(path)), path);
        }
    }

    // ---- against the fake adb ----

    [Fact]
    public async Task ThePairingCodeGoesOnStandardInputAndNowhereElse()
    {
        var store = Store(FakeAdb());
        var outcome = await WifiAdb.RunAsync(store, new(" 192.168.1.20:37000 ", Code), pair: true, _log, CancellationToken.None);
        Assert.True(outcome.Ok);
        Assert.Null(outcome.ErrorKind);
        Assert.Equal(["pair 192.168.1.20:37000"], Calls());
        Assert.Equal(Code, File.ReadAllText(Path.Combine(_dir, "stdin.txt")).Trim());
        Assert.Contains(_log.Lines, l => l.Contains("paired with 192.168.1.20:37000"));
        Assert.DoesNotContain(_log.Lines, l => l.Contains(Code));
        Assert.DoesNotContain(Code, File.ReadAllText(store.Path));
    }

    /// <summary>The fake echoes the code it read in its refusal: neither the log nor the answer may carry adb's text.</summary>
    [Fact]
    public async Task AWrongCodeIsAKindAndAdbsTextIsNeitherLoggedNorSentBack()
    {
        var store = Store(FakeAdb());
        const string wrong = "135799";
        var outcome = await WifiAdb.RunAsync(store, new("192.168.1.20:37000", wrong), pair: true, _log, CancellationToken.None);
        Assert.False(outcome.Ok);
        Assert.Equal("wrongCode", outcome.ErrorKind);
        Assert.DoesNotContain(wrong, outcome.Error);
        Assert.DoesNotContain(wrong, JsonSerializer.Serialize(outcome));
        Assert.Equal(["pair 192.168.1.20:37000"], Calls());
        Assert.Contains(_log.Lines, l => l.Contains("192.168.1.20:37000") && l.Contains("wrongCode"));
        Assert.DoesNotContain(_log.Lines, l => l.Contains(wrong) || l.Contains("Wrong password"));
    }

    [Theory]
    [InlineData("192.168.1.20:41000", null)]
    [InlineData("192.168.1.21:41000", "notPaired")]
    [InlineData("192.168.1.22:41000", "unreachable")]
    public async Task ConnectGetsTheAddressAloneAndNoInput(string address, string? kind)
    {
        var store = Store(FakeAdb());
        var outcome = await WifiAdb.RunAsync(store, new(address, Code), pair: false, _log, CancellationToken.None);
        Assert.Equal(kind is null, outcome.Ok);
        Assert.Equal(kind, outcome.ErrorKind);
        Assert.Equal(["connect " + address], Calls());
        Assert.False(File.Exists(Path.Combine(_dir, "stdin.txt"))); // a code sent along with a connect is not used
    }

    [Theory]
    [InlineData("-s 192.168.1.20:37000", Code, "address")]
    [InlineData("--version", Code, "address")]
    [InlineData("phone.local:37000", Code, "address")]
    [InlineData("192.168.1.20:37000", "-12345", "code")]
    [InlineData("192.168.1.20:37000", "12345", "code")]
    [InlineData("192.168.1.20:37000", null, "code")]
    public async Task ABadAddressOrCodeNeverStartsAdb(string address, string? code, string kind)
    {
        var store = Store(FakeAdb());
        var outcome = await WifiAdb.RunAsync(store, new(address, code), pair: true, _log, CancellationToken.None);
        Assert.Equal(kind, outcome.ErrorKind);
        Assert.Empty(Calls());
    }

    [Fact]
    public async Task WithoutAdbTheAnswerSaysSo()
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { adbPath = Path.Combine(_dir, "missing", "adb.exe") }));
        var store = new ConfigStore(path);
        if (AdbReverse.FindAdb(store.Get().AdbPath) is not null) return; // this machine has an adb of its own: never run it
        var outcome = await WifiAdb.RunAsync(store, new("192.168.1.20:41000"), pair: false, _log, CancellationToken.None);
        Assert.Equal("adb", outcome.ErrorKind);
    }

    /// <summary>One adb at a time: a second request while the first waits is answered at once, and starts nothing.</summary>
    [Fact]
    public async Task ASecondRequestWhileOneRunsIsBusyAndStartsNoAdb()
    {
        var store = Store(FakeAdb());
        File.WriteAllText(Path.Combine(_dir, "hold"), "");
        var first = WifiAdb.RunAsync(store, new("192.168.1.20:37000", Code), pair: true, _log, CancellationToken.None);
        await WaitFor(() => Calls().Length == 1);
        var second = await WifiAdb.RunAsync(store, new("192.168.1.20:41000"), pair: false, _log, CancellationToken.None);
        Assert.Equal("busy", second.ErrorKind);
        File.WriteAllText(Path.Combine(_dir, "release"), "");
        Assert.True((await first).Ok);
        Assert.Equal(["pair 192.168.1.20:37000"], Calls());
        // the gate is free again afterwards
        Assert.True((await WifiAdb.RunAsync(store, new("192.168.1.20:41000"), pair: false, _log, CancellationToken.None)).Ok);
    }

    [Fact]
    public async Task AnAdbThatDoesNotAnswerEndsAtTheDeadlineAndFreesTheGate()
    {
        var store = Store(FakeAdb());
        File.WriteAllText(Path.Combine(_dir, "hold"), "");
        var before = WifiAdb.Timeout;
        WifiAdb.Timeout = TimeSpan.FromSeconds(2);
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var outcome = await WifiAdb.RunAsync(store, new("192.168.1.20:37000", Code), pair: true, _log, CancellationToken.None);
            Assert.Equal("unreachable", outcome.ErrorKind);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(12), "took " + watch.Elapsed);
        }
        finally { WifiAdb.Timeout = before; }
        Assert.True((await WifiAdb.RunAsync(store, new("192.168.1.20:41000"), pair: false, _log, CancellationToken.None)).Ok);
    }

    // ---- helpers ----

    private ConfigStore Store(string fake)
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { adbPath = fake }));
        var store = new ConfigStore(path);
        Assert.Equal(fake, AdbReverse.FindAdb(store.Get().AdbPath)); // never reach the real adb
        return store;
    }

    /// <summary>
    /// A fake adb: logs its arguments, and for "pair" the line it read from standard input. Code 246810 pairs, any other
    /// is refused with the code echoed back. While a file "hold" exists (and no "release"), pairing waits.
    /// Connect: .20 connects, .21 is not paired, anything else is refused.
    /// </summary>
    private string FakeAdb()
    {
        if (OperatingSystem.IsWindows())
        {
            var cmd = Path.Combine(_dir, "adb.cmd");
            File.WriteAllText(cmd, string.Join("\r\n",
                "@echo off",
                ">>\"%~dp0calls.log\" echo %*",
                "if \"%1\"==\"pair\" goto pair",
                "if \"%1\"==\"connect\" goto connect",
                "exit /b 0",
                ":pair",
                "set CODE=",
                "set /p CODE=",
                ">\"%~dp0stdin.txt\" echo(%CODE%",
                ":hold",
                "if exist \"%~dp0hold\" if not exist \"%~dp0release\" (ping -n 2 127.0.0.1 >nul& goto hold)",
                "if \"%CODE%\"==\"" + Code + "\" (echo Enter pairing code: Successfully paired to %2 [guid=adb-FAKE]& exit /b 0)",
                "echo Enter pairing code: Failed: Wrong password or connection was dropped. %CODE%",
                "exit /b 0",
                ":connect",
                "if \"%2\"==\"192.168.1.20:41000\" (echo connected to %2& exit /b 0)",
                "if \"%2\"==\"192.168.1.21:41000\" (echo failed to authenticate to %2& exit /b 0)",
                "echo failed to connect to '%2': Connection refused",
                "exit /b 1", ""));
            return cmd;
        }
        var sh = Path.Combine(_dir, "adb");
        File.WriteAllText(sh, string.Join("\n",
            "#!/bin/sh",
            "D=$(dirname \"$0\")",
            "echo \"$*\" >> \"$D/calls.log\"",
            "case \"$1\" in",
            "pair)",
            "  IFS= read -r CODE",
            "  printf '%s\\n' \"$CODE\" > \"$D/stdin.txt\"",
            "  while [ -e \"$D/hold\" ] && [ ! -e \"$D/release\" ]; do sleep 0.1; done",
            "  if [ \"$CODE\" = " + Code + " ]; then echo \"Enter pairing code: Successfully paired to $2 [guid=adb-FAKE]\"; exit 0; fi",
            "  echo \"Enter pairing code: Failed: Wrong password or connection was dropped. $CODE\"; exit 0;;",
            "connect)",
            "  if [ \"$2\" = 192.168.1.20:41000 ]; then echo \"connected to $2\"; exit 0; fi",
            "  if [ \"$2\" = 192.168.1.21:41000 ]; then echo \"failed to authenticate to $2\"; exit 0; fi",
            "  echo \"failed to connect to '$2': Connection refused\"; exit 1;;",
            "esac",
            "exit 0", ""));
        File.SetUnixFileMode(sh, (UnixFileMode)0b111_101_101);
        return sh;
    }

    private string[] Calls()
    {
        var log = Path.Combine(_dir, "calls.log");
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (!File.Exists(log)) return [];
                using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            }
            catch (IOException) when (attempt < 50) { Thread.Sleep(20); }
        }
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < until, "timed out waiting");
            await Task.Delay(50);
        }
    }

    internal sealed class CaptureLog : ILogger
    {
        private readonly List<string> _lines = [];
        public string[] Lines { get { lock (_lines) return [.. _lines]; } }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_lines) _lines.Add(formatter(state, exception) + (exception is null ? "" : " " + exception));
        }
    }
}

/// <summary>
/// The Wi-Fi ADB routes behind the agent's real request gate, on real loopback sockets the way Program.cs sets them up:
/// the settings page reaches them, the phone's USB tunnel and Wi-Fi port do not, and neither do other sites or a rebound
/// host name. The body always carries an address the handler refuses before it looks for adb, so nothing is ever run.
/// </summary>
[Collection("adb session")]
public sealed class WifiAdbGateTests : IAsyncLifetime
{
    private const string UsbKey = "usb-key-0123456789abcdef0123456789abcdef";
    private const string WifiKey = "wifi-key-0123456789abcdef0123456789abcdef";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "pb-wifiadb-gate-" + Guid.NewGuid());
    private readonly ConfigStore _store;
    private WebApplication? _app;
    private X509Certificate2? _cert;
    private HttpClient? _http;
    private int _local, _usbPort, _wifi;

    public WifiAdbGateTests()
    {
        Directory.CreateDirectory(_root);
        var config = Path.Combine(_root, "config.json");
        File.WriteAllText(config, "{\"lan\":{\"enabled\":true,\"token\":\"" + WifiKey + "\",\"webhookToken\":\"hook-key-0123456789abcdef0123456789abcdef\"},"
            + "\"adbPath\":" + JsonSerializer.Serialize(Path.Combine(_root, "no-adb-here")) + "}");
        _store = new ConfigStore(config);
    }

    public async Task InitializeAsync()
    {
        _cert = Lan.Certificate(_root);
        for (var attempt = 0; ; attempt++)
        {
            (_local, _usbPort, _wifi) = (UsbLink.FreeLoopbackPort(), UsbLink.FreeLoopbackPort(), UsbLink.FreeLoopbackPort());
            if (_local == _usbPort || _local == _wifi || _usbPort == _wifi) continue;
            try { _app = await StartAsync(); break; }
            catch (IOException) when (attempt < 5) { /* another process took a port between picking and binding it */ }
        }
        var thumbprint = _cert.Thumbprint;
        _http = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            SslOptions = { RemoteCertificateValidationCallback = (_, cert, _, _) => cert is not null && cert.GetCertHashString() == thumbprint },
        }) { Timeout = TimeSpan.FromSeconds(20) };
    }

    private async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, _local);
            k.Listen(IPAddress.Loopback, _usbPort, l => l.UseHttps(_cert!));
            k.Listen(IPAddress.Loopback, _wifi, l => l.UseHttps(_cert!));
        });
        builder.Services.AddSingleton(_store);
        var app = builder.Build();
        var usb = new UsbLink(_usbPort, "pin");
        usb.SetKey("serial1", UsbKey);
        var gate = new RequestGate(_local, [$"http://127.0.0.1:{_local}", $"http://localhost:{_local}"], usb, _wifi, _store,
            _ => false, NullLogger.Instance);
        app.UseRouting();
        app.Use(gate.InvokeAsync);
        WifiAdb.Map(app);
        await app.StartAsync();
        return app;
    }

    public async Task DisposeAsync()
    {
        _http?.Dispose();
        if (_app is not null) { await _app.StopAsync(); await _app.DisposeAsync(); }
        _cert?.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private async Task<(HttpStatusCode Status, string Body)> Post(string via, string action, string? key = null,
        string? origin = null, string? fetchSite = null, string? host = null)
    {
        var url = via switch
        {
            "local" => $"http://127.0.0.1:{_local}/api/adb/wifi/{action}",
            "usb" => $"https://127.0.0.1:{_usbPort}/api/adb/wifi/{action}",
            _ => $"https://127.0.0.1:{_wifi}/api/adb/wifi/{action}",
        };
        using var m = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent("{\"address\":\"not-an-address\",\"code\":\"123456\"}", Encoding.UTF8, "application/json"),
        };
        if (key is not null) m.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (origin is not null) m.Headers.Add("Origin", origin);
        if (fetchSite is not null) { m.Headers.Add("Sec-Fetch-Site", fetchSite); m.Headers.Add("Sec-Fetch-Mode", "cors"); }
        if (host is not null) m.Headers.Host = host;
        using var res = await _http!.SendAsync(m);
        return (res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("pair")]
    [InlineData("connect")]
    public async Task TheSettingsPageReachesTheRoutes(string action)
    {
        var (status, body) = await Post("local", action, origin: $"http://127.0.0.1:{_local}", fetchSite: "same-origin");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("\"errorKind\":\"address\"", body);
        (status, _) = await Post("local", action); // a local tool without a browser, like the other settings routes
        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    [Theory]
    [InlineData("pair")]
    [InlineData("connect")]
    public async Task ThePhonesPortsAndOtherSitesAreRefused(string action)
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("usb", action, key: UsbKey)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("wifi", action, key: WifiKey)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("local", action, origin: "https://example.com")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("local", action, origin: "null")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("local", action, fetchSite: "cross-site")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("local", action, fetchSite: "same-site")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("local", action, host: "attacker.example")).Status); // DNS rebinding
    }
}
