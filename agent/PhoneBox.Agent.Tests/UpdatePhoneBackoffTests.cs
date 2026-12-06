using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// The once-a-minute updater and a phone whose app install failed: it waits longer after each failure, the longest at
/// once for a refusal such as INSTALL_FAILED_USER_RESTRICTED (Xiaomi's Install via USB off), instead of installing again
/// every minute. Update now never waits.
/// </summary>
[Collection("Approval request expiry")] // UpdateService.AppVersion is static, and UpdateChecksumTests sets it too
public class UpdatePhoneBackoffTests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 17, 9, 29, DateTimeKind.Utc);

    private const string UserRestricted = "Performing Streamed Install\n"
        + "adb: failed to install PhoneBox-0.10.4.apk: Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]\n";

    [Fact]
    public void TheWaitGrowsWithEachFailureAndStopsAt6Hours()
    {
        // a phone unplugged in the middle of the install: no refusal, so the first wait is the loop's minute
        const string gone = "adb: device 'SERA' not found";
        Assert.False(UpdateService.InstallRefused(gone));
        UpdateService.PhoneFailure? f = null;
        var waits = new List<TimeSpan>();
        for (var i = 0; i < 7; i++)
        {
            f = UpdateService.NextPhoneFailure(f, "0.10.4", gone, refused: false, T0);
            waits.Add(f.Next - T0);
        }
        Assert.Equal(new[]
        {
            TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1),
            TimeSpan.FromHours(6), TimeSpan.FromHours(6), TimeSpan.FromHours(6),
        }, waits);
        Assert.Equal(7, f!.Count);
    }

    [Fact]
    public void ARefusalByThePhoneWaitsTheLongestAtOnce()
    {
        Assert.True(UpdateService.InstallRefused(UserRestricted));
        Assert.True(UpdateService.InstallRefused("adb: failed to install x.apk: Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE: signatures do not match]"));
        Assert.True(UpdateService.InstallRefused("Failure [INSTALL_PARSE_FAILED_NOT_APK]"));
        // transfer problems and a phone that did not answer are not refusals, as for the retry without streaming
        Assert.False(UpdateService.InstallRefused("adb: failed to install x.apk: failed to write; splice failed: EINVAL"));
        Assert.False(UpdateService.InstallRefused("adb timed out"));
        Assert.False(UpdateService.InstallRefused("error: device offline"));
        Assert.False(UpdateService.RetryWithoutStreaming(UserRestricted));

        var first = UpdateService.NextPhoneFailure(null, "0.10.4", "refused", refused: true, T0);
        Assert.Equal(1, first.Count);
        Assert.Equal(TimeSpan.FromHours(6), first.Next - T0);

        // what to do about it, said only for the refusal that a setting on the phone causes
        Assert.Contains("Install via USB", UpdateService.InstallHint(UserRestricted));
        Assert.Contains("Update now", UpdateService.InstallHint(UserRestricted));
        Assert.Null(UpdateService.InstallHint("Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE: signatures do not match]"));
        Assert.Null(UpdateService.InstallHint("adb timed out"));
    }

    [Fact]
    public void OnlyTheLoopWaitsAndOnlyForTheReleaseThatFailed()
    {
        var f = UpdateService.NextPhoneFailure(null, "0.10.4", "refused", refused: true, T0);
        Assert.True(UpdateService.PhoneWaits(f, "0.10.4", automatic: true, T0 + TimeSpan.FromHours(5)));
        Assert.False(UpdateService.PhoneWaits(f, "0.10.4", automatic: true, T0 + TimeSpan.FromHours(6)));  // the wait is over
        Assert.False(UpdateService.PhoneWaits(f, "0.10.4", automatic: false, T0));                          // Update now
        Assert.False(UpdateService.PhoneWaits(f, "0.10.5", automatic: true, T0));                           // a new release
        Assert.False(UpdateService.PhoneWaits(null, "0.10.4", automatic: true, T0));                        // never failed
        // a new release counts its failures from the first again
        var next = UpdateService.NextPhoneFailure(f with { Count = 4 }, "0.10.5", "gone", refused: false, T0);
        Assert.Equal(1, next.Count);
        Assert.Equal(TimeSpan.FromMinutes(1), next.Next - T0);
    }

    /// <summary>
    /// A phone that refuses the app is not installed on again by the loop until its wait is over, keeps the update
    /// pending with the reason and what to do about it, holds no other phone back, and is updated by Update now at once.
    /// </summary>
    [Fact]
    public async Task APhoneThatRefusesTheAppIsNotInstalledOnEveryMinute()
    {
        using var rig = new Rig();
        var svc = rig.Svc;
        rig.Refuse("SERA");
        rig.Plug("SERA");
        await svc.CheckAsync();

        // refused: the update stays pending, with the reason and what to do about it
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA"], rig.Installs());
        Assert.True(svc.Status().AppUpdate);
        Assert.Contains("INSTALL_FAILED_USER_RESTRICTED", svc.Status().Error);
        Assert.Contains("Install via USB", svc.Status().Error);

        // the rounds after it do not send the app again, and the reason stays even after a check cleared the error
        await svc.CheckAsync();
        rig.Now += TimeSpan.FromMinutes(1);
        await svc.ApplyAsync(automatic: true);
        rig.Now += TimeSpan.FromHours(5);
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA"], rig.Installs());
        Assert.True(svc.Status().AppUpdate);
        Assert.Contains("Install via USB", svc.Status().Error);

        // a phone that never failed is updated meanwhile
        rig.Plug("SERA", "SERB");
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA", "SERB"], rig.Installs());
        rig.Plug("SERA");

        // the wait is over: tried again
        rig.Now += TimeSpan.FromHours(2);
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA", "SERB", "SERA"], rig.Installs());

        // Install via USB turned on: the loop still waits, Update now does not
        rig.Refuse("none");
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA", "SERB", "SERA"], rig.Installs());
        await svc.ApplyAsync();
        Assert.Equal(["SERA", "SERB", "SERA", "SERA"], rig.Installs());
        Assert.Null(svc.Status().Error);
        Assert.False(svc.Status().AppUpdate);
        Assert.Equal(rig.Version, UpdateService.AppVersion);

        // an update that worked ends the wait: put back on an older app and refused again, it is tried at once
        UpdateService.AppVersion = "0.0.1";
        rig.Refuse("SERA");
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA", "SERB", "SERA", "SERA", "SERA"], rig.Installs());
    }

    /// <summary>
    /// Leaving adb and coming back does not end the wait: a phone whose USB connection drops between two rounds, every
    /// round (an adbd that keeps restarting), is still not sent the app every minute.
    /// </summary>
    [Fact]
    public async Task APhoneThatKeepsComingBackIsStillNotInstalledOnEveryMinute()
    {
        using var rig = new Rig();
        var svc = rig.Svc;
        rig.Refuse("SERA");
        rig.Plug("SERA");
        await svc.CheckAsync();
        for (var minute = 0; minute < 60; minute++)
        {
            await svc.ApplyAsync(automatic: true);
            rig.Plug();
            rig.Plug("SERA");
            rig.Now += TimeSpan.FromMinutes(1);
        }
        Assert.Equal(["SERA"], rig.Installs());
        Assert.True(svc.Status().AppUpdate);
    }

    /// <summary>
    /// A try after the wait is logged each time: the failure's reason is logged once per release, so without this line
    /// the loop's later installs would leave nothing in the log.
    /// </summary>
    [Fact]
    public async Task EachTryAfterAWaitIsLogged()
    {
        using var rig = new Rig();
        var svc = rig.Svc;
        rig.Refuse("SERA");
        rig.Plug("SERA");
        await svc.CheckAsync();
        await svc.ApplyAsync(automatic: true);
        rig.Now += TimeSpan.FromHours(6) + TimeSpan.FromMinutes(1);
        await svc.ApplyAsync(automatic: true);
        rig.Now += TimeSpan.FromHours(6) + TimeSpan.FromMinutes(1);
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA", "SERA", "SERA"], rig.Installs());
        lock (rig.Log.Lines)
        {
            Assert.Contains(rig.Log.Lines, l => l.Contains("SERA") && l.Contains("installing again after 1 failed install"));
            Assert.Contains(rig.Log.Lines, l => l.Contains("SERA") && l.Contains("installing again after 2 failed install"));
        }
    }

    /// <summary>
    /// A phone connected over Wi-Fi ADB (#1213) has its address as its adb serial. Chosen as the phone to use, it is the
    /// only one updated, and a USB phone also on adb is left alone; every install names its phone with -s.
    /// </summary>
    [Fact]
    public async Task AWifiPhoneChosenAsThePhoneToUseIsTheOnlyOneUpdated()
    {
        using var rig = new Rig(deviceSerial: "192.168.1.20:41000");
        rig.Plug("SERA", "192.168.1.20:41000");
        await rig.Svc.CheckAsync();
        await rig.Svc.ApplyAsync();
        Assert.Equal(["192.168.1.20:41000"], rig.Installs());
    }

    /// <summary>
    /// With "Phone to use" empty, only USB phones are updated: a phone adb reaches over the network, under its address or
    /// the name adb found it by through mDNS, is left alone, also when its USB serial is ignored.
    /// </summary>
    [Fact]
    public async Task WithNoPhoneChosenANetworkPhoneIsNotUpdated()
    {
        using var rig = new Rig();
        rig.Plug("SERA", "192.168.1.20:41000", "adb-R58M12345-AbCdEf._adb-tls-connect._tcp");
        await rig.Svc.CheckAsync();
        await rig.Svc.ApplyAsync();
        Assert.Equal(["SERA"], rig.Installs());
    }

    [Fact]
    public async Task APhoneFoundByMdnsChosenAsThePhoneToUseIsUpdated()
    {
        const string mdns = "adb-R58M12345-AbCdEf._adb-tls-connect._tcp";
        using var rig = new Rig(deviceSerial: mdns);
        rig.Plug("SERA", "192.168.1.20:41000", mdns);
        await rig.Svc.CheckAsync();
        await rig.Svc.ApplyAsync();
        Assert.Equal([mdns], rig.Installs());
    }

    /// <summary>
    /// Wireless debugging picks a new port each time it is turned on, so the phone comes back under another serial. The
    /// choice is an exact match: the updater then installs on no phone rather than on whichever other one adb lists.
    /// </summary>
    [Fact]
    public async Task AStaleWifiChoiceUpdatesNoOtherPhone()
    {
        using var rig = new Rig(deviceSerial: "192.168.1.20:41000");
        rig.Plug("SERA", "192.168.1.20:45555");
        await rig.Svc.CheckAsync();
        await rig.Svc.ApplyAsync();
        Assert.Empty(rig.Installs());
    }

    internal sealed class CaptureLog : ILogger<UpdateService>
    {
        public readonly List<string> Lines = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines) Lines.Add(formatter(state, exception));
        }
    }

    /// <summary>A waiting phone whose app was updated by hand is no longer pending on the next round, wait or not.</summary>
    [Fact]
    public async Task APhoneUpdatedByHandWhileItWaitsIsNoLongerPending()
    {
        using var rig = new Rig();
        var svc = rig.Svc;
        rig.Refuse("SERA");
        rig.Plug("SERA");
        await svc.CheckAsync();
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA"], rig.Installs());
        Assert.Contains("Install via USB", svc.Status().Error);

        rig.AppOnPhone(rig.Version);
        rig.Now += TimeSpan.FromMinutes(1);
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA"], rig.Installs());
        Assert.False(svc.Status().AppUpdate);
        Assert.Null(svc.Status().Error);

        // its failure went with it: put back on an older app and refused again, it is tried at once
        rig.AppOnPhone("0.0.1");
        UpdateService.AppVersion = "0.0.1";
        await svc.ApplyAsync(automatic: true);
        Assert.Equal(["SERA", "SERA"], rig.Installs());
    }

    /// <summary>An install that fails on its way to the phone (no refusal) is tried again after 1, then 5, then 15 minutes.</summary>
    [Fact]
    public async Task AnInstallThatFailsOnItsWayIsTriedAgainAfter1Then5Then15Minutes()
    {
        using var rig = new Rig();
        var svc = rig.Svc;
        rig.Refuse("offline");
        rig.Plug("SERA");
        await svc.CheckAsync();
        var tried = new List<int>();
        for (var minute = 0; minute < 30; minute++)
        {
            var before = rig.Installs().Length;
            await svc.ApplyAsync(automatic: true);
            if (rig.Installs().Length > before) tried.Add(minute);
            rig.Now += TimeSpan.FromMinutes(1);
        }
        Assert.Equal(new[] { 0, 1, 6, 21 }, tried);
        Assert.True(svc.Status().AppUpdate);
        Assert.Contains("device offline", svc.Status().Error);
        Assert.DoesNotContain("Install via USB", svc.Status().Error);
    }

    /// <summary>
    /// An updater with a fake adb in a folder of its own: installs are listed in installs.txt (a retry without streaming
    /// is not listed again), the phone named in mode.txt refuses them as MIUI does with Install via USB off ("offline"
    /// fails them on their way for every phone), and app.txt is the app version every phone reports. The release is this
    /// agent's version, so only the phone app is updated.
    /// </summary>
    private sealed class Rig : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "pb-upd-backoff-" + Guid.NewGuid().ToString("N"));
        private readonly string? _prevAppVer = UpdateService.AppVersion;
        public readonly string Version = AppPaths.Version;
        public readonly AdbReverse Adb;
        public readonly UpdateService Svc;
        public DateTime Now = T0;

        /// <param name="deviceSerial">Settings › Phone connection › Phone to use, or null for every phone.</param>
        public Rig(string? deviceSerial = null)
        {
            Directory.CreateDirectory(_dir);
            Refuse("none");
            AppOnPhone("0.0.1");
            string fakeAdb;
            if (OperatingSystem.IsWindows())
            {
                fakeAdb = Path.Combine(_dir, "adb.cmd");
                File.WriteAllText(fakeAdb, """
                    @echo off
                    set /p MODE=<"%~dp0mode.txt"
                    set /p APP=<"%~dp0app.txt"
                    if "%4"=="dumpsys" ( echo     versionName=%APP%& exit /b 0 )
                    if "%4"=="am" ( echo 0& exit /b 0 )
                    if not "%3"=="install" ( echo ok& exit /b 0 )
                    if not "%7"=="--no-streaming" >>"%~dp0installs.txt" echo %2
                    if "%MODE%"=="offline" ( echo error: device offline& exit /b 1 )
                    if "%MODE%"=="%2" (
                      echo adb: failed to install PhoneBox.apk: Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]
                      exit /b 1
                    )
                    echo Success
                    """.ReplaceLineEndings("\r\n"));
            }
            else
            {
                fakeAdb = Path.Combine(_dir, "adb");
                File.WriteAllText(fakeAdb, string.Join("\n",
                    "#!/bin/sh",
                    "D=$(dirname \"$0\"); MODE=$(cat \"$D/mode.txt\"); APP=$(cat \"$D/app.txt\")",
                    "if [ \"$4\" = dumpsys ]; then echo \"    versionName=$APP\"; exit 0; fi",
                    "if [ \"$4\" = am ]; then echo 0; exit 0; fi",
                    "if [ \"$3\" != install ]; then echo ok; exit 0; fi",
                    "if [ \"$7\" != --no-streaming ]; then echo \"$2\" >> \"$D/installs.txt\"; fi",
                    "if [ \"$MODE\" = offline ]; then echo 'error: device offline'; exit 1; fi",
                    "if [ \"$MODE\" = \"$2\" ]; then echo 'adb: failed to install PhoneBox.apk: Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]'; exit 1; fi",
                    "echo Success", ""));
                File.SetUnixFileMode(fakeAdb, (UnixFileMode)0b111_101_101);
            }
            var cfgPath = Path.Combine(_dir, "config.json");
            File.WriteAllText(cfgPath, JsonSerializer.Serialize(new { adbPath = fakeAdb, deviceSerial, updates = new { auto = false } }));
            var cfg = new ConfigStore(cfgPath);
            Adb = new AdbReverse(cfg, NullLogger<AdbReverse>.Instance);

            var apkBytes = "apk-v-test"u8.ToArray();
            var sums = $"{Convert.ToHexStringLower(SHA256.HashData(apkBytes))}  PhoneBox-{Version}.apk\n";
            var relJson = $$"""
                {
                  "tag_name": "v{{Version}}",
                  "html_url": "https://example.invalid/release",
                  "assets": [
                    { "name": "PhoneBox-{{Version}}.apk", "browser_download_url": "https://example.invalid/PhoneBox-{{Version}}.apk" },
                    { "name": "SHA256SUMS-{{Version}}.txt", "browser_download_url": "https://example.invalid/SHA256SUMS-{{Version}}.txt" }
                  ]
                }
                """;
            Svc = new UpdateService(cfg, Adb, new UpdateChecksumTests.NoopLifetime(), Log)
            {
                DownloadsDir = Path.Combine(_dir, "dl"),
                Clock = () => Now,
            };
            typeof(UpdateService).GetField("_http", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(Svc, new HttpClient(new UpdateChecksumTests.FakeReleaseHandler(relJson, apkBytes, sums)));
            UpdateService.AppVersion = "0.0.1";
        }

        /// <summary>The phone that refuses installs from now on, or "none"; "offline" fails every install on its way.</summary>
        /// <summary>What the service logged, one formatted line per entry.</summary>
        public readonly CaptureLog Log = new();

        public void Refuse(string who) => File.WriteAllText(Path.Combine(_dir, "mode.txt"), who);

        /// <summary>The app version the phones report from now on (an update by hand, for instance).</summary>
        public void AppOnPhone(string version) => File.WriteAllText(Path.Combine(_dir, "app.txt"), version);

        /// <summary>Sets adb's phone list the way its loop does, change event included.</summary>
        public void Plug(params string[] serials) =>
            typeof(AdbReverse).GetMethod("SetDevices", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Adb, [serials]);

        public string[] Installs()
        {
            var installs = Path.Combine(_dir, "installs.txt");
            return File.Exists(installs) ? File.ReadAllLines(installs).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray() : [];
        }

        public void Dispose()
        {
            UpdateService.AppVersion = _prevAppVer;
            try { Directory.Delete(_dir, true); } catch { }
        }
    }
}
