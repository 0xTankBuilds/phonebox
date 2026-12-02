using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// Bambu Lab printers: the settings, the report merging and the connection, against a broker inside the test process that
/// stands in for a printer (its own certificate, the user "bblp" and an access code). Nothing here reaches a network.
/// </summary>
public sealed class BambuTests : IDisposable
{
    private const string Serial = "01P00A123456789", Code = "12345678", Host = "127.0.0.1";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"phonebox-bambu-{Guid.NewGuid():N}");

    public BambuTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    /// <summary>The settings with these printers and, unless <paramref name="shown"/> is false, a Bambu Lab printer widget on an
    /// enabled page that shows <paramref name="printer"/> (empty: every printer).</summary>
    private ConfigStore Store(BambuConfig cfg, bool shown = true, string printer = "")
    {
        var path = Path.Combine(_dir, $"{Guid.NewGuid():N}.json");
        File.WriteAllText(path, Settings(cfg, shown, printer));
        return new ConfigStore(path);
    }

    private static string Settings(BambuConfig cfg, bool shown, string printer = "", bool pageEnabled = true) => JsonSerializer.Serialize(new
    {
        bambu = cfg,
        pages = new object[]
        {
            new { id = "home", enabled = true, widgets = new object[] { new { id = "c", type = "clock" } } }, // one page is always on
            new { id = "p", enabled = pageEnabled, widgets = shown ? new object[] { new { id = "bb", type = "bambu", options = new { printer } } } : [] },
        },
    }, ConfigStore.WriteOpts);

    private static BambuPrinter Printer(string? fingerprint = null, string? code = Code) =>
        new() { Name = "X2D", Host = Host, Serial = Serial, AccessCode = code, Fingerprint = fingerprint };

    // ---------------------------------------------------------------- settings

    [Fact]
    public void NormalizingKeepsUsablePrintersOnly()
    {
        var cfg = BambuConfig.Normalized(new BambuConfig
        {
            Enabled = true,
            Printers =
            [
                new() { Name = " Desk ", Host = " 192.168.1.20 ", Serial = " 01p00a123456789 ", AccessCode = " 1234 ", Fingerprint = "AA:" + new string('b', 62) },
                new() { Name = "No address", Serial = "ABCD1234" },
                new() { Name = "Topic trick", Host = "192.168.1.21", Serial = "AB/#+" },
                new() { Name = "Again", Host = "192.168.1.22", Serial = "01P00A123456789" }, // the same serial: dropped
                new() { Name = "desk", Host = "192.168.1.23", Serial = "03W00X000000001" },  // the same name: told apart
                new() { Host = "mqtt://192.168.1.24", Serial = "03W00X000000002" },
                new() { Name = "Desk", Host = "192.168.1.25", Serial = "03W00X000000003" }, // a third: still told apart
                new() { Name = "Cloud", Host = "8.8.8.8", Serial = "03W00X000000004" },     // not on the local network
                new() { Host = "printer.local", Serial = "03W00X000000005" },              // no name: never its serial
            ],
        });
        Assert.Equal(["Desk", "desk 2", "Desk 3", "Printer"], cfg.Printers.Select(x => x.Name));
        var p = cfg.Printers[0];
        Assert.Equal(("Desk", "192.168.1.20", "01P00A123456789", "1234"), (p.Name, p.Host, p.Serial, p.AccessCode));
        Assert.Equal("aa" + new string('b', 62), p.Fingerprint);
    }

    [Fact]
    public void AtMostFourPrinters()
    {
        var cfg = BambuConfig.Normalized(new BambuConfig { Printers = [.. Enumerable.Range(0, 6).Select(i => new BambuPrinter { Host = $"10.0.0.{i + 1}", Serial = $"SERIAL{i}" })] });
        Assert.Equal(BambuConfig.MaxPrinters, cfg.Printers.Count);
    }

    [Fact]
    public void TheAccessCodeIsWriteOnlyAndNeverReachesThePhone()
    {
        var config = new AgentConfig { Bambu = new BambuConfig { Enabled = true, Printers = [Printer(code: "SECRET-CODE")] } };
        var settings = JsonSerializer.SerializeToNode(config, ConfigStore.WriteOpts)!.AsObject();
        BambuConfig.Redact(settings);
        var text = settings.ToJsonString();
        Assert.DoesNotContain("SECRET-CODE", text);
        Assert.True(settings["bambu"]!["printers"]![0]!["accessCodeSet"]!.GetValue<bool>());
        var phone = JsonSerializer.Serialize(config.ToPublic(), ConfigStore.WriteOpts);
        Assert.DoesNotContain("SECRET-CODE", phone);
        Assert.DoesNotContain(Serial, phone);
    }

    [Fact]
    public void EachWriteOnlySecretIsKeptOnItsOwn()
    {
        // the checks used to be chained, so a Bambu code was kept only when a Klipper key was too, and the other way round
        var current = new AgentConfig
        {
            Bambu = new BambuConfig { Printers = [Printer(fingerprint: new string('c', 64), code: "SECRET-CODE")] },
            Klipper = new KlipperConfig { Printers = [new() { Name = "U1", Host = "192.168.1.35", ApiKey = "KLIPPER-KEY" }] },
        };
        var onlyBambu = new AgentConfig { Bambu = new BambuConfig { Printers = [new() { Name = "X1", Host = Host, Serial = Serial }] } };
        Assert.True(ConfigStore.KeepWriteOnly(onlyBambu, current));
        Assert.Equal("SECRET-CODE", onlyBambu.Bambu.Printers[0].AccessCode);
        var onlyKlipper = new AgentConfig { Klipper = new KlipperConfig { Printers = [new() { Name = "U1", Host = "192.168.1.35" }] } };
        Assert.True(ConfigStore.KeepWriteOnly(onlyKlipper, current));
        Assert.Equal("KLIPPER-KEY", onlyKlipper.Klipper.Printers[0].ApiKey);
        var both = new AgentConfig
        {
            Bambu = new BambuConfig { Printers = [new() { Name = "X1", Host = Host, Serial = Serial }] },
            Klipper = new KlipperConfig { Printers = [new() { Name = "U1", Host = "192.168.1.35" }] },
        };
        Assert.True(ConfigStore.KeepWriteOnly(both, current));
        Assert.Equal("SECRET-CODE", both.Bambu.Printers[0].AccessCode);
        Assert.Equal("KLIPPER-KEY", both.Klipper.Printers[0].ApiKey);
        Assert.False(ConfigStore.KeepWriteOnly(new AgentConfig(), current));
    }

    [Fact]
    public void ASaveWithoutTheCodeKeepsItOnlyForTheSamePrinterAndAddress()
    {
        var stored = new BambuConfig { Printers = [Printer(fingerprint: new string('c', 64), code: "SECRET-CODE")] };
        var same = new AgentConfig { Bambu = new BambuConfig { Printers = [new() { Name = "Renamed", Host = Host, Serial = Serial }] } };
        Assert.True(BambuConfig.KeepAccessCodes(same, stored));
        Assert.Equal("SECRET-CODE", same.Bambu.Printers[0].AccessCode);
        // a changed address does not carry the code along to it
        var moved = new AgentConfig { Bambu = new BambuConfig { Printers = [new() { Host = "10.9.9.9", Serial = Serial }] } };
        Assert.False(BambuConfig.KeepAccessCodes(moved, stored));
        Assert.Null(moved.Bambu.Printers[0].AccessCode);
        // "" removes it
        var removed = new AgentConfig { Bambu = new BambuConfig { Printers = [new() { Host = Host, Serial = Serial, AccessCode = "" }] } };
        Assert.False(BambuConfig.KeepAccessCodes(removed, stored));
        Assert.Null(BambuConfig.ForTest(new BambuPrinter { Host = "10.9.9.9", Serial = Serial }, stored)!.AccessCode);
        Assert.Equal("SECRET-CODE", BambuConfig.ForTest(new BambuPrinter { Host = Host, Serial = Serial }, stored)!.AccessCode);
    }

    [Fact]
    public void TheStoredCodeIsTestedOnlyAgainstTheStoredPin()
    {
        var pin = new string('c', 64);
        var stored = new BambuConfig { Printers = [Printer(fingerprint: pin, code: "SECRET-CODE")] };
        // a row that left its pin out takes the saved one along with the saved code: no first-use trust for a saved code
        var test = BambuConfig.ForTest(new BambuPrinter { Host = Host, Serial = Serial }, stored)!;
        Assert.Equal(("SECRET-CODE", pin), (test.AccessCode, test.Fingerprint));
        // a code typed on the page is the user's to test as they like
        Assert.Null(BambuConfig.ForTest(new BambuPrinter { Host = Host, Serial = Serial, AccessCode = "typed" }, stored)!.Fingerprint);
        // a saved printer that was never pinned does not lend its code to a first-use test: it is typed again
        var unpinned = new BambuConfig { Printers = [Printer(code: "SECRET-CODE")] };
        Assert.Null(BambuConfig.ForTest(new BambuPrinter { Host = Host, Serial = Serial }, unpinned)!.AccessCode);
    }

    [Fact]
    public async Task APrinterOnTheInternetIsRefusedBeforeAnythingIsSent()
    {
        BambuPrinter At(string host) => new() { Name = "X", Host = host, Serial = Serial, AccessCode = Code };
        Assert.Equal("192.168.1.20", (await BambuMonitor.LocalOnlyAsync(At("192.168.1.20"), CancellationToken.None)).Host);
        // a name connects to the address it was checked at, not to a second lookup
        Assert.True(IPAddress.IsLoopback(IPAddress.Parse((await BambuMonitor.LocalOnlyAsync(At("localhost"), CancellationToken.None)).Host!)));
        Assert.Equal("notLocal", (await Assert.ThrowsAsync<MqttFailure>(() => BambuMonitor.LocalOnlyAsync(At("8.8.8.8"), CancellationToken.None))).Kind);
        Assert.Equal("dns", (await Assert.ThrowsAsync<MqttFailure>(() => BambuMonitor.LocalOnlyAsync(At("no-such-printer.invalid"), CancellationToken.None))).Kind);
        var r = await BambuMonitor.TestAsync(new BambuPrinter { Name = "X", Host = "1.1.1.1", Serial = Serial, AccessCode = Code }, CancellationToken.None);
        Assert.Equal(new BambuTestResult(false, "notLocal", null), r);
    }

    [Fact]
    public void ThePhoneMayReadTheReportsButNotTest()
    {
        Assert.True(Lan.AllowedOverLan(new PathString("/api/bambu")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/bambu/test")));
    }

    // ---------------------------------------------------------------- reports

    private static byte[] Json(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void APartialReportKeepsTheFieldsItLeavesOut()
    {
        var r = new BambuReport();
        Assert.Null(r.Job());
        r.Merge(Json("""{"print":{"gcode_state":"RUNNING","mc_percent":12,"mc_remaining_time":95,"layer_num":10,"total_layer_num":200,"subtask_name":"Gear\u0007box","nozzle_temper":219.94,"nozzle_target_temper":220,"bed_temper":"59.5","bed_target_temper":60,"print_error":0}}"""), 1000);
        r.Merge(Json("""{"print":{"mc_percent":13,"layer_num":11}}"""), 2000);
        var j = r.Job()!;
        Assert.Equal(("RUNNING", 13, 95, 1000L, 11, 200, "Gearbox"), (j.Status, j.Percent, j.RemainingMin, j.RemainingAt, j.Layer, j.Layers, j.File));
        Assert.Equal((219.9, 220.0, 59.5, 60.0), (j.Nozzle!.Value, j.NozzleTarget!.Value, j.Bed!.Value, j.BedTarget!.Value));
        Assert.Null(j.ErrorCode);
        r.Merge(Json("""{"print":{"mc_remaining_time":90}}"""), 3000);
        Assert.Equal((90, 3000L), (r.Job()!.RemainingMin, r.Job()!.RemainingAt));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"system":{"command":"ledctrl"}}""")]
    [InlineData("""{"print":"RUNNING"}""")]
    public void AnythingButAReportChangesNothing(string payload)
    {
        var r = new BambuReport();
        r.Merge(Json(payload), 1);
        Assert.Null(r.Job());
    }

    [Fact]
    public void AResumedPrintCountsDownFromWhenItResumed()
    {
        var r = new BambuReport();
        r.Merge(Json("""{"print":{"gcode_state":"RUNNING","mc_remaining_time":60}}"""), 0);
        // paused after 10 minutes of printing: 50 left, and the pause itself does not count
        r.Merge(Json("""{"print":{"gcode_state":"PAUSE"}}"""), 600_000);
        Assert.Equal((50, 600_000L), (r.Job()!.RemainingMin, r.Job()!.RemainingAt));
        r.Merge(Json("""{"print":{"gcode_state":"RUNNING"}}"""), 1_500_000); // resumed 15 minutes later, with no new time left
        Assert.Equal((50, 1_500_000L), (r.Job()!.RemainingMin, r.Job()!.RemainingAt));
        r.Merge(Json("""{"print":{"mc_percent":40}}"""), 1_560_000); // the same state: the countdown goes on
        Assert.Equal(1_500_000, r.Job()!.RemainingAt);
        // short runs between pauses are not rounded away: four runs of 20 s take 80 s off, not nothing
        var t = 1_500_000L;
        for (var i = 0; i < 4; i++)
        {
            r.Merge(Json("""{"print":{"gcode_state":"PAUSE"}}"""), t += 20_000);
            r.Merge(Json("""{"print":{"gcode_state":"RUNNING"}}"""), t += 60_000);
        }
        Assert.Equal(50 - 80 / 60.0, r.Job()!.RemainingMin!.Value, 2);
    }

    // Full reports saved from an X2D Combo and an A1 Combo over the same connection (subscribe, one pushall), both after a print
    // had finished, with the serial numbers, file names, ids and addresses replaced
    [Fact]
    public void AnX2DReportSavedFromThePrinter()
    {
        var r = new BambuReport();
        r.Merge(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "bambu-x2d.json")), 1000);
        Assert.Equal(new BambuJob("FINISH", 100, 0, 1000, 500, 500, "Sample print", 28, 0, 26, 0, 26, null), r.Job());
    }

    [Fact]
    public void AnA1ReportSavedFromThePrinter()
    {
        // an A1 has no chamber sensor: its "chamber_temper" (5) is not a reading
        Assert.False(BambuMonitor.ChamberSensor("03919A000000000"));
        var r = new BambuReport(chamberSensor: false);
        r.Merge(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "bambu-a1.json")), 1000);
        Assert.Equal(new BambuJob("FINISH", 100, 0, 1000, 233, 233, "Sample print", 24.4, 0, 23.4, 0, null, null), r.Job());
        // a delta after it changes only what it names
        r.Merge("""{"print":{"gcode_state":"RUNNING","mc_percent":3,"mc_remaining_time":41,"layer_num":2,"nozzle_target_temper":220}}"""u8.ToArray(), 2000);
        Assert.Equal(new BambuJob("RUNNING", 3, 41, 2000, 2, 233, "Sample print", 24.4, 220, 23.4, 0, null, null), r.Job());
        // an X1 has one, and its reading counts
        Assert.True(BambuMonitor.ChamberSensor("00M09A000000000"));
        var x1 = new BambuReport(chamberSensor: true);
        x1.Merge("""{"print":{"gcode_state":"IDLE","chamber_temper":31}}"""u8.ToArray(), 1);
        Assert.Equal(31, x1.Job()!.Chamber);
    }

    [Fact]
    public void TheH2TemperaturesAreUnpacked()
    {
        var r = new BambuReport();
        // nozzle 1 (in use, bits 4-7 of the state) at 215 of 220, bed 55 of 60, chamber 35
        r.Merge(Json("""{"print":{"device":{"extruder":{"state":16,"info":[{"id":0,"temp":30},{"id":1,"temp":14418135}]},"bed":{"info":{"temp":3932215}},"ctc":{"info":{"temp":35}}}}}"""), 1);
        var j = r.Job()!;
        Assert.Equal((215.0, 220.0, 55.0, 60.0, 35.0), (j.Nozzle!.Value, j.NozzleTarget!.Value, j.Bed!.Value, j.BedTarget!.Value, j.Chamber!.Value));
    }

    // ---------------------------------------------------------------- the connection, against a stand-in printer

    [Fact]
    public async Task TheFirstTestOnlyReadsTheCertificateAndTheSecondChecksTheCode()
    {
        using var cert = MqttTestBroker.Certificate(Serial); // a printer's certificate names its serial, not its address
        using var printer = await MqttTestBroker.StartAsync(cert, user: "bblp", password: Code);
        var fingerprint = MqttTestBroker.Fingerprint(cert);
        // no pin yet: the handshake only, so the page can show the fingerprint; no login, so the code went nowhere
        var read = await BambuMonitor.TestAsync(BambuConfig.Normalized(Printer()), CancellationToken.None, printer.Port);
        Assert.Equal(new BambuTestResult(false, "unpinned", fingerprint), read);
        lock (printer.Logins) Assert.Empty(printer.Logins);
        Assert.Equal(new BambuTestResult(false, "unpinned", fingerprint),
            await BambuMonitor.TestAsync(BambuConfig.Normalized(Printer(code: null)), CancellationToken.None, printer.Port));
        // the second press goes with the code, to the pinned certificate only
        var ok = await BambuMonitor.TestAsync(BambuConfig.Normalized(Printer(fingerprint)), CancellationToken.None, printer.Port);
        Assert.Equal(new BambuTestResult(true, null, fingerprint), ok);
        var refused = await BambuMonitor.TestAsync(BambuConfig.Normalized(Printer(fingerprint, code: "wrong")), CancellationToken.None, printer.Port);
        Assert.Equal(("auth", (string?)null), (refused.ErrorKind, refused.Fingerprint));
        Assert.Equal("auth", (await BambuMonitor.TestAsync(BambuConfig.Normalized(Printer(fingerprint, code: null)), CancellationToken.None, printer.Port)).ErrorKind);
    }

    [Fact]
    public async Task ReadingTheCertificateOfNothingIsANetworkError()
    {
        var port = MqttTestBroker.FreePort(); // nobody listens there
        var r = await BambuMonitor.TestAsync(BambuConfig.Normalized(Printer()), CancellationToken.None, port);
        Assert.Equal(new BambuTestResult(false, "refused", null), r);
    }

    [Fact]
    public async Task TheMonitorReadsReportsFromThePinnedPrinterOnly()
    {
        using var cert = MqttTestBroker.Certificate(Serial);
        using var printer = await MqttTestBroker.StartAsync(cert, user: "bblp", password: Code);
        var store = Store(new BambuConfig { Enabled = true, Printers = [Printer(MqttTestBroker.Fingerprint(cert))] });
        using var monitor = new BambuMonitor(store, NullLogger<BambuMonitor>.Instance, printer.Port, TimeSpan.FromMilliseconds(200));
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Until(() => monitor.Snapshot()[0].State == MqttConnection.Connected);
            // it asked for a full report, and published nothing else
            await Until(() => { lock (printer.Published) return printer.Published.Count > 0; });
            lock (printer.Published)
            {
                var (_, topic, payload, _, _) = Assert.Single(printer.Published);
                Assert.Equal($"device/{Serial}/request", topic);
                Assert.Contains("\"pushall\"", payload);
            }
            await printer.Publish($"device/{Serial}/report", """{"print":{"gcode_state":"RUNNING","mc_percent":42,"mc_remaining_time":97}}""");
            await printer.Publish($"device/OTHER/report", """{"print":{"mc_percent":99}}""");
            await Until(() => monitor.Snapshot()[0].Job?.Percent == 42);
            var s = monitor.Snapshot()[0];
            Assert.Equal(("X2D", "RUNNING", 97), (s.Name, s.Job!.Status, s.Job.RemainingMin));
            Assert.NotNull(s.Updated);
            // what the phone gets names neither the address, the serial number nor the code
            var phone = JsonSerializer.Serialize(monitor.Snapshot(), ConfigStore.WriteOpts);
            Assert.DoesNotContain(Serial, phone);
            Assert.DoesNotContain(Code, phone);
            Assert.DoesNotContain(Host, phone);
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task AnotherCertificateIsRefused()
    {
        using var cert = MqttTestBroker.Certificate(Serial);
        using var impostor = MqttTestBroker.Certificate(Serial);
        using var printer = await MqttTestBroker.StartAsync(impostor, user: "bblp", password: Code);
        var store = Store(new BambuConfig { Enabled = true, Printers = [Printer(MqttTestBroker.Fingerprint(cert))] });
        using var monitor = new BambuMonitor(store, NullLogger<BambuMonitor>.Instance, printer.Port, TimeSpan.FromMilliseconds(200));
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Until(() => monitor.Snapshot()[0].State == MqttConnection.Error);
            // told apart from other failures of the secure connection: the card says the certificate changed
            Assert.Equal("pinChanged", monitor.Snapshot()[0].ErrorKind);
            Assert.Empty(printer.Logins); // the code never went to it
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public void OnlyThePrintersAWidgetShowsAreConnected()
    {
        AgentConfig Cfg(bool shown, string printer = "", bool pageEnabled = true)
        {
            var path = Path.Combine(_dir, $"{Guid.NewGuid():N}.json");
            var two = new BambuConfig { Enabled = true, Printers = [Printer(), new() { Name = "A1", Host = "127.0.0.2", Serial = "03919A000000000", AccessCode = Code }] };
            File.WriteAllText(path, Settings(two, shown, printer, pageEnabled));
            return new ConfigStore(path).Get();
        }
        Assert.Empty(BambuMonitor.Shown(Cfg(shown: false)));
        Assert.Empty(BambuMonitor.Shown(Cfg(shown: true, pageEnabled: false)));
        Assert.Equal(["X2D", "A1"], BambuMonitor.Shown(Cfg(shown: true)).Select(p => p.Name));
        Assert.Equal(["A1"], BambuMonitor.Shown(Cfg(shown: true, printer: " a1 ")).Select(p => p.Name));
    }

    [Fact]
    public async Task NoWidgetNoConnection()
    {
        using var cert = MqttTestBroker.Certificate(Serial);
        using var printer = await MqttTestBroker.StartAsync(cert, user: "bblp", password: Code);
        var bambu = new BambuConfig { Enabled = true, Printers = [Printer(MqttTestBroker.Fingerprint(cert))] };
        var store = Store(bambu, shown: false);
        using var monitor = new BambuMonitor(store, NullLogger<BambuMonitor>.Instance, printer.Port, TimeSpan.FromMilliseconds(200));
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(2500); // more than one round of the supervisor
            Assert.Equal(MqttConnection.Off, monitor.Snapshot()[0].State);
            lock (printer.Logins) Assert.Empty(printer.Logins);
            // a widget added connects it; the widget removed closes it again
            Assert.Null(store.Save(Settings(bambu, shown: true)));
            await Until(() => monitor.Snapshot()[0].State == MqttConnection.Connected);
            Assert.Null(store.Save(Settings(bambu, shown: false)));
            await Until(() => monitor.Snapshot()[0].State == MqttConnection.Off);
            await Until(() => printer.ClientCount().GetAwaiter().GetResult() == 0); // the connection is closed, not only hidden
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task TestWithAPinRefusesAChangedCertificateAndPinsNothing()
    {
        using var cert = MqttTestBroker.Certificate(Serial);
        using var renewed = MqttTestBroker.Certificate(Serial);
        using var printer = await MqttTestBroker.StartAsync(renewed, user: "bblp", password: Code);
        var r = await BambuMonitor.TestAsync(BambuConfig.Normalized(Printer(MqttTestBroker.Fingerprint(cert))), CancellationToken.None, printer.Port);
        // refused before the login: the page shows the new fingerprint and pins it only when the user says so
        Assert.Equal(new BambuTestResult(false, "pinChanged", MqttTestBroker.Fingerprint(renewed)), r);
        lock (printer.Logins) Assert.Empty(printer.Logins);
        var same = await BambuMonitor.TestAsync(BambuConfig.Normalized(Printer(MqttTestBroker.Fingerprint(renewed))), CancellationToken.None, printer.Port);
        Assert.Equal(new BambuTestResult(true, null, MqttTestBroker.Fingerprint(renewed)), same);
    }

    [Fact]
    public async Task AFailedSecureConnectionThatIsNotAnotherCertificateIsNotPinChanged()
    {
        using var cert = MqttTestBroker.Certificate(Serial);
        using var plain = await MqttTestBroker.StartAsync(user: "bblp", password: Code); // no TLS at all on that port
        var store = Store(new BambuConfig { Enabled = true, Printers = [Printer(MqttTestBroker.Fingerprint(cert))] });
        using var monitor = new BambuMonitor(store, NullLogger<BambuMonitor>.Instance, plain.Port, TimeSpan.FromMilliseconds(200));
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Until(() => monitor.Snapshot()[0].State == MqttConnection.Error);
            Assert.NotEqual("pinChanged", monitor.Snapshot()[0].ErrorKind);
            lock (plain.Logins) Assert.Empty(plain.Logins);
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task APrinterThatDropsEachConnectionAtOnceIsAskedLessAndLessOften()
    {
        using var cert = MqttTestBroker.Certificate(Serial);
        using var printer = await MqttTestBroker.StartAsync(cert, user: "bblp", password: Code);
        printer.DropAfterPublish = true; // it takes the pushall, then closes the connection
        var store = Store(new BambuConfig { Enabled = true, Printers = [Printer(MqttTestBroker.Fingerprint(cert))] });
        // waits of 0.2, 0.4, 0.8 and 1.6 s: at most five connections in 4 s. Were the wait reset by each connection that
        // opened, it would stay at 0.2 s, and the printer would be asked a dozen times or more
        using var monitor = new BambuMonitor(store, NullLogger<BambuMonitor>.Instance, printer.Port, TimeSpan.FromMilliseconds(200));
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Until(() => { lock (printer.Published) return printer.Published.Count > 0; });
            await Task.Delay(4000);
            int asked;
            lock (printer.Published) asked = printer.Published.Count;
            Assert.InRange(asked, 2, 6);
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task ARefusedReportTopicIsNotConnected()
    {
        using var cert = MqttTestBroker.Certificate(Serial);
        using var printer = await MqttTestBroker.StartAsync(cert, user: "bblp", password: Code);
        printer.DenySubscriptions = true; // what a printer does for another serial number
        var store = Store(new BambuConfig { Enabled = true, Printers = [Printer(MqttTestBroker.Fingerprint(cert))] });
        using var monitor = new BambuMonitor(store, NullLogger<BambuMonitor>.Instance, printer.Port, TimeSpan.FromMilliseconds(200));
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Until(() => monitor.Snapshot()[0].State == MqttConnection.Error);
            Assert.Equal("config", monitor.Snapshot()[0].ErrorKind);
            lock (printer.Published) Assert.Empty(printer.Published); // and no pushall
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task NoPinNoConnection()
    {
        using var cert = MqttTestBroker.Certificate(Serial);
        using var printer = await MqttTestBroker.StartAsync(cert, user: "bblp", password: Code);
        var store = Store(new BambuConfig { Enabled = true, Printers = [Printer()] });
        using var monitor = new BambuMonitor(store, NullLogger<BambuMonitor>.Instance, printer.Port, TimeSpan.FromMilliseconds(200));
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Until(() => monitor.Snapshot()[0].State == MqttConnection.Error);
            Assert.Equal("config", monitor.Snapshot()[0].ErrorKind);
            Assert.Empty(printer.Logins);
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    private static async Task Until(Func<bool> done, int seconds = 30)
    {
        for (var i = 0; i < seconds * 20; i++)
        {
            if (done()) return;
            await Task.Delay(50);
        }
        Assert.Fail("timed out");
    }
}
