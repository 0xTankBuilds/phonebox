using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace PhoneBox.Agent;

public sealed record UpdateStatus(string AgentVersion, string? AppVersion, string? Latest, string? ReleaseUrl,
    bool AgentUpdate, bool AppUpdate, long? LastCheck, string State, string? Error);

/// <summary>
/// Keeps the agent and the phone app up to date from GitHub releases (PhoneBox-&lt;v&gt;.apk and
/// PhoneBoxAgent-&lt;v&gt;-&lt;rid&gt;.zip, rid = win-x64, win-arm64, linux-x64, linux-arm64, osx-arm64 or osx-x64):
///  - phone: installed with "adb install -r" while the phone is on USB (no prompt on the phone). Android refuses
///    an APK signed with a different key, and the agent never uninstalls to force it.
///  - agent: files are swapped in place (running files are renamed to *.old, which Windows allows) and the agent
///    restarts itself. Only when running from the installed location, never from a build folder. An agent running
///    from PhoneBox.app (the macOS disk image, PhoneBox-&lt;v&gt;-&lt;rid&gt;.dmg) replaces the whole app from the new image.
/// </summary>
public sealed class UpdateService(ConfigStore cfg, AdbReverse adb, IHostApplicationLifetime life, ILogger<UpdateService> log) : BackgroundService
{
    private static readonly string InstallDir = AppPaths.InstallDir;
    private static readonly string ExeName = OperatingSystem.IsWindows() ? "PhoneBoxAgent.exe" : "PhoneBoxAgent";
    private static readonly string Downloads = Path.Combine(AppPaths.LocalDir, "updates");
    internal string DownloadsDir { get; init; } = Downloads;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private readonly SemaphoreSlim _gate = new(1, 1);

    private Release? _latest;
    private long? _lastCheck;
    private string _state = "idle";
    private string? _error;
    // phones whose app update failed for _phoneRetryFor; kept apart from AppVersion, which any phone's request sets
    private volatile string[] _phoneRetry = [];
    private volatile string? _phoneRetryFor;
    // per phone, its failed installs in a row: the once-a-minute loop waits before it tries such a phone again
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, PhoneFailure> _phoneFailures = new();
    internal Func<DateTime> Clock { get; init; } = () => DateTime.UtcNow;

    /// <summary>Android app version reported by the Android client.</summary>
    public static volatile string? AppVersion;

    public static bool RunningInstalled => SameFolder(AppContext.BaseDirectory, InstallDir);

    /// <summary>The PhoneBox.app this agent runs from (macOS disk image installs), else null.</summary>
    internal static string? BundleDir(string baseDirectory)
    {
        var exeDir = Resolved(baseDirectory);
        if (!exeDir.EndsWith("/Contents/MacOS", StringComparison.Ordinal)) return null;
        var app = Path.GetDirectoryName(Path.GetDirectoryName(exeDir));
        return app is not null && app.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? app : null;
    }

    public static bool RunningInBundle => OperatingSystem.IsMacOS() && BundleDir(AppContext.BaseDirectory) is not null;

    /// <summary>The agent can replace itself: from the install folder (setup, zip) or as PhoneBox.app (disk image).</summary>
    public static bool CanUpdateAgent => RunningInstalled || RunningInBundle;

    /// <summary>
    /// On macOS/Linux the .NET host reports the agent's folder with symbolic links resolved, while the install folder
    /// comes from HOME / XDG_DATA_HOME and may go through one (a home folder moved to another disk and linked back), so
    /// both sides are resolved before comparing.
    /// </summary>
    internal static bool SameFolder(string a, string b) =>
        string.Equals(Resolved(a), Resolved(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static string Resolved(string folder)
    {
        var full = Path.GetFullPath(folder).TrimEnd('\\', '/');
        if (OperatingSystem.IsWindows()) return full;
        IntPtr real;
        try { real = realpath(full, IntPtr.Zero); } // null when the folder does not exist: compare the path as it is
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return full; } // runs at startup: never fail it
        if (real == IntPtr.Zero) return full;
        try { return (Marshal.PtrToStringUTF8(real) ?? full).TrimEnd('/'); }
        finally { free(real); }
    }

    [DllImport("libc")] private static extern IntPtr realpath(string path, IntPtr resolved);
    [DllImport("libc")] private static extern void free(IntPtr pointer);

    /// <summary>A phone whose app update to the latest release failed has not had a successful retry yet.</summary>
    private bool PhoneRetryPending => _latest?.Version is { } latest && _phoneRetryFor == latest
        && _phoneRetry.Any(cfg.Get().UsesUsbDevice);

    public UpdateStatus Status(bool includeAndroid = true)
    {
        var latest = _latest?.Version;
        var appVersion = includeAndroid ? AppVersion : null;
        return new UpdateStatus(AppPaths.Version, appVersion, latest, _latest?.Url,
            latest is not null && Newer(latest, AppPaths.Version) && (RunningInBundle ? _latest!.AgentDmg : _latest!.AgentZip) is not null,
            includeAndroid && latest is not null && _latest!.Apk is not null
                && (appVersion is not null && Newer(latest, appVersion) || PhoneRetryPending),
            _lastCheck, _state, _error);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneBox/" + AppPaths.Version);
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        CleanupOldFiles();
        if (RunningInBundle) CleanupBundleLeftovers(BundleDir(AppContext.BaseDirectory)!);
        if (RunningInstalled) RemoveFrameworkDependentLeftovers(InstallDir, SingleFile);
        await Task.Delay(TimeSpan.FromSeconds(20), ct);
        var nextCheck = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            if (DateTime.UtcNow >= nextCheck)
            {
                await CheckAsync(ct);
                // a failed check (GitHub answering 504 now and then) is retried soon instead of in 6 hours
                nextCheck = DateTime.UtcNow + (_error?.StartsWith("Update check failed") == true ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(6));
            }
            // an automatic agent update goes first: an APK download holds the same gate for minutes and must not
            // hold up the agent's own update when no phone is waiting on it (#1274)
            if (cfg.Get().Updates.Auto) await ApplyAsync(ct, automatic: true);
            if (Status().AppUpdate) await PrefetchPhoneApkAsync(ct);
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
        }
    }

    public async Task CheckAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try { await CheckCoreAsync(ct); }
        finally { _gate.Release(); }
    }

    /// <summary>The check itself; the caller holds <see cref="_gate"/> (it is not reentrant).</summary>
    private async Task CheckCoreAsync(CancellationToken ct)
    {
        try
        {
            _state = "checking";
            var repo = cfg.Get().Updates.Repo;
            using var doc = JsonDocument.Parse(await ApiStringAsync($"https://api.github.com/repos/{repo}/releases/latest", ct));
            var r = doc.RootElement;
            foreach (var a in r.GetProperty("assets").EnumerateArray())
                if (a.GetProperty("browser_download_url").GetString() is { } url && a.TryGetProperty("url", out var api) && api.GetString() is { } apiUrl)
                    _apiUrls[url] = apiUrl;
            _latest = SelectAssets(r, AppPaths.Rid);
            _lastCheck = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _error = null;
            _state = "idle";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _error = "Update check failed: " + ex.Message;
            _state = "idle";
        }
    }

    /// <summary>Installs whatever is newer: the phone app first (needs USB), then the agent (restarts it).</summary>
    /// <param name="automatic">
    /// Called by the once-a-minute loop: a PhoneBox.app update that already failed for this release is not tried again by
    /// itself, and a phone whose app install failed is tried again only after a wait (<see cref="PhoneWaits"/>).
    /// </param>
    public async Task ApplyAsync(CancellationToken ct = default, bool automatic = false)
    {
        var s = Status();
        if (!s.AppUpdate && !s.AgentUpdate) return;
        if (!await _gate.WaitAsync(0, ct)) return;
        try
        {
            // the agent was just replaced and is restarting: this (old) process still sees the update as pending,
            // and a second swap would trip over its own files
            if (_state == "restarting") return;
            var attempted = false;
            var failed = false;
            if (s.AppUpdate && adb.Connected)
            {
                attempted = true;
                // a phone that refuses the app must not keep the agent itself from updating
                try
                {
                    // a phone whose install failed (now, or earlier and still waiting), or no phone here with the app: say
                    // so next to the update
                    if (await UpdatePhoneAsync(ct, automatic) is { } note) { failed = true; _error = note; }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    failed = true;
                    _error = ex.Message;
                    log.LogWarning("phone update failed: {Msg}", ex.Message);
                }
            }
            // asked for by hand, but there is no phone to install on: say so, or the button looks like it did nothing.
            // An earlier install failure stays instead, since it is why that phone's update is still pending.
            else if (s.AppUpdate && !automatic && !PhoneRetryPending)
            {
                failed = true;
                _error = "The phone app was not updated. "
                    + (adb.UsbProblem ?? "Connect the phone over USB, or choose its Wi-Fi ADB address under Phone to use (a phone over Wi-Fi is used only when it is picked there), then try again.");
                log.LogWarning("{Msg}", _error);
            }
            if (s.AgentUpdate && CanUpdateAgent && !(automatic && RunningInBundle && _bundleFailedVersion is { } failed1 && failed1 == _latest?.Version))
            {
                attempted = true;
                if (RunningInBundle) await UpdateBundleAsync(ct);
                else await UpdateAgentAsync(ct);
            }
            // A phone still waiting for its retry (unplugged during this round, so nothing was installed on it) keeps the
            // reason its update failed: the update stays pending in Status and needs that explanation next to it.
            if (attempted && !failed && !PhoneRetryPending) _error = null;
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            log.LogWarning("update failed: {Msg}", ex.Message);
        }
        finally
        {
            if (_state != "restarting") _state = "idle";
            _gate.Release();
        }
    }

    /// <summary>
    /// Installs the phone app on the connected phones that do not have it, from the GitHub release of this agent's
    /// version (or the latest one): for agents installed on their own, e.g. with winget or Scoop.
    /// </summary>
    public async Task<string?> InstallAppAsync(CancellationToken ct = default)
    {
        var targets = adb.MissingApp.Where(cfg.Get().UsesUsbDevice).ToArray();
        if (targets.Length == 0) return "no connected phone is missing the app";
        if (!await _gate.WaitAsync(0, ct)) return "an update is already running";
        try
        {
            _state = "installing the phone app";
            if (_latest is null) { await CheckCoreAsync(ct); _state = "installing the phone app"; } // not CheckAsync: this method already holds the gate
            if (_latest?.Apk is null) return "could not find the phone app in the GitHub releases";
            var apk = await VerifiedDownloadAsync(_latest.Apk, $"PhoneBox-{_latest.Version}.apk", ct);
            var adbExe = AdbReverse.FindAdb(cfg.Get().AdbPath) ?? throw new InvalidOperationException("adb not found");
            var failed = new List<string>();
            var attempted = false;
            foreach (var serial in targets)
            {
                try
                {
                    if (!cfg.Get().UsesUsbDevice(serial)) continue;
                    attempted = true;
                    // for the user on the screen only, not every user and profile on the phone (#960)
                    if (await ForegroundUserAsync(adbExe, serial, ct) is not { } user)
                    {
                        failed.Add($"installing on {serial} failed: adb did not say which Android user is on the screen");
                        continue;
                    }
                    // "pm path", behind MissingApp, looks at user 0: the user on the screen may have the app already
                    if (AppInstalledFor(await InstalledDumpAsync(adbExe, serial, ct), user) == true)
                    {
                        log.LogInformation("phone app is already installed on {Serial} for Android user {User}", serial, user);
                        continue;
                    }
                    var output = await InstallAsync(adbExe, serial, apk, replace: false, user, ct);
                    if (!output.Contains("Success")) failed.Add($"installing on {serial} failed: {output.Trim().Split('\n').LastOrDefault()}");
                    else log.LogInformation("phone app {Version} installed on {Serial}", _latest.Version, serial);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    failed.Add($"installing on {serial} failed: {ex.Message}");
                }
            }
            return failed.Count > 0 ? string.Join("; ", failed)
                : attempted ? null : "no connected phone is missing the app";
        }
        catch (Exception ex) { return ex.Message; }
        finally
        {
            _state = "idle";
            _gate.Release();
        }
    }

    /// <summary>What <see cref="PhoneApkFor"/> can give a phone app that asks to update itself (#1274).</summary>
    public enum PhoneApkState { None, Preparing, Failed, Ready }

    // the APK last checked against its release's SHA256SUMS for a phone that updates itself, and its hash, which is
    // checked again each time it is handed out
    private sealed record PhoneApk(string Version, string Path, string Sha256);
    private volatile PhoneApk? _phoneApk;
    private int _phoneApkFetching;
    // a release whose APK could not be prepared (a stalled download, or one that keeps failing its checksum) is tried
    // again later and later instead of being downloaded every minute; only the one fetcher at a time touches these
    private string? _phoneApkFailedVersion;
    private int _phoneApkFailures;
    private DateTime _phoneApkRetryAt;

    /// <summary>
    /// How long preparing the phone's APK may take. The body is read after the headers arrive, where HttpClient's own
    /// timeout no longer applies, so a server that stalls would otherwise keep the update gate for good.
    /// </summary>
    internal TimeSpan PhoneApkDeadline { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>The wait before preparing the same release's APK again after <paramref name="failures"/> failures: 2 minutes, doubling up to an hour.</summary>
    internal static TimeSpan PhoneApkBackoff(int failures) => TimeSpan.FromMinutes(Math.Min(60, 2 << Math.Clamp(failures - 1, 0, 5)));

    /// <summary>
    /// The latest release can be handed to a phone over the paired link: it has an APK and a SHA256SUMS file to check it
    /// against. The panel makes its update notice tappable only then.
    /// </summary>
    public bool WifiApk => _latest is { Apk: not null, Sums: not null };

    /// <summary>
    /// The APK of the latest release for a phone app that updates itself over the paired link (#1274), when
    /// <paramref name="appVersion"/> (the asking app's own X-PhoneBox-App) is older than that release. Only a file
    /// checked against the release's SHA256SUMS, and checked again now, is handed out: the phone installs what it gets.
    /// Never downloads: a file that is not ready yet is fetched in the background (<see cref="PrefetchPhoneApkAsync"/>)
    /// and the phone is told to try again, so its request never waits on GitHub or on an update holding the gate.
    /// </summary>
    public (PhoneApkState State, string? Path, string? Version) PhoneApkFor(string? appVersion)
    {
        var latest = _latest;
        if (appVersion is not { Length: > 0 and < 32 } || latest?.Apk is null || latest.Sums is null || !Newer(latest.Version, appVersion))
            return (PhoneApkState.None, null, null);
        if (_phoneApk is { } ready && ready.Version == latest.Version)
        {
            if (IsReadyPhoneApk(ready))
                return (PhoneApkState.Ready, ready.Path, ready.Version);
            // Clear the stale reference so concurrent callers don't keep probing a file that is being deleted/replaced.
            Interlocked.CompareExchange(ref _phoneApk, null, ready);
        }
        if (latest.Version == _phoneApkFailedVersion && DateTime.UtcNow < _phoneApkRetryAt)
            return (PhoneApkState.Failed, null, null);
        _ = Task.Run(() => PrefetchPhoneApkAsync(life.ApplicationStopping));
        return (PhoneApkState.Preparing, null, null);
    }

    /// <summary>
    /// Downloads the APK of the latest release and checks it against its SHA256SUMS ahead of a phone's tap (#1274): run by
    /// the once-a-minute loop while an app update is pending, and by a phone's request that found it not ready. Skipped
    /// while an update holds the gate (the loop tries again a minute later). The download as a whole is bounded by
    /// <see cref="PhoneApkDeadline"/>; a failure is logged and the same release is tried again after <see cref="PhoneApkBackoff"/>.
    /// </summary>
    internal async Task PrefetchPhoneApkAsync(CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _phoneApkFetching, 1) == 1) return;
        string? version = null;
        try
        {
            if (!await _gate.WaitAsync(0, ct)) return;
            try
            {
                var latest = _latest;
                if (latest?.Apk is null || latest.Sums is null) return;
                if (_phoneApk is { } have && have.Version == latest.Version && File.Exists(have.Path) && HashMatches(have.Path, have.Sha256)) return;
                if (latest.Version == _phoneApkFailedVersion && DateTime.UtcNow < _phoneApkRetryAt) return;
                version = latest.Version;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(PhoneApkDeadline);
                var path = await VerifiedDownloadAsync(latest.Apk, $"PhoneBox-{latest.Version}.apk", deadline.Token, requireSums: true);
                string sha;
                using (var stream = File.OpenRead(path)) sha = Convert.ToHexStringLower(SHA256.HashData(stream));
                _phoneApk = new PhoneApk(latest.Version, path, sha);
                _phoneApkFailedVersion = null;
                _phoneApkFailures = 0;
            }
            finally { _gate.Release(); }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            if (version is not null)
            {
                _phoneApkFailures = version == _phoneApkFailedVersion ? _phoneApkFailures + 1 : 1;
                _phoneApkFailedVersion = version;
                _phoneApkRetryAt = DateTime.UtcNow + PhoneApkBackoff(_phoneApkFailures);
            }
            var why = ex is OperationCanceledException ? $"the download took longer than {PhoneApkDeadline}" : ex.Message;
            log.LogInformation("could not prepare the phone app for an update over the paired link: {Msg}", why);
        }
        finally { Volatile.Write(ref _phoneApkFetching, 0); }
    }

    /// <summary>
    /// GET /api/app/apk: the phone app updating itself over the paired link (#1274), for a phone whose USB port only
    /// charges. It takes no parameters, so the phone gets that one file or nothing; Android installs it only over an app
    /// signed with the same key. 503 with <c>preparing</c> while the agent is still fetching it.
    /// </summary>
    internal static IResult PhoneApkResult(HttpRequest req, UpdateService upd)
    {
        if (RequestGate.IsIosApp(req.Headers)) return Results.NotFound();
        var (state, path, version) = upd.PhoneApkFor(req.Headers["X-PhoneBox-App"].ToString());
        return state switch
        {
            PhoneApkState.Ready => Results.File(path!, "application/vnd.android.package-archive", $"PhoneBox-{version}.apk"),
            PhoneApkState.Failed => Results.Json(new { error = "The computer could not prepare the update; it will try again later.", preparing = false },
                statusCode: StatusCodes.Status503ServiceUnavailable),
            PhoneApkState.Preparing => Results.Json(new { error = "The computer is preparing the update; try again in a minute.", preparing = true },
                statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Results.NotFound(),
        };
    }

    /// <summary>
    /// Replaces the app on the connected phones that have it. A phone without the app is never given it here (#951):
    /// having USB debugging on is no consent to an install, and Install the phone app is the way to put it there.
    /// </summary>
    /// <param name="automatic">
    /// Called by the once-a-minute loop, which does not install again on a phone whose install failed for a while
    /// (<see cref="PhoneWaits"/>).
    /// </param>
    /// <returns>
    /// The phones whose install failed and why (those still waiting to be tried again included), or why no phone was
    /// updated when the only phones found do not have the app; otherwise null.
    /// </returns>
    private async Task<string?> UpdatePhoneAsync(CancellationToken ct, bool automatic)
    {
        // the loop says so only when it installs: a round that finds every phone current or still waiting would show it
        // for a moment each minute
        if (!automatic) _state = "updating phone app";
        // decided before the download: a phone that already has the new app can report it while the APK downloads,
        // and must not turn this into a retry that skips the phones that never got it
        var appCurrent = AppVersion is not null && !Newer(_latest!.Version, AppVersion);
        var apk = await VerifiedDownloadAsync(_latest!.Apk!, $"PhoneBox-{_latest.Version}.apk", ct);
        var adbExe = AdbReverse.FindAdb(cfg.Get().AdbPath) ?? throw new InvalidOperationException("adb not found");
        var connected = adb.Devices.Split(", ", StringSplitOptions.RemoveEmptyEntries);
        var retry = _phoneRetryFor == _latest.Version ? _phoneRetry : [];
        var targets = PhoneTargets(connected, appCurrent, retry);
        // the phones that "Phone to use" leaves out are not updated: name them, so the log says why
        foreach (var other in adb.AllDevices.Except(connected).Where(d => !cfg.Get().IgnoredDeviceSerials.Contains(d, StringComparer.Ordinal)))
            SkipOnce(other, AgentConfig.IsNetworkSerial(other)
                ? "it is connected over the network, and Settings › Phone connection › Phone to use does not name it"
                : "Settings › Phone connection › Phone to use names another phone");
        var attempted = new HashSet<string>();
        var updated = 0;
        var withoutApp = new List<string>();
        var failed = new List<(string Serial, string Why)>();
        // remembered per phone for the wait before the next try; the reason is logged once per release, not each minute
        void Failed(string serial, string why, bool refused)
        {
            failed.Add((serial, why));
            _phoneFailures[serial] = NextPhoneFailure(_phoneFailures.GetValueOrDefault(serial), _latest!.Version, why, refused, Clock());
            SkipOnce(serial, why, LogLevel.Warning);
        }
        foreach (var serial in targets)
        {
            if (!cfg.Get().UsesUsbDevice(serial)) continue;
            string output;
            try
            {
                // asked here every time: the adb loop's "app missing" also covers a "pm path" that failed, so it is no proof.
                // Only for the user on the screen: an app in Dual Messenger or Secure Folder alone is left alone (#960).
                var user = await ForegroundUserAsync(adbExe, serial, ct);
                var dump = user is null ? "" : await InstalledDumpAsync(adbExe, serial, ct);
                if (!cfg.Get().UsesUsbDevice(serial)) continue;
                var installed = user is { } u ? AppInstalledFor(dump, u) : null;
                // no answer from the phone: not installed on a guess, and it stays pending, so the next round asks again
                if (installed is null)
                {
                    SkipOnce(serial, "adb did not say which Android user is on the screen or which app version it has; it is tried again later");
                    continue;
                }
                attempted.Add(serial);
                if (installed == false && AppInstalledOn(dump) == true)
                {
                    withoutApp.Add(serial);
                    SkipOnce(serial, $"the PhoneBox app is installed only in another Android user or profile, not for user {user}; it is left alone");
                    continue;
                }
                if (installed == false)
                {
                    withoutApp.Add(serial);
                    SkipOnce(serial, "the PhoneBox app is not installed there, and an update never installs it (Settings › General › Install the phone app does)");
                    continue;
                }
                // updated another way meanwhile (by hand, or from a store): nothing to install, and no retry left (#353)
                if (AppCurrentOn(dump, _latest.Version))
                {
                    updated++;
                    _phoneFailures.TryRemove(serial, out _);
                    log.LogInformation("phone app on {Serial} is already {Version}", serial, _latest.Version);
                    continue;
                }
                // A phone that refused the install (a Xiaomi with Install via USB off) refuses it again a minute later, so
                // the loop waits before it sends the app again. The checks above send nothing and still run each round, so
                // a phone updated by hand is no longer pending. A waiting phone stays pending with its reason; Update now
                // tries at once.
                if (_phoneFailures.TryGetValue(serial, out var last) && PhoneWaits(last, _latest.Version, automatic, Clock()))
                {
                    failed.Add((serial, last.Why));
                    continue;
                }
                // a try after a failed one is logged each time, since the failure itself is logged only once per reason
                if (last is { } previous && previous.Version == _latest.Version)
                    log.LogInformation("phone app on {Serial}: installing again after {Count} failed install(s)", serial, previous.Count);
                _state = "updating phone app";
                output = await InstallAsync(adbExe, serial, apk, replace: true, user!.Value, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                attempted.Add(serial);
                Failed(serial, ex.Message, refused: false); // a phone that hangs (time limit) must not cost the others their update
                continue;
            }
            if (!output.Contains("Success"))
            {
                // the next phone still gets its update (a refused one, e.g. signed with another key, keeps its app)
                var why = output.Trim().Split('\n').LastOrDefault() ?? "";
                Failed(serial, InstallHint(output) is { } hint ? $"{why}. {hint}" : why, InstallRefused(output));
                continue;
            }
            updated++;
            _phoneFailures.TryRemove(serial, out _);
            log.LogInformation("phone app on {Serial} updated to {Version}", serial, _latest.Version);
            try { await Run(adbExe, ["-s", serial, "shell", "am", "start", "-n", AdbReverse.PanelActivity], ct); }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogInformation("{Serial}: could not open the panel after the update ({Msg})", serial, ex.Message); // updated anyway
            }
        }
        _phoneRetry = NextPhoneRetry(retry, attempted.ToArray(), failed.Select(f => f.Serial).Concat(targets.Except(attempted)).ToArray());
        _phoneRetryFor = _latest.Version;
        // a phone that failed keeps the update pending (Status), whatever version the other phones report. Returned, not
        // thrown: Failed has logged it once, and the caller would log it again every minute.
        if (failed.Count > 0) return "phone update failed on " + string.Join("; ", failed.Select(f => $"{f.Serial}: {f.Why}"));
        // only a phone that has the new app now says the app is current: a skipped one changes nothing
        if (updated > 0) AppVersion = _latest.Version;
        return updated == 0 && withoutApp.Count > 0
            ? $"The phone app was not updated: {string.Join(", ", withoutApp)} {(withoutApp.Count == 1 ? "does" : "do")} not have it. "
              + "An update only replaces an installed app; Settings › General › Install the phone app installs it."
            : null;
    }

    // the phones already named in the log as skipped, or as failed for the same reason, for this release, so the
    // once-a-minute loop says it once
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _skipLogged = new();

    private void SkipOnce(string serial, string why, LogLevel level = LogLevel.Information)
    {
        if (_skipLogged.TryAdd($"{_latest?.Version}|{serial}|{why}", 0))
            log.Log(level, "phone app on {Serial} not updated: {Why}", serial, why);
    }

    // Next to PhoneBox.app, so the swap is a rename on one volume.
    private const string BundleStaging = ".PhoneBox-update.app", BundleOld = ".PhoneBox-old.app";

    /// <summary>
    /// PhoneBox.app (macOS disk image): download the release's .dmg (checked against SHA256SUMS like every asset), copy
    /// the new PhoneBox.app out of it, check its signature, swap it for the running one and restart. The app is replaced
    /// as a whole, because a bundle's signature seals its files: swapping only the executable would break it.
    /// </summary>
    private async Task UpdateBundleAsync(CancellationToken ct)
    {
        try { await UpdateBundleCoreAsync(ct); }
        // A failure that trying again will not change (a folder that is not writable, a signature that does not match) is
        // remembered for this release: the loop that runs every minute must not download and check the image again each time.
        catch (Exception ex) when (ex is not OperationCanceledException && !Transient(ex, ct))
        {
            _bundleFailedVersion = _latest?.Version;
            throw;
        }
    }

    // the release whose app update failed for a reason that a retry does not fix; a newer release, or Install update by hand, tries again
    private volatile string? _bundleFailedVersion;

    private async Task UpdateBundleCoreAsync(CancellationToken ct)
    {
        _state = "updating agent";
        var app = BundleDir(AppContext.BaseDirectory)!;
        var parent = Path.GetDirectoryName(app)!;
        var staging = Path.Combine(parent, BundleStaging);
        // before the download: an app in a folder the user cannot write to fails at once, not after 50 MB
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        try { Directory.CreateDirectory(staging); Directory.Delete(staging); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            throw new InvalidOperationException($"{parent} is not writable, so PhoneBox.app cannot update itself there; move it to ~/Applications or install the new version by hand");
        }
        var dmg = await VerifiedDownloadAsync(_latest!.AgentDmg!, $"PhoneBox-{_latest.Version}-{AppPaths.Rid}.dmg", ct, requireSums: true);
        try
        {
            await ExtractAppAsync(dmg, staging, ct);
            var verify = new ProcessStartInfo("/usr/bin/codesign");
            foreach (var arg in new[] { "--verify", "--deep", "--strict", staging }) verify.ArgumentList.Add(arg);
            var signed = await ToolProcess.RunAsync(verify, TimeSpan.FromMinutes(1), ct);
            if (signed.ExitCode != 0) throw new InvalidOperationException("the new PhoneBox.app's signature does not verify; the update was not installed: " + (signed.Output + signed.Error).Trim());
            // The new app must be signed by the identity of the one that runs. A valid signature alone would accept any
            // certificate (SHA256SUMS comes from the same release as the image). A copy signed ad hoc (a build from source) has
            // only a hash as its requirement, which cannot be pinned.
            var running = await DesignatedRequirementAsync(app, ct);
            if (!CodeHashOnly(running))
            {
                var pin = new ProcessStartInfo("/usr/bin/codesign");
                foreach (var arg in new[] { "--verify", "-R=" + running, staging }) pin.ArgumentList.Add(arg);
                var pinned = await ToolProcess.RunAsync(pin, TimeSpan.FromMinutes(1), ct);
                if (pinned.ExitCode != 0) throw new InvalidOperationException("the new PhoneBox.app is not signed by the same identity as the running one; the update was not installed: " + (pinned.Output + pinned.Error).Trim());
            }
            else log.LogWarning("the running PhoneBox.app is signed ad hoc (its requirement is only a code hash), so the update's signing identity cannot be checked against it");
            // The path is read now: once the running app is renamed, the OS no longer says where it lives.
            AppRestart.Executable = Environment.ProcessPath;
            SwapBundle(app, staging);
        }
        catch
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            throw;
        }
        log.LogInformation("agent updated to {Version}, restarting", _latest.Version);
        _state = "restarting";
        AppRestart.Requested = true;
        life.StopApplication();
    }

    /// <summary>The designated requirement codesign reports for a signed app or binary; throws when it cannot be read.</summary>
    internal static async Task<string> DesignatedRequirementAsync(string path, CancellationToken ct)
    {
        var start = new ProcessStartInfo("/usr/bin/codesign");
        foreach (var arg in new[] { "-d", "-r-", path }) start.ArgumentList.Add(arg);
        var result = await ToolProcess.RunAsync(start, TimeSpan.FromMinutes(1), ct);
        // A lookup that failed is not "ad hoc": it must not turn the identity check off
        if (result.ExitCode != 0 || ParseDesignatedRequirement(result.Output + "\n" + result.Error) is not { } requirement)
            throw new InvalidOperationException("could not read the running PhoneBox.app's signing requirement, so the update's signer cannot be checked and it was not installed: " + (result.Output + result.Error).Trim());
        return requirement;
    }

    internal static string? ParseDesignatedRequirement(string codesignOutput)
    {
        const string prefix = "designated => ";
        foreach (var line in codesignOutput.Split('\n'))
            if (line.StartsWith(prefix, StringComparison.Ordinal)) return line[prefix.Length..].Trim();
        return null;
    }

    /// <summary>
    /// True only for an ad hoc signature, whose whole requirement is the hash of that one build (cdhash H"..."): there is no
    /// identity to pin. Any other requirement is enforced on the update, and an empty one is refused.
    /// </summary>
    internal static bool CodeHashOnly(string? requirement)
    {
        if (string.IsNullOrWhiteSpace(requirement)) throw new InvalidOperationException("the running PhoneBox.app has an empty signing requirement, so the update's signer cannot be checked and it was not installed");
        // the whole expression, nothing before or after: "cdhash H"..." or anchor apple generic" is not a plain hash
        return System.Text.RegularExpressions.Regex.IsMatch(requirement.Trim(), "^cdhash H\"[0-9a-fA-F]+\"$");
    }

    /// <summary>Copies PhoneBox.app out of a disk image into <paramref name="destination"/> (the image is mounted read-only and detached again).</summary>
    internal static async Task ExtractAppAsync(string dmg, string destination, CancellationToken ct)
    {
        var mount = Path.Combine(Path.GetTempPath(), "phonebox-dmg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(mount);
        try
        {
            var attach = new ProcessStartInfo("/usr/bin/hdiutil");
            foreach (var arg in new[] { "attach", dmg, "-nobrowse", "-readonly", "-noverify", "-mountpoint", mount }) attach.ArgumentList.Add(arg);
            var attached = await ToolProcess.RunAsync(attach, TimeSpan.FromMinutes(2), ct);
            // "Resource temporarily unavailable" (EAGAIN): the disk image service is busy for a moment; try again
            for (var retry = 0; retry < 3 && attached.ExitCode != 0 && (attached.Output + attached.Error).Contains("temporarily unavailable", StringComparison.OrdinalIgnoreCase); retry++)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
                attached = await ToolProcess.RunAsync(attach, TimeSpan.FromMinutes(2), ct);
            }
            if (attached.ExitCode != 0) throw new InvalidOperationException("could not open the disk image: " + (attached.Output + attached.Error).Trim());
            try
            {
                var source = Path.Combine(mount, "PhoneBox.app");
                if (!Directory.Exists(source)) throw new InvalidOperationException("the disk image has no PhoneBox.app");
                var copy = new ProcessStartInfo("/usr/bin/ditto"); // keeps the signature, permissions and extended attributes
                copy.ArgumentList.Add(source);
                copy.ArgumentList.Add(destination);
                var copied = await ToolProcess.RunAsync(copy, TimeSpan.FromMinutes(2), ct);
                if (copied.ExitCode != 0) throw new InvalidOperationException("could not copy PhoneBox.app out of the disk image: " + (copied.Output + copied.Error).Trim());
            }
            finally
            {
                var detach = new ProcessStartInfo("/usr/bin/hdiutil");
                foreach (var arg in new[] { "detach", mount, "-force" }) detach.ArgumentList.Add(arg);
                try { await ToolProcess.RunAsync(detach, TimeSpan.FromMinutes(1), CancellationToken.None); } catch { }
            }
        }
        finally
        {
            try { Directory.Delete(mount); } catch { } // an empty folder once detached
        }
    }

    /// <summary>Puts <paramref name="staging"/> where <paramref name="app"/> is, in two renames; the old app is kept aside until the new one is in place.</summary>
    internal static void SwapBundle(string app, string staging)
    {
        var old = Path.Combine(Path.GetDirectoryName(app)!, BundleOld);
        if (Directory.Exists(old)) Directory.Delete(old, true);
        Directory.Move(app, old); // a running app can be renamed: its open files stay valid
        try { Directory.Move(staging, app); }
        catch
        {
            Directory.Move(old, app);
            throw;
        }
        try { Directory.Delete(old, true); } catch { } // the next start removes what is left
    }

    private static void CleanupBundleLeftovers(string app)
    {
        var parent = Path.GetDirectoryName(app)!;
        foreach (var name in new[] { BundleStaging, BundleOld })
            try { var path = Path.Combine(parent, name); if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }

    private async Task UpdateAgentAsync(CancellationToken ct)
    {
        _state = "updating agent";
        var zip = await VerifiedDownloadAsync(_latest!.AgentZip!, $"PhoneBoxAgent-{_latest.Version}.zip", ct);
        var staging = Path.Combine(DownloadsDir, "agent-" + _latest.Version);
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        ZipFile.ExtractToDirectory(zip, staging);
        if (!File.Exists(Path.Combine(staging, ExeName))) throw new InvalidOperationException($"the agent package has no {ExeName}");

        foreach (var src in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(staging, src);
            var dst = Path.Combine(InstallDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            if (File.Exists(dst))
            {
                var old = dst + ".old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(dst, old); // works even while the file is in use
            }
            File.Move(src, dst);
        }
        if (!OperatingSystem.IsWindows()) // zip files do not keep the executable bit
            File.SetUnixFileMode(Path.Combine(InstallDir, ExeName), (UnixFileMode)0b111_101_101);
        log.LogInformation("agent updated to {Version}, restarting", _latest.Version);
        _state = "restarting";
        AppRestart.Requested = true;
        life.StopApplication();
    }

    /// <summary>Release asset download links → the same assets on api.github.com (filled by <see cref="CheckAsync"/>).</summary>
    private readonly Dictionary<string, string> _apiUrls = [];

    /// <summary>Maximum time to wait for the next chunk of a release asset download before treating it as stalled (#1389).</summary>
    internal TimeSpan DownloadStallTimeout { get; set; } = TimeSpan.FromSeconds(60);

    internal async Task<string> DownloadAsync(string url, string name, CancellationToken ct)
    {
        Directory.CreateDirectory(DownloadsDir);
        var path = Path.Combine(DownloadsDir, name);
        if (File.Exists(path)) return path;
        var tmp = path + ".part";
        log.LogInformation("downloading {Name}", name);
        try
        {
            try { await DownloadToAsync(url, null, tmp, ct); }
            catch (Exception ex) when (Transient(ex, ct) && _apiUrls.TryGetValue(url, out var api))
            {
                // github.com's download links sometimes answer 504 while the API serves the same file fine
                log.LogInformation("download of {Name} failed ({Msg}); trying the GitHub API", name, ex.Message);
                try { await DownloadToAsync(api, "application/octet-stream", tmp, ct); }
                catch (Exception ex2) when (Transient(ex2, ct))
                {
                    var token = await GhTokenAsync(ct);
                    if (token is null) throw;
                    await DownloadToAsync(api, "application/octet-stream", tmp, ct, token);
                }
            }
            File.Move(tmp, path, true);
            return path;
        }
        catch (Exception ex)
        {
            log.LogWarning("download of {Name} failed: {Msg}", name, ex.Message);
            try { if (File.Exists(tmp)) File.Delete(tmp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>
    /// GET on api.github.com. GitHub sometimes answers anonymous requests with 503 / 504 while it serves signed-in ones;
    /// then the request is repeated with the GitHub CLI's token, if gh is installed and signed in. The token is sent to
    /// api.github.com only (.NET drops the Authorization header when it follows a redirect to the download host).
    /// </summary>
    /// <param name="accept">A media type in place of the client's default (application/vnd.github+json).</param>
    /// <param name="maxBytes">The longest answer read; a longer one fails with <see cref="InvalidDataException"/>.</param>
    private async Task<string> ApiStringAsync(string url, CancellationToken ct, string? accept = null, long maxBytes = long.MaxValue)
    {
        try { return await GetStringAsync(_http, url, accept, null, maxBytes, ct); }
        catch (Exception ex) when (Transient(ex, ct))
        {
            var token = await GhTokenAsync(ct);
            if (token is null) throw;
            log.LogInformation("GitHub API without a token failed ({Msg}); retrying with the gh CLI's token", ex.Message);
            return await GetStringAsync(_http, url, accept, token, maxBytes, ct);
        }
    }

    /// <summary>
    /// One GET read as UTF-8 text: with <paramref name="accept"/> in place of the client's default media type, the
    /// token only for api.github.com, and at most <paramref name="maxBytes"/> read (a longer answer is refused, not cut).
    /// </summary>
    internal static async Task<string> GetStringAsync(HttpClient http, string url, string? accept, string? token, long maxBytes, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (accept is not null) { req.Headers.Accept.Clear(); req.Headers.Accept.ParseAdd(accept); } // replaces the default
        if (token is not null && IsGitHubApi(url)) req.Headers.Authorization = new("Bearer", token);
        using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();
        if (res.Content.Headers.ContentLength > maxBytes) throw new InvalidDataException($"the answer is over {maxBytes} bytes");
        await using var src = await res.Content.ReadAsStreamAsync(ct);
        using var buf = new MemoryStream();
        var chunk = new byte[81920];
        int n;
        while ((n = await src.ReadAsync(chunk, ct)) > 0)
        {
            if (buf.Length + n > maxBytes) throw new InvalidDataException($"the answer is over {maxBytes} bytes");
            buf.Write(chunk, 0, n);
        }
        return System.Text.Encoding.UTF8.GetString(buf.GetBuffer(), 0, (int)buf.Length);
    }

    /// <summary>A failed request worth another route: an HTTP error or HttpClient's own timeout (not our cancellation).</summary>
    public static bool Transient(Exception ex, CancellationToken ct) =>
        ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested);

    /// <summary>The only host the GitHub CLI's token is ever sent to.</summary>
    public static bool IsGitHubApi(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>The GitHub CLI's token (gh auth token), or null when gh is missing or not signed in.</summary>
    internal static async Task<string?> GhTokenAsync(CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            var t = (await GitHubMonitor.Gh(["auth", "token"], cts.Token)).Trim();
            return t.Length > 0 && !t.Contains(' ') ? t : null;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return null; }
    }

    private async Task DownloadToAsync(string url, string? accept, string file, CancellationToken ct, string? token = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (accept is not null) { req.Headers.Accept.Clear(); req.Headers.Accept.ParseAdd(accept); }
        if (token is not null && IsGitHubApi(url)) req.Headers.Authorization = new("Bearer", token);
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();
        await using var src = await res.Content.ReadAsStreamAsync(ct);
        await using (var dst = File.Create(file))
        {
            var buf = new byte[81920];
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            while (true)
            {
                stall.CancelAfter(DownloadStallTimeout);
                int read;
                try { read = await src.ReadAsync(buf, stall.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new TaskCanceledException($"Download stalled (no data for {DownloadStallTimeout.TotalSeconds:0.#}s)");
                }
                if (read == 0) break;
                await dst.WriteAsync(buf.AsMemory(0, read), ct);
            }
            stall.CancelAfter(Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Removes *.old files left behind by the previous update, plus old downloads.</summary>
    private static void CleanupOldFiles()
    {
        try
        {
            if (Directory.Exists(InstallDir))
                foreach (var f in Directory.EnumerateFiles(InstallDir, "*.old", SearchOption.AllDirectories))
                    try { File.Delete(f); } catch { }
            if (Directory.Exists(Downloads))
                foreach (var f in Directory.EnumerateFileSystemEntries(Downloads).Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-7)))
                    try { if (Directory.Exists(f)) Directory.Delete(f, true); else File.Delete(f); } catch { }
        }
        catch { }
    }

    /// <summary>True when this agent runs as a self-contained single file (the release builds).</summary>
#pragma warning disable IL3000 // empty in a single-file app: that is exactly what this checks
    internal static bool SingleFile => string.IsNullOrEmpty(typeof(UpdateService).Assembly.Location);
#pragma warning restore IL3000

    /// <summary>
    /// Files of the framework-dependent agent (releases up to 0.9.6). The updater only adds and replaces files, so an
    /// install updated to a single-file release keeps them; the single-file agent never loads them.
    /// </summary>
    internal static readonly string[] FrameworkDependentFiles =
    [
        "PhoneBoxAgent.dll", "PhoneBoxAgent.deps.json", "PhoneBoxAgent.runtimeconfig.json",
        "NAudio.dll", "NAudio.Core.dll", "NAudio.Midi.dll", "NAudio.Wasapi.dll", "NAudio.WinMM.dll",
        "WinRT.Runtime.dll", "Microsoft.Windows.SDK.NET.dll", "System.Numerics.Tensors.dll",
    ];

    /// <summary>
    /// Deletes <see cref="FrameworkDependentFiles"/> from a single-file install. Does nothing for a framework-dependent
    /// agent (a source install by install.ps1 / install.sh needs them), so either kind can replace the other.
    /// </summary>
    internal static void RemoveFrameworkDependentLeftovers(string dir, bool singleFile)
    {
        if (!singleFile || !Directory.Exists(dir)) return;
        foreach (var name in FrameworkDependentFiles)
            try { File.Delete(Path.Combine(dir, name)); } catch { } // missing files are fine; File.Delete ignores them
    }

    private static bool Newer(string candidate, string current) =>
        Version.TryParse(candidate, out var a) && Version.TryParse(current.Split('-')[0], out var b) && a > b;

    internal sealed record ChangelogRelease(string Version, string? Date, string? Url, string Notes);
    /// <param name="More">True when older sections were left out by the cap of <see cref="MaxSections"/>.</param>
    /// <param name="ReleasesUrl">The repo's releases page, for those; null for a repo that is not a plain owner/name.</param>
    internal sealed record Changelog(string From, string Latest, ChangelogRelease[] Releases, bool More = false, string? ReleasesUrl = null);
    private sealed record ChangelogCache(string Key, Changelog Value);
    private volatile ChangelogCache? _changelog;

    /// <summary>The longest notes kept for one version, in chars.</summary>
    internal const int MaxNotes = 64 * 1024;

    /// <summary>The most sections the dialog shows; older ones are on the releases page.</summary>
    internal const int MaxSections = 30;

    /// <summary>The largest CHANGELOG.md read, in bytes (it was 208 KB at 0.10.8).</summary>
    internal const long MaxChangelogBytes = 4L * 1024 * 1024;

    /// <summary>GitHub's media type for a file's own bytes from the contents API.</summary>
    internal const string RawMediaType = "application/vnd.github.raw";

    /// <summary>The older of the agent and the phone app (null when unknown), so the notes cover both.</summary>
    internal static string ChangelogFrom(string agent, string? app) =>
        app is not null && Newer(agent.Split('-')[0], app) ? app : agent;

    /// <summary>
    /// Settings › Updates › See changelog: the CHANGELOG.md sections after the installed version, up to the latest
    /// release, read from the latest release's tag. Asked of GitHub only when Settings opens the dialog, and kept until
    /// the versions change. Not the release bodies: release.yml adds the same footer to each of them.
    /// </summary>
    /// <returns>Null when GitHub could not be read (the reason is logged).</returns>
    internal async Task<Changelog?> ChangelogAsync(bool includeAndroid, CancellationToken ct = default)
    {
        var repo = cfg.Get().Updates.Repo;
        var from = ChangelogFrom(AppPaths.Version, includeAndroid ? AppVersion : null);
        try
        {
            // no check yet: run it (it takes the gate itself; nothing here holds it)
            if (_latest is null) await CheckAsync(ct);
            var latest = _latest?.Version ?? throw new InvalidOperationException(_error ?? "no latest release");
            var key = $"{repo}|{from}|{latest}";
            if (_changelog is { } cached && cached.Key == key) return cached.Value;
            // the raw media type: the JSON one leaves out the content of a file over 1 MB (up to 100 MB this way)
            var text = (await ApiStringAsync(
                $"https://api.github.com/repos/{repo}/contents/CHANGELOG.md?ref={Uri.EscapeDataString("v" + latest)}", ct,
                RawMediaType, MaxChangelogBytes)).TrimStart('\uFEFF');
            var result = ChangelogBetween(text, repo, from, latest);
            log.LogInformation("changelog read from {Repo}: {Count} versions after {From} up to {Latest}", repo, result.Releases.Length, from, latest);
            _changelog = new(key, result);
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning("changelog from {Repo} could not be read: {Msg}", repo, ex.Message);
            return null;
        }
    }

    /// <summary>
    /// The CHANGELOG.md sections ("## &lt;version&gt; — &lt;date&gt;", as release.yml's section() finds them) newer than
    /// <paramref name="from"/> and not newer than <paramref name="latest"/>, newest first; when none is, only the
    /// latest one. "## Unreleased" and other headings without a version are skipped. The notes are untrusted text, cut
    /// to <see cref="MaxNotes"/>; the release link is made only from a plain owner/name repo.
    /// </summary>
    internal static Changelog ChangelogBetween(string changelog, string repo, string from, string latest)
    {
        var urlOk = System.Text.RegularExpressions.Regex.IsMatch(repo, "^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$");
        var all = new List<ChangelogRelease>();
        string? version = null, date = null;
        var lines = new List<string>();
        foreach (var raw in changelog.Split('\n').Append("## end"))
        {
            var line = raw.TrimEnd('\r');
            if (!line.StartsWith("## ", StringComparison.Ordinal)) { if (version is not null) lines.Add(line); continue; }
            if (version is not null)
            {
                var notes = string.Join("\n", lines.SkipWhile(string.IsNullOrWhiteSpace).Reverse().SkipWhile(string.IsNullOrWhiteSpace).Reverse());
                all.Add(new(version, date, urlOk ? $"https://github.com/{repo}/releases/tag/v{version}" : null, Cut(notes)));
            }
            lines.Clear();
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            version = fields.Length > 1 && Version.TryParse(fields[1], out _) ? fields[1] : null;
            var dash = line.IndexOf(" — ", StringComparison.Ordinal);
            date = dash >= 0 && line[(dash + 3)..].Trim() is { Length: > 0 } d ? d : null;
        }
        all.Sort((a, b) => Version.Parse(b.Version).CompareTo(Version.Parse(a.Version)));
        var newer = all.Where(r => Newer(r.Version, from) && !Newer(r.Version, latest)).ToArray();
        var shown = newer.Length > 0 ? newer.Take(MaxSections).ToArray() : all.Where(r => r.Version == latest).Take(1).ToArray();
        if (urlOk) shown = [.. shown.Select(r => r with { Notes = AbsoluteLinks(r.Notes, $"https://github.com/{repo}/blob/v{latest}/") })];
        return new(from, latest, shown, newer.Length > shown.Length, urlOk ? $"https://github.com/{repo}/releases" : null);

        // a link relative to the repo root ([QNAP](docs/QNAP.md), [x](#anchor)) points at the file at the tag read
        static string AbsoluteLinks(string notes, string blob) =>
            System.Text.RegularExpressions.Regex.Replace(notes, @"\]\((?![A-Za-z][A-Za-z0-9+.-]*:)(?!//)([^()\s]{1,2000})\)",
                m => "](" + blob + (m.Groups[1].Value.StartsWith('#') ? "CHANGELOG.md" + m.Groups[1].Value
                    : m.Groups[1].Value.StartsWith("./", StringComparison.Ordinal) ? m.Groups[1].Value[2..] : m.Groups[1].Value.TrimStart('/')) + ")");

        static string Cut(string s)
        {
            if (s.Length <= MaxNotes) return s;
            var end = char.IsHighSurrogate(s[MaxNotes - 1]) ? MaxNotes - 1 : MaxNotes;
            return s[..end] + "…";
        }
    }

    /// <summary>
    /// Runs adb for the updater, bounded and reaped like every other tool (<see cref="ToolProcess"/>): an install that
    /// never returns (a stuck phone or cable) would otherwise hold the update gate until the agent restarts, and a
    /// cancelled update would leave adb running. A slow phone can take a while to install, hence the generous default.
    /// Each argument is passed on its own (ArgumentList), so a path with spaces or quotes needs no quoting.
    /// </summary>
    private static async Task<string> Run(string file, string[] args, CancellationToken ct, TimeSpan? timeout = null)
    {
        var start = new ProcessStartInfo(file);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        var result = await ToolProcess.RunAsync(start, timeout ?? TimeSpan.FromMinutes(3), ct);
        return result.Output + result.Error;
    }

    internal sealed record Release(string Version, string? Url, string? Apk, string? AgentZip, string? Sums, string? AgentDmg = null);

    /// <summary>
    /// The phone app, this machine's agent zip and disk image and the checksum file of a GitHub release
    /// (PhoneBox-&lt;v&gt;.apk, PhoneBoxAgent-&lt;v&gt;-&lt;rid&gt;.zip, PhoneBox-&lt;v&gt;-&lt;rid&gt;.dmg, SHA256SUMS-&lt;v&gt;.txt, as release.yml names them).
    /// </summary>
    internal static Release SelectAssets(JsonElement release, string rid)
    {
        string? apk = null, zip = null, sums = null, dmg = null;
        foreach (var a in release.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            var url = a.GetProperty("browser_download_url").GetString();
            if (name.StartsWith("PhoneBox-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) apk = url;
            if (name.StartsWith("PhoneBoxAgent-", StringComparison.OrdinalIgnoreCase) && name.EndsWith($"-{rid}.zip", StringComparison.OrdinalIgnoreCase)) zip = url;
            if (name.StartsWith("PhoneBox-", StringComparison.OrdinalIgnoreCase) && name.EndsWith($"-{rid}.dmg", StringComparison.OrdinalIgnoreCase)) dmg = url;
            if (name.StartsWith("SHA256SUMS-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) sums = url;
        }
        var tag = release.GetProperty("tag_name").GetString() ?? "";
        return new Release(tag.TrimStart('v', 'V'), release.GetProperty("html_url").GetString(), apk, zip, sums, dmg);
    }

    /// <summary>
    /// The phones to update: all connected ones, or, when the app the phones report is already current, only those whose
    /// update failed before (AppVersion comes from whichever phone spoke last, so it cannot speak for the others).
    /// </summary>
    /// <summary>
    /// "adb install", and once more with --no-streaming when the streamed install failed on its way to the phone. A
    /// phone whose kernel cannot splice() the streamed APK (a new Android on an old kernel) answers "failed to write;
    /// splice failed: EINVAL" every time, but installs a pushed APK (#353). A refusal by the package manager
    /// (INSTALL_FAILED_..., INSTALL_PARSE_FAILED_...) is not a transfer problem and is not tried again.
    /// </summary>
    /// <param name="user">
    /// The Android user to install for. Without --user, "pm install" installs for every user on the phone, Samsung's
    /// Dual Messenger and Secure Folder included (#960).
    /// </param>
    private async Task<string> InstallAsync(string adbExe, string serial, string apk, bool replace, int user, CancellationToken ct)
    {
        string[] args = replace ? ["-s", serial, "install", "-r", "--user", user.ToString(System.Globalization.CultureInfo.InvariantCulture)]
            : ["-s", serial, "install", "--user", user.ToString(System.Globalization.CultureInfo.InvariantCulture)];
        using var installing = adb.Installing(); // the USB loop doesn't restart the adb server meanwhile (it would end this)
        var output = await Run(adbExe, [.. args, apk], ct);
        if (!RetryWithoutStreaming(output)) return output;
        log.LogInformation("{Serial}: the streamed install failed ({Why}); trying again without streaming", serial,
            output.Trim().Split('\n').LastOrDefault());
        return await Run(adbExe, [.. args, "--no-streaming", apk], ct);
    }

    /// <summary>"dumpsys package" for the app; empty when the phone does not answer (the install then goes ahead).</summary>
    private static async Task<string> InstalledDumpAsync(string adbExe, string serial, CancellationToken ct)
    {
        try { return await Run(adbExe, ["-s", serial, "shell", "dumpsys", "package", "net.oxog.phonebox.deskpanel"], ct, TimeSpan.FromSeconds(20)); }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { return ""; }
    }

    /// <summary>
    /// The Android user on the phone's screen ("am get-current-user", Android 7 and later), 0 where that command does
    /// not exist (Android 5 and 6, which answer with their usage text), and null when adb gave no answer.
    /// </summary>
    private static async Task<int?> ForegroundUserAsync(string adbExe, string serial, CancellationToken ct)
    {
        try { return ForegroundUser(await Run(adbExe, ["-s", serial, "shell", "am", "get-current-user"], ct, TimeSpan.FromSeconds(10))); }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { return null; }
    }

    /// <summary>The user id "am get-current-user" printed; 0 for an Android that has no such command; null for no answer.</summary>
    internal static int? ForegroundUser(string output)
    {
        // a line that is only the id: adb's own lines ("* daemon started successfully") can come with it
        foreach (var raw in output.Split('\n'))
        {
            var t = raw.Trim();
            if (t.Length is > 0 and <= 9 && t.All(char.IsAsciiDigit)) return int.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
        }
        // Android 5 and 6 have no such command and say so with am's usage: one user, 0
        if (output.Contains("Unknown command", StringComparison.Ordinal) || output.Contains("usage: am", StringComparison.Ordinal)) return 0;
        return null; // nothing, adb's own error, or anything else: no answer, so nothing is done on a guess
    }

    /// <summary>
    /// Whether the app is installed for this Android user: <see cref="AppInstalledOn"/>, narrowed by the per-user lines
    /// of "dumpsys package" ("User 95: ... installed=true"). Output without such lines (an older Android) counts the app
    /// as installed for every user; with them, a user without a line doesn't have it.
    /// </summary>
    internal static bool? AppInstalledFor(string dumpsys, int user)
    {
        if (AppInstalledOn(dumpsys) is not true) return AppInstalledOn(dumpsys);
        var lines = System.Text.RegularExpressions.Regex.Matches(dumpsys, @"(?m)^\s*User (\d+):.*?\binstalled=(true|false)");
        if (lines.Count == 0) return true;
        return lines.Any(m => m.Groups[1].Value == user.ToString(System.Globalization.CultureInfo.InvariantCulture) && m.Groups[2].Value == "true");
    }

    internal static bool RetryWithoutStreaming(string output) =>
        !output.Contains("Success", StringComparison.Ordinal) && !InstallRefused(output);

    /// <summary>The phone's package manager refused the app (INSTALL_FAILED_..., INSTALL_PARSE_FAILED_...): not a transfer problem.</summary>
    internal static bool InstallRefused(string output) =>
        output.Contains("INSTALL_FAILED_", StringComparison.Ordinal) || output.Contains("INSTALL_PARSE_FAILED_", StringComparison.Ordinal);

    /// <summary>
    /// What to do about a refusal that a setting on the phone causes, for the log and the settings page; null for the
    /// others. Xiaomi's MIUI and HyperOS refuse installs over adb with INSTALL_FAILED_USER_RESTRICTED while Install via
    /// USB is off.
    /// </summary>
    internal static string? InstallHint(string output) =>
        output.Contains("INSTALL_FAILED_USER_RESTRICTED", StringComparison.Ordinal)
            ? "The phone blocks installs over USB: turn on Developer options › Install via USB on it (MIUI, HyperOS), then press "
              + "Update now and allow the install if the phone asks, or update the app on the phone by hand"
            : null;

    /// <summary>
    /// Whether "dumpsys package" output shows the app installed: true with a version in it, false only when the phone
    /// says it has no such package, and null for anything else (no answer, or an adb error such as "device offline"),
    /// which leaves the phone pending rather than counting it as a phone without the app.
    /// </summary>
    internal static bool? AppInstalledOn(string dumpsys) =>
        System.Text.RegularExpressions.Regex.IsMatch(dumpsys, @"versionName=\S") ? true
        : dumpsys.Contains("Unable to find package", StringComparison.Ordinal) ? false
        : null;

    /// <summary>The app's version in "dumpsys package" output is the latest release or newer.</summary>
    internal static bool AppCurrentOn(string dumpsys, string latest) =>
        // the whole versionName field, and only a version that compares: 0.9.25+local or 0.9.26_local installs as before
        System.Text.RegularExpressions.Regex.Match(dumpsys, @"versionName=(\S+)") is { Success: true } m
        && Version.TryParse(latest, out var l) && Version.TryParse(m.Groups[1].Value.Split('-')[0], out var i) && i >= l;

    internal static string[] PhoneTargets(string[] connected, bool appCurrent, string[] retry) =>
        appCurrent ? connected.Where(retry.Contains).ToArray() : connected;

    /// <summary>The phones still waiting for the update: earlier failures not tried now, plus the ones that failed now.</summary>
    internal static string[] NextPhoneRetry(string[] retry, string[] attempted, string[] failed) =>
        retry.Except(attempted).Union(failed).ToArray();

    /// <summary>A phone's failed app installs in a row for one release, when the loop may try it again, and why the last one failed.</summary>
    internal sealed record PhoneFailure(string Version, int Count, DateTime Next, string Why);

    /// <summary>
    /// The once-a-minute loop's wait after a phone's first, second, ... failed install in a row; the last one repeats. A
    /// phone unplugged in the middle of an install is tried again a minute later; one that keeps failing every 6 hours.
    /// </summary>
    internal static readonly TimeSpan[] PhoneRetryWaits =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1), TimeSpan.FromHours(6)];

    /// <summary>
    /// The phone's record after another failed install. A refusal by the package manager (<see cref="InstallRefused"/>)
    /// waits the longest at once: trying again changes nothing until someone changes the phone. Failures for an earlier
    /// release do not count.
    /// </summary>
    internal static PhoneFailure NextPhoneFailure(PhoneFailure? last, string version, string why, bool refused, DateTime now)
    {
        var count = last is { } l && l.Version == version ? l.Count + 1 : 1;
        var wait = refused ? PhoneRetryWaits[^1] : PhoneRetryWaits[Math.Min(count, PhoneRetryWaits.Length) - 1];
        return new PhoneFailure(version, count, now + wait, why);
    }

    /// <summary>Whether the once-a-minute loop leaves the phone alone for now. Update now never waits; a new release starts afresh.</summary>
    internal static bool PhoneWaits(PhoneFailure? last, string version, bool automatic, DateTime now) =>
        automatic && last is { } l && l.Version == version && now < l.Next;

    /// <summary>The asset's file name: the last segment of its download link.</summary>
    internal static string AssetName(string url) => Uri.UnescapeDataString(new Uri(url).Segments[^1]);

    /// <summary>
    /// The SHA-256 that a "sha256sum" listing gives for a file ("&lt;hex&gt;  name" or "&lt;hex&gt; *name"), lower case,
    /// or null when the file is not listed or the text is not such a listing (an error page saved instead).
    /// </summary>
    internal static string? ExpectedSha256(string sums, string fileName)
    {
        foreach (var raw in sums.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length < 66 || line[64] != ' ') continue;
            var hex = line[..64];
            if (!hex.All(char.IsAsciiHexDigit)) continue;
            var name = line[65..].TrimStart('*', ' ');
            if (name == fileName) return hex.ToLowerInvariant();
        }
        return null;
    }

    /// <summary>True when the cached APK exists on disk and still matches its SHA-256; treats a transient sharing violation during replacement as not ready.</summary>
    private static bool IsReadyPhoneApk(PhoneApk ready)
    {
        try { return File.Exists(ready.Path) && HashMatches(ready.Path, ready.Sha256); }
        catch (IOException) { return false; }
    }

    /// <summary>True when the file's SHA-256 is the expected one (hex, any case).</summary>
    internal static bool HashMatches(string file, string expectedHex)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(stream)) == expectedHex.ToLowerInvariant();
    }

    /// <summary>
    /// Downloads a release asset and checks it against the release's SHA256SUMS. A copy that does not match (a damaged
    /// download, or an old partial file kept in the updates folder) is deleted and fetched once more, then refused. A
    /// release without a checksum file (none so far) is installed as before, with a warning.
    /// </summary>
    /// <param name="requireSums">Refuse an asset of a release without a checksum file instead of installing it unchecked (an app update replaces a signed app, so it never goes unchecked).</param>
    private async Task<string> VerifiedDownloadAsync(string url, string localName, CancellationToken ct, bool requireSums = false)
    {
        var release = _latest!;
        if (release.Sums is null && requireSums)
            throw new InvalidOperationException($"release {release.Version} has no SHA256SUMS file, so {localName} cannot be checked and the update was not installed");
        if (release.Sums is null)
        {
            log.LogWarning("release {Version} has no SHA256SUMS file; {Name} is installed without a checksum check", release.Version, localName);
            return await DownloadAsync(url, localName, ct);
        }
        var asset = AssetName(url);
        var sumsName = AssetName(release.Sums);
        string? expected = null;
        for (var attempt = 0; attempt < 2 && expected is null; attempt++)
        {
            var sumsPath = await DownloadAsync(release.Sums, sumsName, ct);
            expected = ExpectedSha256(await File.ReadAllTextAsync(sumsPath, ct), asset);
            if (expected is null) File.Delete(sumsPath); // not a listing, or an older copy: fetch it again
        }
        if (expected is null) throw new InvalidOperationException($"{asset} is not listed in {sumsName}; the update was not installed");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var path = await DownloadAsync(url, localName, ct);
            if (HashMatches(path, expected)) return path;
            File.Delete(path); // never reuse a copy that does not match
            log.LogWarning("{Name} does not match the release checksum; downloading it again", asset);
        }
        throw new InvalidOperationException($"{asset} does not match the release checksum; the update was not installed");
    }
}

/// <summary>Set before stopping the host to make Program start a fresh instance afterwards.</summary>
public static class AppRestart
{
    public static volatile bool Requested;

    /// <summary>
    /// Where to start the new instance, when it has to be read before the running one moves (an app update renames its
    /// bundle); null means <see cref="Environment.ProcessPath"/> as usual.
    /// </summary>
    public static volatile string? Executable;

    /// <summary>Exit code for a restart under a service manager: not 0, so launchd and systemd start the agent again.</summary>
    public const int ServiceRestartCode = 75;

    /// <summary>
    /// True when launchd (the setup.sh login item, label net.oxog.phonebox.agent) or systemd started the agent. A copy
    /// started by the agent itself doesn't survive there: launchd ends the job's whole process group when the agent
    /// exits, and a clean exit counts as "stopped" (KeepAlive SuccessfulExit=false, Restart=on-failure), so the agent
    /// stayed down after Restart or a self-update (#182). It exits with <see cref="ServiceRestartCode"/> instead.
    /// </summary>
    /// <remarks>
    /// INVOCATION_ID alone isn't proof: every process of a unit inherits it, a shell or terminal started from one too.
    /// The agent counts as the service only when systemd started it itself: SYSTEMD_EXEC_PID (systemd 248+) is its own
    /// pid, or on an older systemd its parent process is systemd.
    /// </remarks>
    internal static bool ServiceManaged(Func<string, string?> env, int pid, Func<string?> parentName) =>
        env("XPC_SERVICE_NAME") == "net.oxog.phonebox.agent"
        || (!string.IsNullOrEmpty(env("INVOCATION_ID")) && (env("SYSTEMD_EXEC_PID") is { Length: > 0 } exec
            ? exec == pid.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : parentName() == "systemd"));

    /// <summary>Linux: the parent process's name from /proc; null elsewhere or when it can't be read.</summary>
    internal static string? ParentName()
    {
        if (!OperatingSystem.IsLinux()) return null;
        try
        {
            // /proc/self/stat: "pid (comm) state ppid ..."; comm may hold spaces and parentheses, so read after the last ')'
            var stat = File.ReadAllText("/proc/self/stat");
            var fields = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
            return File.ReadAllText($"/proc/{int.Parse(fields[1], System.Globalization.CultureInfo.InvariantCulture)}/comm").Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or IndexOutOfRangeException or ArgumentOutOfRangeException) { return null; }
    }

    internal static ProcessStartInfo StartInfo(string executable, string[] args)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
        if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
            // only a framework-dependent agent runs under dotnet; Assembly.Location is empty in a single-file app
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, typeof(AppRestart).Assembly.GetName().Name + ".dll"));
        foreach (var arg in args.Where(a => a != "--restart")) start.ArgumentList.Add(arg);
        start.ArgumentList.Add("--restart");
        return start;
    }
}
