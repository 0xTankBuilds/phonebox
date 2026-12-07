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

    private ConfigStore Store(bool desktop, bool overWifi = false, string serial = "")
    {
        File.WriteAllText(_path, $$$"""
            {"deviceSerial":"{{{serial}}}","cameras":{"desktop":{{{(desktop ? "true" : "false")}}},"desktopOverWifi":{{{(overWifi ? "true" : "false")}}},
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
            var wifi = feeds.Frame("phone", "p/s", route: CameraRoute.Wifi);
            Assert.Equal((403, "screen-wifi"), (wifi.Status, wifi.State));
            Assert.Empty(runs);
            Assert.Equal((503, "starting"), (feeds.Frame("phone", "p/s").Status, feeds.Frame("phone", "p/s").State));
            var (_, source) = Assert.Single(runs);
            Assert.Equal(CameraFeeds.DesktopKind, source.Kind);
            // a running capture still isn't handed to a Wi-Fi asker
            Assert.Equal("screen-wifi", feeds.Frame("other", "p/s", route: CameraRoute.Wifi).State);
            // an RTSP camera goes over Wi-Fi as before
            Assert.Equal("starting", feeds.Frame("phone", "p/c", route: CameraRoute.Wifi).State);
        }
        var (allowed, allowedRuns) = Make(Store(desktop: true, overWifi: true));
        using (allowed)
        {
            Assert.Equal("starting", allowed.Frame("phone", "p/s", route: CameraRoute.Wifi).State);
            Assert.Single(allowedRuns);
        }
    }

    [Fact]
    public void TheScreenGoesOnlyToAWidgetThatShowsItsSign()
    {
        var (feeds, runs) = Make(Store(desktop: true));
        using (feeds)
        {
            // a panel whose settings still call this camera an RTSP one (or one without the sign) is refused, and nothing starts
            Assert.Equal((409, "screen-changed"), (feeds.Frame("phone", "p/s", screenSign: false).Status, feeds.Frame("phone", "p/s", screenSign: false).State));
            Assert.Empty(runs);
            Assert.Equal("starting", feeds.Frame("phone", "p/s", screenSign: true).State);
            // and the other way round: a widget that would mark an RTSP camera as the screen is told to read the settings again
            Assert.Equal("starting", feeds.Frame("phone", "p/c", screenSign: false).State);
            Assert.Equal((409, "screen-changed"), (feeds.Frame("phone", "p/c", screenSign: true).Status, feeds.Frame("phone", "p/c", screenSign: true).State));
        }
    }

    [Theory]
    [InlineData("R58M12345", false)]                                     // a phone on a cable
    [InlineData("192.168.1.20:41000", true)]                             // Wireless debugging
    [InlineData("adb-R58M12345-AbCdEf._adb-tls-connect._tcp", true)]
    public void TheAdbTunnelCountsAsWifiForAPhoneOnWirelessDebugging(string serial, bool wifi)
    {
        var usb = new UsbLink(9100, "pin");
        usb.SetKey(serial, "key-of-this-phone");
        var route = CameraFeeds.RouteOf(9100, 9100, 8765, usb.SerialsOf("Bearer key-of-this-phone"));
        Assert.Equal(wifi ? CameraRoute.Wifi : CameraRoute.Usb, route);
        var (feeds, runs) = Make(Store(desktop: true));
        using (feeds)
        {
            Assert.Equal(wifi ? "screen-wifi" : "starting", feeds.Frame("phone", "p/s", route: route).State);
            Assert.Equal(wifi ? 0 : 1, runs.Count);
            // this computer itself is never Wi-Fi
            Assert.Equal("starting", feeds.Frame(null, "p/s", route: CameraRoute.Local).State);
        }
        var (allowed, _) = Make(Store(desktop: true, overWifi: true));
        using (allowed) Assert.Equal("starting", allowed.Frame("phone", "p/s", route: route).State);
    }

    [Fact]
    public void TheTunnelFollowsThePhoneThatAskedNotTheCurrentChoice()
    {
        // "Phone to use" moved from a Wireless-debugging phone to a cable one, and adb's next round hasn't removed the
        // old phone's rule and key yet: the old phone's request still counts as Wi-Fi, the cable phone's as USB
        var usb = new UsbLink(9100, "pin");
        usb.SetKey("192.168.1.20:41000", "wireless-key");
        usb.SetKey("R58M12345", "cable-key");
        Assert.Equal(CameraRoute.Wifi, CameraFeeds.RouteOf(9100, 9100, 8765, usb.SerialsOf("Bearer wireless-key")));
        Assert.Equal(CameraRoute.Usb, CameraFeeds.RouteOf(9100, 9100, 8765, usb.SerialsOf("Bearer cable-key")));
        // one phone on both a cable and Wireless debugging has one key under both serials: it can't be told apart
        usb.SetKey("adb-R58M12345-AbCdEf._adb-tls-connect._tcp", "cable-key");
        Assert.Equal(CameraRoute.Wifi, CameraFeeds.RouteOf(9100, 9100, 8765, usb.SerialsOf("Bearer cable-key")));
        // a key no phone has, the Wi-Fi port, and this computer
        Assert.Equal(CameraRoute.Wifi, CameraFeeds.RouteOf(9100, 9100, 8765, usb.SerialsOf("Bearer nobody")));
    }

    [Fact]
    public void APhoneMovedFromWirelessDebuggingToItsCableStaysWifiWhileAdbStillListsItsWirelessSerial()
    {
        // one phone, one app key: chosen by its Wireless-debugging serial first
        const string wireless = "adb-R58M12345-AbCdEf._adb-tls-connect._tcp", cable = "R58M12345";
        var usb = new UsbLink(9100, "pin");
        usb.SetKey(wireless, "phone-key");
        // "Phone to use" moves to the cable: adb's round drops the wireless key, then registers the cable's (the same key),
        // while the old wireless reverse rule may still be up
        usb.Attached([wireless, cable]);
        usb.Retain([cable]);
        usb.SetKey(cable, "phone-key");
        Assert.Equal(CameraRoute.Wifi, CameraFeeds.RouteOf(9100, 9100, 8765, usb.SerialsOf("Bearer phone-key")));
        // once adb no longer lists the wireless serial, its rule is gone with it: the cable is USB
        usb.Attached([cable]);
        Assert.Equal(CameraRoute.Usb, CameraFeeds.RouteOf(9100, 9100, 8765, usb.SerialsOf("Bearer phone-key")));
    }

    [Fact]
    public void TheWifiPortAndThisComputerAreTheirOwnRoutes()
    {
        Assert.Equal(CameraRoute.Wifi, CameraFeeds.RouteOf(8766, 9100, 8765, []));
        Assert.Equal(CameraRoute.Local, CameraFeeds.RouteOf(8765, 9100, 8765, []));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("\"true\"")]
    [InlineData("{}")]
    public void AMalformedSwitchReadsAsOff(string value)
    {
        var store = Store(desktop: true, overWifi: true);
        Assert.True(store.Get().Cameras.Desktop);
        // edited by hand: the file still loads, and anything but true turns the screen off rather than keeping it on
        File.WriteAllText(_path, File.ReadAllText(_path).Replace("\"desktop\":true", $"\"desktop\":{value}")
            .Replace("\"desktopOverWifi\":true", $"\"desktopOverWifi\":{value}"));
        var cameras = new ConfigStore(_path).Get().Cameras;
        Assert.False(cameras.Desktop);
        Assert.False(cameras.DesktopOverWifi);
        Assert.Equal(2, cameras.Sources.Count);
    }

    [Fact]
    public void ARunningScreenIsNeverServedUnderAnotherSourcesRules()
    {
        var store = Store(desktop: true);
        var (feeds, runs) = Make(store);
        using var keep = feeds;
        feeds.Frame("phone", "p/s");
        var (screenRun, _) = Assert.Single(runs);
        // the screen's id turned into an RTSP camera with no SettingsSaved (the file edited by hand): a Wi-Fi request
        // must not renew the screen's capture under the RTSP camera's rules
        Assert.Null(store.Save(File.ReadAllText(_path).Replace("\"kind\":\"desktop\",\"name\":\"\"", "\"name\":\"Now RTSP\",\"url\":\"rtsp://10.0.0.9/a\"")));
        Assert.Equal(CameraFeeds.RtspKind, store.Get().Cameras.Sources.Single(s => s.Id == "screen0001").Kind);
        Assert.Equal("starting", feeds.Frame("phone", "p/s", route: CameraRoute.Wifi).State);
        Assert.True(screenRun.Disposed);
        Assert.Equal(2, runs.Count);
        Assert.Equal(CameraFeeds.RtspKind, runs[1].Source.Kind);
    }

    [Fact]
    public void AScreenTurnedOffByHandStopsWithinASecond()
    {
        var store = Store(desktop: true);
        var (feeds, runs) = Make(store);
        using var keep = feeds;
        feeds.Frame(null, "p/s");
        feeds.Frame(null, "p/c");
        // no SettingsSaved: the next tick stops the screen, and only the screen
        Assert.Null(store.Save(File.ReadAllText(_path).Replace("\"desktop\":true", "\"desktop\":false")));
        feeds.Tick();
        Assert.True(runs.Single(r => r.Source.Kind == CameraFeeds.DesktopKind).Run.Disposed);
        Assert.False(runs.Single(r => r.Source.Kind == CameraFeeds.RtspKind).Run.Disposed);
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
