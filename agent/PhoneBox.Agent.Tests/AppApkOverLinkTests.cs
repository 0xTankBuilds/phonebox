using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// The phone app updating itself over the paired link (#1274): GET /api/app/apk hands an older Android app the APK of
/// the latest release, only once it matches the release's SHA256SUMS, never anything else, and never makes the phone
/// wait on GitHub or on an update holding the gate.
/// </summary>
public class AppApkOverLinkTests
{
    [Fact(DisplayName = "/api/app/apk is reachable from the phone with its own key only")]
    public void OnlyThePhoneKeyReachesThePath()
    {
        Assert.True(Lan.AllowedOverLan(new PathString("/api/app/apk")));
        Assert.True(UsbLink.Allowed("GET", new PathString("/api/app/apk")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/app/apk/other")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/app")));
        // installing on a phone and applying updates stay on this computer
        Assert.False(Lan.AllowedOverLan(new PathString("/api/phone/install")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/update/apply")));

        var lan = new LanConfig { Enabled = true, Token = "phone-key", WebhookToken = "hook-key" };
        Assert.False(Lan.IsWebhook("/api/app/apk"));
        Assert.Equal(Lan.LanAccess.Phone, Lan.AuthorizeRequest(lan, "GET", "/api/app/apk", "", "Bearer phone-key", null));
        Assert.Equal(Lan.LanAccess.Denied, Lan.AuthorizeRequest(lan, "GET", "/api/app/apk", "", "Bearer hook-key", null));
        Assert.Equal(Lan.LanAccess.Denied, Lan.AuthorizeRequest(lan, "GET", "/api/app/apk", "", null, "hook-key"));
        Assert.Equal(Lan.LanAccess.Denied, Lan.AuthorizeRequest(lan, "GET", "/api/app/apk", "", null, null));
        Assert.Equal(Lan.LanAccess.Denied, Lan.AuthorizeRequest(lan, "GET", "/api/app/apk", "https://evil.example", "Bearer phone-key", null));
    }

    private static string Release(string ver, bool sums) => $$"""
        {
          "tag_name": "v{{ver}}",
          "html_url": "https://example.invalid/release",
          "assets": [
            { "name": "PhoneBox-{{ver}}.apk", "browser_download_url": "https://example.invalid/PhoneBox-{{ver}}.apk" }
            {{(sums ? $$""", { "name": "SHA256SUMS-{{ver}}.txt", "browser_download_url": "https://example.invalid/SHA256SUMS-{{ver}}.txt" }""" : "")}}
          ]
        }
        """;

    private static Task<UpdateService> Service(string dir, string relJson, byte[] apk, string sums, Action? onApk = null) =>
        Service(dir, new UpdateChecksumTests.FakeReleaseHandler(relJson, apk, sums, onApk));

    private static async Task<UpdateService> Service(string dir, HttpMessageHandler handler)
    {
        Directory.CreateDirectory(dir);
        var cfgPath = Path.Combine(dir, "config.json");
        File.WriteAllText(cfgPath, JsonSerializer.Serialize(new { updates = new { auto = false } }));
        var cfg = new ConfigStore(cfgPath);
        var adb = new AdbReverse(cfg, NullLogger<AdbReverse>.Instance);
        var svc = new UpdateService(cfg, adb, new UpdateChecksumTests.NoopLifetime(), NullLogger<UpdateService>.Instance)
            { DownloadsDir = Path.Combine(dir, "dl") };
        typeof(UpdateService).GetField("_http", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(svc, new HttpClient(handler));
        await svc.CheckAsync();
        return svc;
    }

    private static HttpRequest Phone(string? version, bool ios = false)
    {
        var ctx = new DefaultHttpContext();
        if (version is not null) ctx.Request.Headers["X-PhoneBox-App"] = version;
        if (ios) ctx.Request.Headers["X-PhoneBox-Platform"] = "ios";
        return ctx.Request;
    }

    private static int Status(IResult r) => r is IStatusCodeHttpResult { StatusCode: { } code } ? code : StatusCodes.Status200OK;

    private static async Task Within(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++) await Task.Delay(50);
        Assert.True(done());
    }

    private static string Temp() => Path.Combine(Path.GetTempPath(), "pb-app-apk-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task AnOlderAppGetsTheCheckedApkAndNobodyElseGetsAnything()
    {
        var dir = Temp();
        try
        {
            var ver = AppPaths.Version;
            var apk = "apk-over-wifi"u8.ToArray();
            var sums = $"{Convert.ToHexStringLower(SHA256.HashData(apk))}  PhoneBox-{ver}.apk\n";
            var svc = await Service(dir, Release(ver, sums: true), apk, sums);
            Assert.True(svc.WifiApk);

            // not fetched yet: the phone is told to try again at once, and the agent fetches it in the background
            var first = UpdateService.PhoneApkResult(Phone("0.0.1"), svc);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, Status(first));
            await Within(() => svc.PhoneApkFor("0.0.1").State == UpdateService.PhoneApkState.Ready);

            var file = Assert.IsType<PhysicalFileHttpResult>(UpdateService.PhoneApkResult(Phone("0.0.1"), svc));
            Assert.Equal(apk, File.ReadAllBytes(file.FileName));
            Assert.Equal("application/vnd.android.package-archive", file.ContentType);
            Assert.Equal($"PhoneBox-{ver}.apk", file.FileDownloadName);

            Assert.IsType<NotFound>(UpdateService.PhoneApkResult(Phone(ver), svc));           // already current
            Assert.IsType<NotFound>(UpdateService.PhoneApkResult(Phone(null), svc));          // not the app
            Assert.IsType<NotFound>(UpdateService.PhoneApkResult(Phone(""), svc));
            Assert.IsType<NotFound>(UpdateService.PhoneApkResult(Phone("not a version"), svc));
            Assert.IsType<NotFound>(UpdateService.PhoneApkResult(Phone(new string('9', 40)), svc));
            Assert.IsType<NotFound>(UpdateService.PhoneApkResult(Phone("0.0.1", ios: true), svc)); // iOS has its own app

            // the file changed on disk after it was checked: not handed out, fetched and checked again
            File.WriteAllBytes(file.FileName, "tampered"u8.ToArray());
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, Status(UpdateService.PhoneApkResult(Phone("0.0.1"), svc)));
            await Within(() => svc.PhoneApkFor("0.0.1").State == UpdateService.PhoneApkState.Ready);
            Assert.Equal(apk, File.ReadAllBytes(file.FileName));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task ABusyUpdateGateAnswersAtOnceInsteadOfMakingThePhoneWait()
    {
        var dir = Temp();
        try
        {
            var ver = AppPaths.Version;
            var apk = "apk-over-wifi"u8.ToArray();
            var sums = $"{Convert.ToHexStringLower(SHA256.HashData(apk))}  PhoneBox-{ver}.apk\n";
            var svc = await Service(dir, Release(ver, sums: true), apk, sums);
            var gate = (SemaphoreSlim)typeof(UpdateService).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(svc)!;
            await gate.WaitAsync();
            try
            {
                var started = DateTime.UtcNow;
                Assert.Equal(StatusCodes.Status503ServiceUnavailable, Status(UpdateService.PhoneApkResult(Phone("0.0.1"), svc)));
                Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
                await svc.PrefetchPhoneApkAsync();                     // skipped while the gate is held
                Assert.Equal(UpdateService.PhoneApkState.Preparing, svc.PhoneApkFor("0.0.1").State);
            }
            finally { gate.Release(); }
            // a fetch the requests above started may still be on its way and own the one fetcher slot, so this call can
            // return at once: wait for the file to be ready rather than for this call
            await svc.PrefetchPhoneApkAsync();
            await Within(() => svc.PhoneApkFor("0.0.1").State == UpdateService.PhoneApkState.Ready);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task AnApkThatCannotBeCheckedIsNeverHandedOut()
    {
        var dir = Temp();
        try
        {
            var ver = AppPaths.Version;
            var apk = "apk-over-wifi"u8.ToArray();

            // a release without SHA256SUMS: the USB update installs it with a warning, the phone gets nothing, and the
            // panel's notice is not tappable
            var noSums = await Service(Path.Combine(dir, "a"), Release(ver, sums: false), apk, "");
            Assert.False(noSums.WifiApk);
            Assert.IsType<NotFound>(UpdateService.PhoneApkResult(Phone("0.0.1"), noSums));

            // a download that does not match the listed checksum is refused (and not kept)
            var wrong = $"{Convert.ToHexStringLower(SHA256.HashData("something else"u8.ToArray()))}  PhoneBox-{ver}.apk\n";
            var downloads = 0;
            var bad = await Service(Path.Combine(dir, "b"), Release(ver, sums: true), apk, wrong, () => Interlocked.Increment(ref downloads));
            await bad.PrefetchPhoneApkAsync();
            Assert.False(File.Exists(Path.Combine(dir, "b", "dl", $"PhoneBox-{ver}.apk")));
            Assert.Equal(2, downloads);                                // the download and its one retry

            // ... and the same release is not downloaded again every minute, nor on each tap, until the wait is over
            await bad.PrefetchPhoneApkAsync();
            Assert.Equal(UpdateService.PhoneApkState.Failed, bad.PhoneApkFor("0.0.1").State);
            var refusal = UpdateService.PhoneApkResult(Phone("0.0.1"), bad);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, Status(refusal));
            Assert.Contains("\"preparing\":false", JsonSerializer.Serialize(refusal.GetType().GetProperty("Value")!.GetValue(refusal)));
            await Task.Delay(200);
            Assert.Equal(2, downloads);
            Assert.False(File.Exists(Path.Combine(dir, "b", "dl", $"PhoneBox-{ver}.apk")));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact(DisplayName = "Retries of an APK that could not be prepared wait 2 minutes, doubling up to an hour")]
    public void TheBackoffGrowsAndStops()
    {
        Assert.Equal(TimeSpan.FromMinutes(2), UpdateService.PhoneApkBackoff(1));
        Assert.Equal(TimeSpan.FromMinutes(4), UpdateService.PhoneApkBackoff(2));
        Assert.Equal(TimeSpan.FromMinutes(32), UpdateService.PhoneApkBackoff(5));
        Assert.Equal(TimeSpan.FromMinutes(60), UpdateService.PhoneApkBackoff(6));
        Assert.Equal(TimeSpan.FromMinutes(60), UpdateService.PhoneApkBackoff(50));
    }

    [Fact]
    public async Task AServerThatStallsMidDownloadDoesNotKeepTheUpdateGate()
    {
        var dir = Temp();
        try
        {
            var ver = AppPaths.Version;
            var apk = "apk-over-wifi"u8.ToArray();
            var sums = $"{Convert.ToHexStringLower(SHA256.HashData(apk))}  PhoneBox-{ver}.apk\n";
            var svc = await Service(dir, new StallingApkHandler(Release(ver, sums: true), sums));
            svc.PhoneApkDeadline = TimeSpan.FromMilliseconds(300);
            var prefetch = svc.PrefetchPhoneApkAsync();
            Assert.Same(prefetch, await Task.WhenAny(prefetch, Task.Delay(TimeSpan.FromSeconds(10))));
            await prefetch;                                            // logged, not thrown
            var gate = (SemaphoreSlim)typeof(UpdateService).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(svc)!;
            Assert.True(gate.Wait(0));                                 // released for the next update
            gate.Release();
            Assert.Equal(UpdateService.PhoneApkState.Failed, svc.PhoneApkFor("0.0.1").State);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    /// <summary>Answers the APK's headers at once and then never sends its body, until the request is cancelled.</summary>
    private sealed class StallingApkHandler(string relJson, string sums) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var u = request.RequestUri!.AbsoluteUri;
            if (u.EndsWith("/releases/latest"))
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(relJson) });
            if (u.EndsWith(".txt"))
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(sums) });
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) });
        }
    }

    private sealed class StalledStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
