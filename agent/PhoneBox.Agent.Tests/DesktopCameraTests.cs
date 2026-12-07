using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// This computer's screen as a Camera widget source (#1131): off by default behind its own switch, over USB only unless
/// Wi-Fi is allowed too, nothing from the settings handed to ffmpeg as its input, and stopped at once when turned off.
/// </summary>
public sealed class DesktopCameraTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"phonebox-screen-{Guid.NewGuid():N}.json");

    public void Dispose() { File.Delete(_path); File.Delete(_path + ".bak"); }

    private ConfigStore Store(bool desktop, bool overWifi = false)
    {
        File.WriteAllText(_path, $$$"""
            {"cameras":{"desktop":{{{(desktop ? "true" : "false")}}},"desktopOverWifi":{{{(overWifi ? "true" : "false")}}},
              "sources":[{"id":"screen0001","kind":"desktop","name":""},{"id":"cam000001","name":"Door","url":"rtsp://10.0.0.3/a"}]},
             "pages":[{"id":"p","title":"P","widgets":[
               {"id":"s","type":"camera","x":0,"y":0,"w":4,"h":3,"options":{"camera":"screen0001"}},
               {"id":"c","type":"camera","x":4,"y":0,"w":4,"h":3,"options":{"camera":"cam000001"}}]}]}
            """);
        return new ConfigStore(_path);
    }

    private sealed class FakeRun : ICameraRun
    {
        public bool HasEnded => false;
        public string? LastError => null;
        public bool Disposed;
        public void Dispose() => Disposed = true;
    }

    private static (CameraFeeds Feeds, List<(FakeRun Run, CameraSource Source)> Runs) Make(ConfigStore store, bool supported = true)
    {
        var runs = new List<(FakeRun, CameraSource)>();
        var feeds = new CameraFeeds(store, NullLogger<CameraFeeds>.Instance, (_, source, _) =>
        {
            var r = new FakeRun();
            runs.Add((r, source));
            return r;
        }, () => 1_000_000, () => "ffmpeg", timer: false, desktopSupported: supported);
        return (feeds, runs);
    }

    [Fact]
    public void TheScreenIsOffByDefault()
    {
        Assert.False(new CameraConfig().Desktop);
        Assert.False(new CameraConfig().DesktopOverWifi);
        foreach (var file in new[] { "config.default.json", "config.default.linux.json", "config.default.macos.json" })
        {
            var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file));
            Assert.Contains("\"desktop\": false, \"desktopOverWifi\": false", text);
        }
    }

    [Fact]
    public void NothingIsCapturedWhileTheSwitchIsOffOrOutsideWindows()
    {
        var (feeds, runs) = Make(Store(desktop: false));
        using (feeds)
        {
            var r = feeds.Frame(null, "p/s");
            Assert.Equal((403, "screen-off"), (r.Status, r.State));
            Assert.Null(r.Jpeg);
            Assert.Empty(runs);
            // an RTSP camera next to it is not affected
            Assert.Equal("starting", feeds.Frame(null, "p/c").State);
        }
        var (other, otherRuns) = Make(Store(desktop: true), supported: false);
        using (other)
        {
            Assert.Equal((403, "screen-off"), (other.Frame(null, "p/s").Status, other.Frame(null, "p/s").State));
            Assert.Empty(otherRuns);
        }
    }

    [Fact]
    public void TheScreenGoesOverUsbAndOverWifiOnlyWhenAllowed()
    {
        var (feeds, runs) = Make(Store(desktop: true));
        using (feeds)
        {
            var wifi = feeds.Frame("phone", "p/s", overWifi: true);
            Assert.Equal((403, "screen-wifi"), (wifi.Status, wifi.State));
            Assert.Empty(runs);
            Assert.Equal((503, "starting"), (feeds.Frame("phone", "p/s").Status, feeds.Frame("phone", "p/s").State));
            var (_, source) = Assert.Single(runs);
            Assert.Equal(CameraFeeds.DesktopKind, source.Kind);
            // a running capture still isn't handed to a Wi-Fi asker
            Assert.Equal("screen-wifi", feeds.Frame("other", "p/s", overWifi: true).State);
            // an RTSP camera goes over Wi-Fi as before
            Assert.Equal("starting", feeds.Frame("phone", "p/c", overWifi: true).State);
        }
        var (allowed, allowedRuns) = Make(Store(desktop: true, overWifi: true));
        using (allowed)
        {
            Assert.Equal("starting", allowed.Frame("phone", "p/s", overWifi: true).State);
            Assert.Single(allowedRuns);
        }
    }

    [Fact]
    public void TurningTheSwitchOffStopsTheCaptureAtOnce()
    {
        var store = Store(desktop: true);
        var (feeds, runs) = Make(store);
        using var _ = feeds;
        feeds.Frame(null, "p/s");
        feeds.Frame(null, "p/c");
        Assert.Equal(2, runs.Count);
        Assert.Null(store.Save(File.ReadAllText(_path).Replace("\"desktop\":true", "\"desktop\":false")));
        feeds.SettingsSaved();
        Assert.True(runs.Single(r => r.Source.Kind == CameraFeeds.DesktopKind).Run.Disposed);
        Assert.False(runs.Single(r => r.Source.Kind == CameraFeeds.RtspKind).Run.Disposed);
        Assert.Equal("screen-off", feeds.Frame(null, "p/s").State);
    }

    [Fact]
    public void FfmpegGetsAFixedDesktopInputAndNoAddress()
    {
        var args = CameraFeeds.Arguments(new CameraSource { Kind = CameraFeeds.DesktopKind, Url = "rtsp://ignored/a", Fps = 7 });
        var input = Array.IndexOf(args, "-i");
        Assert.Equal("desktop", args[input + 1]);
        Assert.Equal(["-f", "gdigrab", "-framerate", "7"], args[(input - 4)..input]);
        Assert.DoesNotContain("rtsp://ignored/a", args);
        Assert.DoesNotContain("-rtsp_transport", args);
        Assert.Contains("fps=7,scale='min(1280,iw)':-2", args);
        Assert.Equal("pipe:1", args[^1]);
        // an RTSP camera keeps its own input, and rtsps stays on TCP
        var rtsp = CameraFeeds.Arguments(new CameraSource { Url = "rtsps://10.0.0.3/a", Transport = "udp", Fps = 30 });
        Assert.Equal(["-rtsp_transport", "tcp", "-i", "rtsps://10.0.0.3/a"], rtsp[4..8]);
        Assert.Contains($"fps={CameraFeeds.MaxFps},scale='min(1280,iw)':-2", rtsp);
    }

    [Fact]
    public void SavingKeepsOneScreenWithoutAnAddress()
    {
        var store = Store(desktop: true);
        Assert.Null(store.Save("""
            {"cameras":{"desktop":true,"sources":[
              {"id":"screen0001","kind":"desktop","name":"PC","url":"file:///etc/passwd","transport":"udp"},
              {"id":"screen0002","kind":"desktop","name":"Second"},
              {"id":"weird00001","kind":"other","name":"No address"},
              {"id":"cam000001","name":"Door","url":"rtsp://10.0.0.3/a"}]}}
            """));
        var sources = store.Get().Cameras.Sources;
        Assert.Equal(["screen0001", "cam000001"], sources.Select(s => s.Id));
        Assert.Equal(CameraFeeds.DesktopKind, sources[0].Kind);
        Assert.Equal("", sources[0].Url);          // whatever was pasted, the screen has no address
        Assert.Equal(CameraFeeds.RtspKind, sources[1].Kind);
        // an RTSP camera still needs a valid address
        Assert.Contains("rtsp://", store.Save("""{"cameras":{"sources":[{"id":"cam000001","kind":"rtsp","name":"Door","url":"http://x/a"}]}}"""));
    }

    [Fact]
    public void ThePhoneLearnsWhichCameraIsTheScreenAndNothingMore()
    {
        var pub = JsonSerializer.Serialize(Store(desktop: true).Get().ToPublic());
        Assert.Contains("{\"Id\":\"screen0001\",\"Fps\":5,\"screen\":true}", pub);
        Assert.Contains("{\"Id\":\"cam000001\",\"Fps\":5,\"screen\":false}", pub);
        Assert.DoesNotContain("desktopOverWifi", pub);
    }
}
