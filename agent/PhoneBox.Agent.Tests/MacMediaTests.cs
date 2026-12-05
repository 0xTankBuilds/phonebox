using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public sealed class MacMediaTests
{
    [Theory]
    [InlineData(new string[0], false)]                 // neither runs: no osascript at all
    [InlineData(new[] { "Music" }, true)]
    [InlineData(new[] { "Spotify" }, true)]
    [InlineData(new[] { "Safari", "Mail" }, false)]
    public void TheAppleScriptFallbackRunsOnlyWhileSpotifyOrMusicRuns(string[] running, bool expected) =>
        Assert.Equal(expected, MediaMonitor.FallbackAppRunning(running.Contains));

    [Fact]
    public void SystemMetadataAdvancesFromTheReportedPositionAndStopsWhenPaused()
    {
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance);
        const string json = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"test.player","kMRMediaRemoteNowPlayingInfoDuration":120,"kMRMediaRemoteNowPlayingInfoElapsedTime":10,"kMRMediaRemoteNowPlayingInfoPlaybackRate":1}""";
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(10000, monitor.ReadMacSystemMedia(json, now).Item1!.PosMs);
        Assert.Equal(12000, monitor.ReadMacSystemMedia(json, now.AddSeconds(2)).Item1!.PosMs);
        var paused = monitor.ReadMacSystemMedia(json.Replace("PlaybackRate\":1", "PlaybackRate\":0"), now.AddSeconds(4)).Item1!;
        Assert.False(paused.Playing);
        Assert.Equal(12000, paused.PosMs);
    }

    [Fact]
    public void SystemMetadataWithoutTimestampScalesElapsedTimeByPlaybackRate()
    {
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance);
        const string fastJson = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"test.player","kMRMediaRemoteNowPlayingInfoDuration":120,"kMRMediaRemoteNowPlayingInfoElapsedTime":10,"kMRMediaRemoteNowPlayingInfoPlaybackRate":2}""";
        const string slowJson = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"test.player","kMRMediaRemoteNowPlayingInfoDuration":120,"kMRMediaRemoteNowPlayingInfoElapsedTime":10,"kMRMediaRemoteNowPlayingInfoPlaybackRate":0.5}""";
        var t0 = DateTimeOffset.UtcNow;
        var initial = monitor.ReadMacSystemMedia(fastJson, t0).Item1!;
        Assert.Equal(10000, initial.PosMs);
        Assert.Equal(2.0, initial.PlaybackRate);
        var fast = monitor.ReadMacSystemMedia(fastJson, t0.AddSeconds(2)).Item1!;
        Assert.Equal(14000, fast.PosMs);
        Assert.Equal(2.0, fast.PlaybackRate);
        var slow = monitor.ReadMacSystemMedia(slowJson, t0.AddSeconds(4)).Item1!;
        Assert.Equal(15000, slow.PosMs);
        Assert.Equal(0.5, slow.PlaybackRate);
        var paused = monitor.ReadMacSystemMedia(fastJson.Replace("PlaybackRate\":2", "PlaybackRate\":0"), t0.AddSeconds(6)).Item1!;
        Assert.False(paused.Playing);
        Assert.Equal(15000, paused.PosMs);
        Assert.Equal(1.0, paused.PlaybackRate);
    }

    private const string StampedTemplate = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"test.player","kMRMediaRemoteNowPlayingInfoDuration":600,"kMRMediaRemoteNowPlayingInfoElapsedTime":__ELAPSED__,"kMRMediaRemoteNowPlayingInfoPlaybackRate":__RATE__,"kMRMediaRemoteNowPlayingInfoTimestamp":__STAMP__}""";

    private static string Stamped(double elapsed, double rate, string stamp) =>
        StampedTemplate.Replace("__ELAPSED__", elapsed.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("__RATE__", rate.ToString(System.Globalization.CultureInfo.InvariantCulture)).Replace("__STAMP__", stamp);

    [Fact]
    public void PositionIsExtrapolatedFromWhenTheSourcePublishedIt()
    {
        // a browser published 0:00 when playback began and never refreshed it: the phone must show 0:15, not 0:00
        var now = DateTimeOffset.UtcNow;
        var published = now.AddSeconds(-15);
        var iso = "\"" + published.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") + "\"";
        var epoch = (published.ToUnixTimeMilliseconds() / 1000.0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var stamp in new[] { iso, epoch })
        {
            var pos = new MediaMonitor(NullLogger<MediaMonitor>.Instance).ReadMacSystemMedia(Stamped(0, 1, stamp), now).Item1!.PosMs;
            Assert.InRange(pos, 14000, 16000); // the ISO form is whole seconds
        }
        var fast = new MediaMonitor(NullLogger<MediaMonitor>.Instance).ReadMacSystemMedia(Stamped(10, 1.5, epoch), now).Item1!;
        Assert.InRange(fast.PosMs, 32000, 33000);
        Assert.Equal(1.5, fast.PlaybackRate);
    }

    [Fact]
    public void ThePublishedPositionIsKeptWhilePausedOrWhenTheTimestampCannotBeTrusted()
    {
        var now = DateTimeOffset.UtcNow;
        var old = "\"" + now.AddSeconds(-15).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") + "\"";
        Assert.Equal(7000, new MediaMonitor(NullLogger<MediaMonitor>.Instance).ReadMacSystemMedia(Stamped(7, 0, old), now).Item1!.PosMs);
        // a timestamp in the future, or one that is not a date at all, is ignored (the position then advances from the sample)
        var future = "\"" + now.AddMinutes(10).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") + "\"";
        Assert.Equal(7000, new MediaMonitor(NullLogger<MediaMonitor>.Instance).ReadMacSystemMedia(Stamped(7, 1, future), now).Item1!.PosMs);
        Assert.Equal(7000, new MediaMonitor(NullLogger<MediaMonitor>.Instance).ReadMacSystemMedia(Stamped(7, 1, "\"soon\""), now).Item1!.PosMs);
        Assert.Equal(7000, new MediaMonitor(NullLogger<MediaMonitor>.Instance).ReadMacSystemMedia(Stamped(7, 1, "12"), now).Item1!.PosMs);
    }

    [Fact]
    public void ASampleReportsItsAgeToThePhoneWithoutExposingTheClockReading()
    {
        var fresh = new MediaSnapshot("App", "T", "A", "", true, 5000, 60000, 0, true);
        Assert.Equal(0, fresh.AgeMs); // radio and other undated snapshots
        var aged = fresh with { SampledAt = System.Diagnostics.Stopwatch.GetTimestamp() - System.Diagnostics.Stopwatch.Frequency * 3 / 2 };
        Assert.InRange(aged.AgeMs, 1500, 1700);
        var json = System.Text.Json.JsonSerializer.Serialize(aged, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Contains("\"ageMs\":", json);
        Assert.DoesNotContain("sampledAt", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SpotifyAndMusicAnchorOnThePlayersOwnPositionWhenMacOsReportsNone()
    {
        // macOS 26: Spotify reports ElapsedTime 0 for the whole track and no Timestamp, so counting from the first sample
        // would show 0:00 while it is really at 0:15. The player knows; ask it now and then and count in between.
        var asked = new List<string>();
        long answer = 15_000;
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = bundle => { asked.Add(bundle); return answer; } };
        const string json = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"com.spotify.client","kMRMediaRemoteNowPlayingInfoDuration":200,"kMRMediaRemoteNowPlayingInfoElapsedTime":0,"kMRMediaRemoteNowPlayingInfoPlaybackRate":1}""";
        var t0 = DateTimeOffset.UtcNow;
        Assert.Equal(15_000, monitor.ReadMacSystemMedia(json, t0).Item1!.PosMs);
        Assert.Equal(17_000, monitor.ReadMacSystemMedia(json, t0.AddSeconds(2)).Item1!.PosMs); // counted, not asked again
        Assert.Single(asked);
        answer = 31_000; // a seek, noticed at the next check
        Assert.Equal(31_000, monitor.ReadMacSystemMedia(json, t0.AddSeconds(5)).Item1!.PosMs);
        Assert.Equal(2, asked.Count);
        // pausing is noticed at once and the position holds
        var paused = monitor.ReadMacSystemMedia(json.Replace("PlaybackRate\":1", "PlaybackRate\":0"), t0.AddSeconds(6)).Item1!;
        Assert.False(paused.Playing);
        Assert.Equal(31_000, paused.PosMs);
        Assert.Equal(3, asked.Count);
    }

    [Fact]
    public void AfterASeekThePlayerIsAskedAgainAtOnceNotAtTheNextCheck()
    {
        long answer = 20_000;
        var asked = 0;
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => { asked++; return answer; } };
        const string json = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"com.spotify.client","kMRMediaRemoteNowPlayingInfoDuration":300,"kMRMediaRemoteNowPlayingInfoElapsedTime":0,"kMRMediaRemoteNowPlayingInfoPlaybackRate":1}""";
        var t0 = DateTimeOffset.UtcNow;
        Assert.Equal(20_000, monitor.ReadMacSystemMedia(json, t0).Item1!.PosMs);
        Assert.Equal(21_000, monitor.ReadMacSystemMedia(json, t0.AddSeconds(1)).Item1!.PosMs);
        Assert.Equal(1, asked);

        answer = 150_000; // the phone seeked to 2:30
        monitor.ForgetPlayerPosition();
        Assert.Equal(150_000, monitor.ReadMacSystemMedia(json, t0.AddSeconds(2)).Item1!.PosMs); // not 22 s for the next 5 s
        Assert.Equal(2, asked);
    }

    [Fact]
    public void ATrackThatComesBackAfterAGapIsAskedAboutAgainAtOnce()
    {
        // the now-playing info can go empty for a moment; when the same track returns its position starts over from the raw
        // ElapsedTime (0 for Spotify), and the player must be asked then, not at the next five-second check
        long answer = 40_000;
        var asked = 0;
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => { asked++; return answer; } };
        const string json = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"com.spotify.client","kMRMediaRemoteNowPlayingInfoDuration":300,"kMRMediaRemoteNowPlayingInfoElapsedTime":0,"kMRMediaRemoteNowPlayingInfoPlaybackRate":1}""";
        var t0 = DateTimeOffset.UtcNow;
        Assert.Equal(40_000, monitor.ReadMacSystemMedia(json, t0).Item1!.PosMs);
        Assert.Null(monitor.ReadMacSystemMedia("{}", t0.AddSeconds(1)).Item1); // nothing playing for a moment

        answer = 44_000;
        Assert.Equal(44_000, monitor.ReadMacSystemMedia(json, t0.AddSeconds(2)).Item1!.PosMs); // not 0
        Assert.Equal(2, asked);
    }

    [Fact]
    public void ThePositionIsDatedWhenItIsComputedNotAfterTheArtworkIsDecoded()
    {
        // the artwork of a TIFF is converted with sips (seconds, at worst) after the position is known; the sample's age
        // is counted from the position, so the clock reading is taken there
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => null };
        const string json = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"test.player","kMRMediaRemoteNowPlayingInfoDuration":120,"kMRMediaRemoteNowPlayingInfoElapsedTime":10,"kMRMediaRemoteNowPlayingInfoPlaybackRate":1}""";
        var before = System.Diagnostics.Stopwatch.GetTimestamp();
        monitor.ReadMacSystemMedia(json);
        var after = System.Diagnostics.Stopwatch.GetTimestamp();
        Assert.InRange(monitor.LastSampleTicks, before, after);
    }

    [Fact]
    public void WhenThePlayerCannotBeAskedThePositionStillAdvancesAndOtherPlayersAreNeverAsked()
    {
        var asked = 0;
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => { asked++; return null; } };
        const string json = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"com.spotify.client","kMRMediaRemoteNowPlayingInfoDuration":200,"kMRMediaRemoteNowPlayingInfoElapsedTime":4,"kMRMediaRemoteNowPlayingInfoPlaybackRate":1}""";
        var t0 = DateTimeOffset.UtcNow;
        Assert.Equal(4000, monitor.ReadMacSystemMedia(json, t0).Item1!.PosMs);
        Assert.Equal(7000, monitor.ReadMacSystemMedia(json, t0.AddSeconds(3)).Item1!.PosMs);
        Assert.Equal(1, asked); // a refusal is not retried every second

        var other = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => { asked++; return 99_000; } };
        Assert.Equal(4000, other.ReadMacSystemMedia(json.Replace("com.spotify.client", "com.google.Chrome"), t0).Item1!.PosMs);
        Assert.Equal(1, asked);
    }

    [Fact]
    public void ExtrapolatedPositionNeverPassesTheDuration()
    {
        var now = DateTimeOffset.UtcNow;
        var iso = "\"" + now.AddMinutes(-30).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") + "\"";
        Assert.Equal(600000, new MediaMonitor(NullLogger<MediaMonitor>.Instance).ReadMacSystemMedia(Stamped(5, 1, iso), now).Item1!.PosMs);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"kMRMediaRemoteNowPlayingInfoTitle\":42}")]
    [InlineData("not json")]
    public void MissingOrMalformedMetadataIsUnavailable(string json) =>
        Assert.Null(new MediaMonitor(NullLogger<MediaMonitor>.Instance).ReadMacSystemMedia(json).Item1);

    [Theory]
    [InlineData("com.spotify.client", "Spotify")]
    [InlineData("com.github.th-ch.youtube-music", "YouTube Music")]
    [InlineData("com.google.Chrome.app.cinhimbnkkaeohfgghhklpknlkffjgod", "YouTube Music")]
    [InlineData("com.google.Chrome.app.agimnkijcaahngcdmfeangaknmldooml", "Chrome")]
    [InlineData("org.example.player", "player")]
    public void KnownPlayersAreNamedAfterTheirBundle(string bundle, string expected)
    {
        var json = $$"""{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"{{bundle}}","kMRMediaRemoteNowPlayingInfoPlaybackRate":1}""";
        Assert.Equal(expected, new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => null }.ReadMacSystemMedia(json).Item1!.App);
    }

    [Fact]
    public void DelayedMacArtworkRefreshUpdatesArtIdAndClearsWhenMissing()
    {
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance);
        var pngOne = Convert.ToBase64String([0x89, 0x50, 0x4e, 0x47, 1, 2, 3, 4]);
        var pngTwo = Convert.ToBase64String([0x89, 0x50, 0x4e, 0x47, 5, 6, 7, 8]);
        const string template = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"test.player","kMRMediaRemoteNowPlayingInfoDuration":120,"kMRMediaRemoteNowPlayingInfoElapsedTime":10,"kMRMediaRemoteNowPlayingInfoPlaybackRate":1__ART__}""";

        var withoutArt = monitor.ReadMacSystemMedia(template.Replace("__ART__", "")).Item1!;
        Assert.Equal(0, withoutArt.ArtId);
        Assert.Null(monitor.Art);

        var firstArt = monitor.ReadMacSystemMedia(template.Replace("__ART__", $$""" ,"kMRMediaRemoteNowPlayingInfoArtworkData":"{{pngOne}}" """)).Item1!;
        Assert.Equal(1, firstArt.ArtId);
        Assert.Equal("image/png", monitor.Art?.Mime);

        var replacedArt = monitor.ReadMacSystemMedia(template.Replace("__ART__", $$""" ,"kMRMediaRemoteNowPlayingInfoArtworkData":"{{pngTwo}}" """)).Item1!;
        Assert.Equal(2, replacedArt.ArtId);

        var failedDecode = monitor.ReadMacSystemMedia(template.Replace("__ART__", $$""" ,"kMRMediaRemoteNowPlayingInfoArtworkData":"not-valid-base64!!!" """)).Item1!;
        Assert.Equal(0, failedDecode.ArtId);
        Assert.Null(monitor.Art);

        var recoveredArt = monitor.ReadMacSystemMedia(template.Replace("__ART__", $$""" ,"kMRMediaRemoteNowPlayingInfoArtworkData":"{{pngTwo}}" """)).Item1!;
        Assert.Equal(3, recoveredArt.ArtId);

        var clearedArt = monitor.ReadMacSystemMedia(template.Replace("__ART__", "")).Item1!;
        Assert.Equal(0, clearedArt.ArtId);
        Assert.Null(monitor.Art);
    }

    // Chromium-based browsers on Linux hand MPRIS a temp file whose six random characters look like an extension (#1216)
    [Theory]
    [InlineData(".org.chromium.Chromium.Wa6XAo", true)]
    [InlineData(".com.google.Chrome.x9Q2bZ", true)]
    [InlineData("..com.vivaldi.Vivaldi.FC2g9A", true)]
    [InlineData(".com.vivaldi.Vivaldi.FC2g9A", false)]
    [InlineData("..com.vivaldi.Vivaldi.FC2g9", false)]
    [InlineData("..com.vivaldi.Vivaldi.FC2-9A", false)]
    [InlineData("..com.vivaldi.Vivaldi.private", false)]
    [InlineData("com.vivaldi.Vivaldi.FC2g9A", false)]
    public void ChromiumTempArtNames(string name, bool allowed) => Assert.Equal(allowed, MediaMonitor.IsChromiumTempName(name));

    // #1230: Audacious's extensionless art file, only in its own cache folder
    [Fact]
    public void AudaciousTempArtIsNotFollowedThroughALink()
    {
        var cache = Directory.CreateTempSubdirectory("pb-aud-").FullName;
        try
        {
            var outside = Path.Combine(Path.GetTempPath(), "pb-outside-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(outside, [0x89, 0x50, 0x4e, 0x47]);
            var link = Path.Combine(cache, "temp-AB12CD");
            try { File.CreateSymbolicLink(link, outside); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { File.Delete(outside); return; } // no link rights here
            Assert.False(MediaMonitor.IsAudaciousTemp(link, cache));
            var plain = Path.Combine(cache, "temp-EF34GH");
            File.WriteAllBytes(plain, [0x89, 0x50, 0x4e, 0x47]);
            Assert.True(MediaMonitor.IsAudaciousTemp(plain, cache));
            File.Delete(outside);
        }
        finally { Directory.Delete(cache, recursive: true); }
    }

    [Theory]
    [InlineData("temp-GKGPZ3", "", true)]
    [InlineData("temp-GKGPZ", "", false)]
    [InlineData("temp-GKGP-3", "", false)]
    [InlineData("temp-GKGPZ3", "elsewhere", false)]
    [InlineData("temp-GKGPZ3", "nested", false)]
    [InlineData("other-GKGPZ3", "", false)]
    public void AudaciousTempArtOnlyInItsCacheFolder(string name, string where, bool allowed)
    {
        var cache = Path.Combine(Path.GetTempPath(), "pb-cache", "audacious");
        var dir = where switch { "elsewhere" => Path.Combine(Path.GetTempPath(), "pb-cache", "other"), "nested" => Path.Combine(cache, "sub"), _ => cache };
        Assert.Equal(allowed, MediaMonitor.IsAudaciousTemp(Path.Combine(dir, name), cache));
        // a path that walks out of the folder and back in still counts as that folder only when it ends there
        Assert.False(MediaMonitor.IsAudaciousTemp(Path.Combine(cache, "..", "other", name), cache));
        Assert.False(MediaMonitor.IsAudaciousTemp(Path.Combine(cache, name), null));
    }

    [Fact]
    public async Task LoadArtRejectsNonImagesAndLoopbackAndSystemMediaHonorsSmallSeeks()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pb-media-art-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        using var loopback = new TcpListener(IPAddress.Loopback, 0);
        loopback.Start();
        var port = ((IPEndPoint)loopback.LocalEndpoint).Port;

        try
        {
            var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => null }; // not the Spotify that may be playing here
            var loadArt = typeof(MediaMonitor).GetMethod("LoadArt", BindingFlags.Instance | BindingFlags.NonPublic)!;
            async Task<AlbumArt?> InvokeLoadArt(string url) => await (Task<AlbumArt?>)loadArt.Invoke(monitor, [url])!;

            var validPng = Path.Combine(dir, "cover.png");
            File.WriteAllBytes(validPng, [0x89, 0x50, 0x4e, 0x47, 1, 2, 3, 4]);
            var loaded = await InvokeLoadArt(new Uri(validPng).AbsoluteUri);
            Assert.NotNull(loaded);
            Assert.Equal("image/png", loaded.Mime);

            // Chromium / Brave on Linux write the art to a temp file whose random suffix looks like an extension
            var chromiumPng = Path.Combine(dir, ".org.chromium.Chromium.Wa6XAo");
            File.WriteAllBytes(chromiumPng, [0x89, 0x50, 0x4e, 0x47, 1, 2, 3, 4]);
            var loadedChromium = await InvokeLoadArt(new Uri(chromiumPng).AbsoluteUri);
            Assert.NotNull(loadedChromium);
            Assert.Equal("image/png", loadedChromium.Mime);

            var chromePng = Path.Combine(dir, ".com.google.Chrome.x9Q2bZ");
            File.WriteAllBytes(chromePng, [0x89, 0x50, 0x4e, 0x47, 1, 2, 3, 4]);
            Assert.Equal("image/png", (await InvokeLoadArt(new Uri(chromePng).AbsoluteUri))?.Mime);

            // only the temp file name itself: six letters or digits after the prefix, nothing more
            foreach (var other in new[] { ".org.chromium.Chromium.private", ".org.chromium.Chromium.Wa6XA", ".org.chromium.Chromium.Wa6-Ao" })
            {
                var near = Path.Combine(dir, other);
                File.WriteAllBytes(near, [0x89, 0x50, 0x4e, 0x47, 1, 2, 3, 4]);
                Assert.Null(await InvokeLoadArt(new Uri(near).AbsoluteUri));
            }

            var chromiumText = Path.Combine(dir, ".org.chromium.Chromium.tmp123");
            File.WriteAllText(chromiumText, "plain text not an image");
            Assert.Null(await InvokeLoadArt(new Uri(chromiumText).AbsoluteUri));

            // any other name without an image extension stays refused, even with image bytes
            var extensionlessPng = Path.Combine(dir, "extensionless-png");
            File.WriteAllBytes(extensionlessPng, [0x89, 0x50, 0x4e, 0x47, 1, 2, 3, 4]);
            Assert.Null(await InvokeLoadArt(new Uri(extensionlessPng).AbsoluteUri));

            var secretJson = Path.Combine(dir, "config.json");
            File.WriteAllText(secretJson, "{\"token\":\"secret\"}");
            Assert.Null(await InvokeLoadArt(new Uri(secretJson).AbsoluteUri));

            var disguisedPng = Path.Combine(dir, "fake.png");
            File.WriteAllText(disguisedPng, "{\"not\":\"an-image\"}");
            Assert.Null(await InvokeLoadArt(new Uri(disguisedPng).AbsoluteUri));

            // nothing accepts on the listener, so a connection that got through stays queued for Pending() to see
            Assert.Null(await InvokeLoadArt($"http://127.0.0.1:{port}/art.png").WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.False(loopback.Pending());

            var t0 = DateTimeOffset.UtcNow;
            const string json10 = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"com.spotify.client","kMRMediaRemoteNowPlayingInfoDuration":120,"kMRMediaRemoteNowPlayingInfoElapsedTime":10,"kMRMediaRemoteNowPlayingInfoPlaybackRate":1}""";
            const string json102 = """{"kMRMediaRemoteNowPlayingInfoTitle":"Track","kMRMediaRemoteNowPlayingInfoClientBundleIdentifier":"com.spotify.client","kMRMediaRemoteNowPlayingInfoDuration":120,"kMRMediaRemoteNowPlayingInfoElapsedTime":10.2,"kMRMediaRemoteNowPlayingInfoPlaybackRate":1}""";
            Assert.Equal(10000, monitor.ReadMacSystemMedia(json10, t0).Item1!.PosMs);
            Assert.Equal(40000, monitor.ReadMacSystemMedia(json10, t0.AddSeconds(30)).Item1!.PosMs);
            Assert.Equal(10200, monitor.ReadMacSystemMedia(json102, t0.AddSeconds(31)).Item1!.PosMs);
            Assert.Null(monitor.ReadMacSystemMedia("", t0.AddSeconds(32)).Item1);
            Assert.Equal(10200, monitor.ReadMacSystemMedia(json102, t0.AddSeconds(52)).Item1!.PosMs);
        }
        finally
        {
            try { loopback.Stop(); } catch { }
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public async Task ArtworkDownloadDeadlineCoversAStalledBody()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var port = ((IPEndPoint)server.LocalEndpoint).Port;
        using var release = new CancellationTokenSource();
        var serving = Task.Run(async () =>
        {
            using var c = await server.AcceptTcpClientAsync();
            var stream = c.GetStream();
            if (await stream.ReadAsync(new byte[4096]) == 0) return; // the request (any part of it will do)
            // the headers and the first bytes of a PNG, then nothing more until the test ends
            await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: image/png\r\nContent-Length: 4096\r\n\r\n"));
            await stream.WriteAsync(new byte[] { 0x89, 0x50, 0x4e, 0x47 });
            try { await Task.Delay(Timeout.Infinite, release.Token); } catch (OperationCanceledException) { }
        });
        try
        {
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            var download = MediaMonitor.DownloadArt(http, $"http://127.0.0.1:{port}/art.png", TimeSpan.FromMilliseconds(300));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download.WaitAsync(TimeSpan.FromSeconds(10)));
        }
        finally
        {
            release.Cancel();
            server.Stop();
            try { await serving.WaitAsync(TimeSpan.FromSeconds(5)); } catch { }
        }
    }

    [Fact(DisplayName = "Apple Music's line, whose last field is empty, is read (#787)")]
    public void MusicLineEndingInATabIsRead()
    {
        var (snap, art) = MediaMonitor.ParseMacAppleScript("Music\tplaying\tProblem Solver\tGlocky\tNorthside\t12,5\t150\t\n");
        Assert.NotNull(snap);
        Assert.Equal("Music", snap!.App);
        Assert.Equal("Problem Solver", snap.Title);
        Assert.True(snap.Playing);
        Assert.Equal(12_500, snap.PosMs);
        Assert.Equal(150_000, snap.DurMs);
        Assert.Equal("", art);
        Assert.Null(MediaMonitor.ParseMacAppleScript("\n").Item1);
        Assert.Null(MediaMonitor.ParseMacAppleScript("Music\tplaying\tonly\n").Item1);
    }

    [Fact]
    public void AdapterJsonHonorsExplicitPlayingFalseEvenWhenPlaybackRateIsPositive()
    {
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => null };
        var t0 = DateTimeOffset.UtcNow;
        const string playingJson = """{"title":"Track","artist":"Artist","album":"Album","bundleIdentifier":"org.mozilla.firefox","duration":180,"elapsedTime":20,"playbackRate":1,"playing":true}""";
        const string pausedJson = """{"title":"Track","artist":"Artist","album":"Album","bundleIdentifier":"org.mozilla.firefox","duration":180,"elapsedTime":22,"playbackRate":1,"playing":false}""";

        var first = monitor.ReadMacSystemMedia(playingJson, t0).Item1!;
        Assert.True(first.Playing);
        Assert.Equal("Firefox", first.App);
        Assert.Equal(20_000, first.PosMs);

        var paused = monitor.ReadMacSystemMedia(pausedJson, t0.AddSeconds(2)).Item1!;
        Assert.False(paused.Playing);
        Assert.Equal(1.0, paused.PlaybackRate);
        Assert.Equal(22_000, paused.PosMs);

        var stillPaused = monitor.ReadMacSystemMedia(pausedJson, t0.AddSeconds(5)).Item1!;
        Assert.False(stillPaused.Playing);
        Assert.Equal(22_000, stillPaused.PosMs);
    }

    [Fact]
    public void AdapterJsonParsesPlayingTrueTimestampArtworkAndParentBundle()
    {
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => null };
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var published = now.AddSeconds(-10).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        var png = Convert.ToBase64String([0x89, 0x50, 0x4e, 0x47, 1, 2, 3, 4]);
        var json = $$"""{"title":"Track","artist":"Artist","album":"Album","parentApplicationBundleIdentifier":"com.spotify.client","duration":240,"elapsedTime":10,"playbackRate":1.5,"playing":true,"timestamp":"{{published}}","uniqueIdentifier":"track-42","artworkData":"{{png}}"}""";

        var snap = monitor.ReadMacSystemMedia(json, now).Item1!;
        Assert.True(snap.Playing);
        Assert.Equal("Spotify", snap.App);
        Assert.Equal(1.5, snap.PlaybackRate);
        Assert.InRange(snap.PosMs, 24_500, 25_500);
        Assert.Equal(1, snap.ArtId);
        Assert.Equal("image/png", monitor.Art?.Mime);
    }

    [Fact]
    public void ResolveMacMediaHelperResolvesOnlyCellarSymlinkTargetFromAbsolutePath()
    {
        var brewFiles = new HashSet<string>(StringComparer.Ordinal)
        {
            "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/share/nowplaying-cli/scripts/mediaremote-mini.pl",
            "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/lib/nowplaying-cli/MediaRemoteMini.dylib",
        };
        var probed = new List<string>();
        bool Exists(string path) { probed.Add(path); return brewFiles.Contains(path); }

        var brewHelper = MediaMonitor.ResolveMacMediaHelper(
            "/opt/homebrew/bin/nowplaying-cli",
            Exists,
            _ => "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/bin/nowplaying-cli");
        Assert.NotNull(brewHelper);
        Assert.Equal("/opt/homebrew/Cellar/nowplaying-cli/2.1.0/share/nowplaying-cli/scripts/mediaremote-mini.pl", brewHelper!.Value.Script);
        Assert.Equal("/opt/homebrew/Cellar/nowplaying-cli/2.1.0/lib/nowplaying-cli/MediaRemoteMini.dylib", brewHelper.Value.Dylib);
        Assert.Equal(
            [
                "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/share/nowplaying-cli/scripts/mediaremote-mini.pl",
                "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/lib/nowplaying-cli/MediaRemoteMini.dylib",
            ],
            probed);

        // Relative inputs, .. segments, non-symlink binaries, build/ dev layouts, and non-bin targets are rejected.
        Assert.Null(MediaMonitor.ResolveMacMediaHelper(null, _ => true));
        Assert.Null(MediaMonitor.ResolveMacMediaHelper("nowplaying-cli", _ => true, _ => "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/bin/nowplaying-cli"));
        Assert.Null(MediaMonitor.ResolveMacMediaHelper("./nowplaying-cli", _ => true, _ => "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/bin/nowplaying-cli"));
        Assert.Null(MediaMonitor.ResolveMacMediaHelper("/opt/homebrew/bin/../bin/nowplaying-cli", _ => true, _ => "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/bin/nowplaying-cli"));
        Assert.Null(MediaMonitor.ResolveMacMediaHelper("/opt/homebrew/bin/nowplaying-cli", _ => true, _ => "../Cellar/nowplaying-cli/2.1.0/bin/nowplaying-cli"));
        Assert.Null(MediaMonitor.ResolveMacMediaHelper("/opt/homebrew/bin/nowplaying-cli", _ => true, _ => null));
        Assert.Null(MediaMonitor.ResolveMacMediaHelper("/opt/homebrew/bin/nowplaying-cli", _ => true, _ => "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/libexec/nowplaying-cli"));

        var buildFiles = new HashSet<string>(StringComparer.Ordinal)
        {
            "/tmp/np/scripts/mediaremote-mini.pl",
            "/tmp/np/build/mediaremote-mini/MediaRemoteMini.dylib",
        };
        Assert.Null(MediaMonitor.ResolveMacMediaHelper("/tmp/np/bin/nowplaying-cli", buildFiles.Contains, _ => "/tmp/np/bin/nowplaying-cli"));
    }

    [Fact]
    public void MacMediaHelperCachesResolvedAndMissingLookups()
    {
        var files = new HashSet<string>(StringComparer.Ordinal)
        {
            "/usr/bin/perl",
            "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/share/nowplaying-cli/scripts/mediaremote-mini.pl",
            "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/lib/nowplaying-cli/MediaRemoteMini.dylib",
        };
        var resolveCalls = 0;
        var existsCalls = 0;
        bool Exists(string p) { existsCalls++; return files.Contains(p); }
        string? Resolve(string p) { resolveCalls++; return "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/bin/nowplaying-cli"; }

        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance);
        var first = monitor.MacMediaHelper("/opt/homebrew/bin/nowplaying-cli", Exists, Resolve);
        var second = monitor.MacMediaHelper("/opt/homebrew/bin/nowplaying-cli", Exists, Resolve);
        Assert.NotNull(first);
        Assert.Equal(first, second);
        Assert.Equal(1, resolveCalls);
        Assert.Equal(3, existsCalls);

        var missResolve = 0;
        var missExists = 0;
        var missMonitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance);
        Assert.Null(missMonitor.MacMediaHelper("/opt/homebrew/bin/nowplaying-cli", p => { missExists++; return p == "/usr/bin/perl"; }, _ => { missResolve++; return null; }));
        Assert.Null(missMonitor.MacMediaHelper("/opt/homebrew/bin/nowplaying-cli", p => { missExists++; return p == "/usr/bin/perl"; }, _ => { missResolve++; return null; }));
        Assert.Equal(1, missResolve);
        Assert.Equal(1, missExists);
    }

    [Fact]
    public void SelectMacSystemCommandChoosesExactlyOneBackend()
    {
        Assert.Null(MediaMonitor.SelectMacSystemCommand(null, null));

        var fallback = MediaMonitor.SelectMacSystemCommand("/opt/homebrew/bin/nowplaying-cli", null);
        Assert.NotNull(fallback);
        Assert.Equal("nowplaying-cli", fallback!.Value.Tool);
        Assert.Equal(["get-raw"], fallback.Value.Args);

        var helper = MediaMonitor.SelectMacSystemCommand(
            "/opt/homebrew/bin/nowplaying-cli",
            ("/opt/homebrew/Cellar/nowplaying-cli/2.1.0/share/nowplaying-cli/scripts/mediaremote-mini.pl",
             "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/lib/nowplaying-cli/MediaRemoteMini.dylib"));
        Assert.NotNull(helper);
        Assert.Equal("/usr/bin/perl", helper!.Value.Tool);
        Assert.Equal(
            [
                "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/share/nowplaying-cli/scripts/mediaremote-mini.pl",
                "/opt/homebrew/Cellar/nowplaying-cli/2.1.0/lib/nowplaying-cli/MediaRemoteMini.dylib",
                "adapter_get_env",
            ],
            helper.Value.Args);
    }

    [Fact]
    public void ReadMacSystemMediaRawClearsCachedHelperOnExecutionFailureAndReResolvesNextReading()
    {
        var activeVersion = "2.1.0";
        string ScriptFor(string v) => $"/opt/homebrew/Cellar/nowplaying-cli/{v}/share/nowplaying-cli/scripts/mediaremote-mini.pl";
        string DylibFor(string v) => $"/opt/homebrew/Cellar/nowplaying-cli/{v}/lib/nowplaying-cli/MediaRemoteMini.dylib";
        bool Exists(string path) =>
            path == "/usr/bin/perl" || path == ScriptFor(activeVersion) || path == DylibFor(activeVersion);

        var resolveCalls = 0;
        string? Resolve(string _)
        {
            resolveCalls++;
            return $"/opt/homebrew/Cellar/nowplaying-cli/{activeVersion}/bin/nowplaying-cli";
        }

        var runs = 0;
        string? idleOrTrack = """{"title":"T"}""";
        string? RunTool(string tool, string[] args)
        {
            runs++;
            Assert.Equal("/usr/bin/perl", tool);
            return args[0] == ScriptFor(activeVersion) ? idleOrTrack : null;
        }

        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance);
        Assert.Equal("""{"title":"T"}""", monitor.ReadMacSystemMediaRaw("/opt/homebrew/bin/nowplaying-cli", RunTool, Exists, Resolve));
        Assert.Equal(1, resolveCalls);
        Assert.Equal(1, runs);

        idleOrTrack = "null\n";
        Assert.Equal("null\n", monitor.ReadMacSystemMediaRaw("/opt/homebrew/bin/nowplaying-cli", RunTool, Exists, Resolve));
        Assert.Equal(1, resolveCalls);
        Assert.Equal(2, runs);

        // Simulate Homebrew upgrade removing 2.1.0 keg and symlinking 2.2.0 under the unchanged binary path.
        activeVersion = "2.2.0";
        idleOrTrack = """{"title":"T"}""";
        Assert.Null(monitor.ReadMacSystemMediaRaw("/opt/homebrew/bin/nowplaying-cli", RunTool, Exists, Resolve));
        Assert.Equal(1, resolveCalls);
        Assert.Equal(3, runs);

        Assert.Equal("""{"title":"T"}""", monitor.ReadMacSystemMediaRaw("/opt/homebrew/bin/nowplaying-cli", RunTool, Exists, Resolve));
        Assert.Equal(2, resolveCalls);
        Assert.Equal(4, runs);

        Assert.Equal("""{"title":"T"}""", monitor.ReadMacSystemMediaRaw("/opt/homebrew/bin/nowplaying-cli", RunTool, Exists, Resolve));
        Assert.Equal(2, resolveCalls);
        Assert.Equal(5, runs);
    }

    [Fact]
    public void ReadMacAppleScriptPrefersPlayingOverPausedAndSkipsStoppedApps()
    {
        var asked = new List<string>();
        var musicOnly = MediaMonitor.ReadMacAppleScript(
            app => app == "Music",
            app =>
            {
                asked.Add(app);
                return (new MediaSnapshot("Music", "M1", "A", "Al", Playing: false, 10_000, 120_000, 0, true), "");
            });
        Assert.Equal(["Music"], asked);
        Assert.Equal("Music", musicOnly.Item1?.App);
        Assert.False(musicOnly.Item1!.Playing);

        var playingPreferred = MediaMonitor.ReadMacAppleScript(
            _ => true,
            app => app switch
            {
                "Spotify" => (new MediaSnapshot("Spotify", "S1", "A", "Al", Playing: false, 5_000, 100_000, 0, true), "art-s"),
                "Music" => (new MediaSnapshot("Music", "M2", "B", "Al", Playing: true, 20_000, 200_000, 0, true), ""),
                _ => (null, ""),
            });
        Assert.Equal("Music", playingPreferred.Item1?.App);
        Assert.Equal("M2", playingPreferred.Item1?.Title);
        Assert.True(playingPreferred.Item1?.Playing);

        var pausedFallback = MediaMonitor.ReadMacAppleScript(
            _ => true,
            app => app switch
            {
                "Spotify" => (new MediaSnapshot("Spotify", "S2", "A", "Al", Playing: false, 5_000, 100_000, 0, true), "art-s"),
                _ => (null, ""),
            });
        Assert.Equal("Spotify", pausedFallback.Item1?.App);
        Assert.Equal("S2", pausedFallback.Item1?.Title);
        Assert.Equal("art-s", pausedFallback.Item2);
    }

    [Fact]
    public void AdapterJsonUsesContentItemIdentifierToResetPositionOnSameTitleTrackChange()
    {
        var monitor = new MediaMonitor(NullLogger<MediaMonitor>.Instance) { AppPosition = _ => null };
        var t0 = DateTimeOffset.UtcNow;
        const string track1 = """{"title":"Track","artist":"Artist","album":"Album","bundleIdentifier":"com.apple.QuickTimePlayerX","duration":120,"elapsedTime":1,"playbackRate":1,"playing":true,"contentItemIdentifier":"item-1"}""";
        const string track2 = """{"title":"Track","artist":"Artist","album":"Album","bundleIdentifier":"com.apple.QuickTimePlayerX","duration":120,"elapsedTime":1,"playbackRate":1,"playing":true,"contentItemIdentifier":"item-2"}""";
        const string track2WithUnique = """{"title":"Track","artist":"Artist","album":"Album","bundleIdentifier":"com.apple.QuickTimePlayerX","duration":120,"elapsedTime":1,"playbackRate":1,"playing":true,"uniqueIdentifier":0,"contentItemIdentifier":"item-2"}""";
        const string track3WithUnique = """{"title":"Track","artist":"Artist","album":"Album","bundleIdentifier":"com.apple.QuickTimePlayerX","duration":120,"elapsedTime":1,"playbackRate":1,"playing":true,"uniqueIdentifier":0,"contentItemIdentifier":"item-3"}""";

        Assert.Equal(1_000, monitor.ReadMacSystemMedia(track1, t0).Item1!.PosMs);
        Assert.Equal(11_000, monitor.ReadMacSystemMedia(track1, t0.AddSeconds(10)).Item1!.PosMs);
        Assert.Equal(1_000, monitor.ReadMacSystemMedia(track2, t0.AddSeconds(10)).Item1!.PosMs);

        Assert.Equal(1_000, monitor.ReadMacSystemMedia(track2WithUnique, t0.AddSeconds(20)).Item1!.PosMs);
        Assert.Equal(11_000, monitor.ReadMacSystemMedia(track2WithUnique, t0.AddSeconds(30)).Item1!.PosMs);
        Assert.Equal(1_000, monitor.ReadMacSystemMedia(track3WithUnique, t0.AddSeconds(30)).Item1!.PosMs);
    }
}
