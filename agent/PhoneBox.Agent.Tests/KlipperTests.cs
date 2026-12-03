using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

/// <summary>
/// The Klipper printer widget: Moonraker's answers (saved from a Snapmaker U1 during a print) become the job the phone gets,
/// a printer is asked only while a widget shows it, and the address and the API key never reach the phone.
/// </summary>
public sealed class KlipperTests : IDisposable
{
    private static readonly string[] U1Extruders = ["extruder", "extruder1", "extruder2", "extruder3"];
    private readonly string _configPath = Path.Combine(Path.GetTempPath(), $"phonebox-klipper-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        try { File.Delete(_configPath); } catch (IOException) { }
    }

    private static JsonElement U1Status()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "klipper-u1.json"));
        return JsonDocument.Parse(text).RootElement.GetProperty("result").GetProperty("status").Clone();
    }

    [Fact(DisplayName = "A Snapmaker U1 print: state, progress, layer, file, bed, chamber and the four tool heads with their filament")]
    public void ParsesTheU1()
    {
        var job = KlipperReport.Parse(U1Status(), U1Extruders, "temperature_sensor cavity", new KlipperFileInfo(20379, 208), now: 1000)!;
        Assert.Equal("printing", job.Status);
        Assert.Equal(11, job.Percent); // the slicer's own M73 progress, not the file position (6 %)
        Assert.Equal(18, job.Layer);
        Assert.Equal(208, job.Layers);
        Assert.Equal("Christmas Tree Keychain - Birlesik_PLA_5h40m", job.File); // no ".gcode", no folders
        Assert.Equal(36, job.Bed);
        Assert.Equal(35, job.BedTarget);
        Assert.Equal(34, job.Chamber);
        Assert.Null(job.Message);
        Assert.Equal(4, job.Tools.Count);
        Assert.Equal([0, 1, 2, 3], job.Tools.Select(t => t.Index));
        Assert.Equal(["#39FF14", "#6F4C2F", "#E72F1D", "#FFFFFF"], job.Tools.Select(t => t.Color));
        Assert.All(job.Tools, t => Assert.Equal("PLA", t.Material));
        Assert.Equal([false, true, false, false], job.Tools.Select(t => t.Active)); // toolhead.extruder is extruder1
        Assert.Equal(220, job.Tools[1].Temp);
        Assert.Equal(220, job.Tools[1].Target);
        Assert.Equal(1000, job.RemainingAt);
    }

    [Fact(DisplayName = "A tool head without a temperature is left out, and the others keep their numbers and filaments")]
    public void ToolHeadsKeepTheirNumbers()
    {
        var status = JsonNode.Parse(U1Status().GetRawText())!.AsObject();
        status["extruder1"]!.AsObject().Remove("temperature");
        var job = KlipperReport.Parse(JsonDocument.Parse(status.ToJsonString()).RootElement, U1Extruders, null, null, 0)!;
        Assert.Equal([0, 2, 3], job.Tools.Select(t => t.Index));
        Assert.Equal(["#39FF14", "#E72F1D", "#FFFFFF"], job.Tools.Select(t => t.Color));
        // a printer with a gap in its names (extruder, extruder2) numbers the heads by name
        Assert.Equal(["extruder", "extruder2"], KlipperReport.Pick(["extruder2", "heater_bed", "extruder"]).Extruders);
        Assert.Equal(2, KlipperReport.ToolNumber("extruder2"));
    }

    [Fact(DisplayName = "The time left starts from the slicer's estimate and leans on the real pace as the print goes on")]
    public void TimeLeftBlendsSlicerAndPace()
    {
        var job = KlipperReport.Parse(U1Status(), U1Extruders, null, new KlipperFileInfo(20379, null), 0)!;
        // 11 % after 2909 s: the slicer says 20379 − 2909 s, the pace 2909 × 0.89 / 0.11
        var slicer = 20379 - 2909.4;
        var pace = 2909.4 * 0.89 / 0.11;
        Assert.Equal(Math.Round(0.89 * slicer + 0.11 * pace), job.RemainingSec);
        // without the file's metadata (printed from elsewhere) the pace alone
        var noFile = KlipperReport.Parse(U1Status(), U1Extruders, null, null, 0)!;
        Assert.Equal(Math.Round(pace), noFile.RemainingSec);
    }

    [Fact(DisplayName = "Finished, idle and stopped printers have no time left; Klipper not ready says why")]
    public void StatesWithoutTimeLeft()
    {
        var done = Status("""{"print_stats":{"state":"complete","filename":"a/b/clip.gcode","print_duration":100},"display_status":{"progress":1}}""");
        var job = KlipperReport.Parse(done, ["extruder"], null, new KlipperFileInfo(100, 10), 0)!;
        Assert.Equal("complete", job.Status);
        Assert.Null(job.RemainingSec);
        Assert.Equal("clip", job.File);
        Assert.Equal(10, job.Layers); // from the file when Klipper has no layer info

        var shutdown = Status("""{"webhooks":{"state":"shutdown","state_message":"MCU 'e0' shutdown: Timer too close"},"print_stats":{"state":"printing"}}""");
        var down = KlipperReport.Parse(shutdown, [], null, null, 0)!;
        Assert.Equal("shutdown", down.Status);
        Assert.Equal("MCU 'e0' shutdown: Timer too close", down.Message);
        Assert.Null(down.RemainingSec);
    }

    [Fact(DisplayName = "Malformed answers give no job or leave the odd field out")]
    public void MalformedAnswers()
    {
        Assert.Null(KlipperReport.Parse(JsonDocument.Parse("[]").RootElement, [], null, null, 0));
        var odd = KlipperReport.Parse(Status("""{"print_stats":{"state":7,"print_duration":"x"},"heater_bed":{"temperature":1e300},"print_task_config":{"filament_color_rgba":["<script>","zz"]},"extruder":{"temperature":20}}"""), ["extruder"], null, null, 0)!;
        Assert.Equal("standby", odd.Status);
        Assert.Null(odd.Bed);
        Assert.Null(odd.Tools.Single().Color);
    }

    [Theory(DisplayName = "Only addresses on the local network are a printer's")]
    [InlineData("192.168.1.35", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("169.254.10.1", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd12:3456::1", true)]
    [InlineData("::ffff:192.168.1.35", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("100.64.1.2", false)]
    [InlineData("64:ff9b::808:808", false)]
    [InlineData("2001:4860::8888", false)]
    [InlineData("224.0.0.251", false)]
    [InlineData("0.0.0.0", false)]
    public void LocalAddresses(string address, bool local) => Assert.Equal(local, KlipperConfig.IsLocal(IPAddress.Parse(address)));

    [Fact(DisplayName = "The tool heads come in order and the U1's cavity is its chamber")]
    public void PicksObjects()
    {
        var (extruders, chamber) = KlipperReport.Pick(["extruder3", "extruder_offset_calibration", "extruder", "extruder10", "extruder1", "temperature_sensor mcu", "temperature_sensor cavity", "tmc2209 extruder2"]);
        Assert.Equal(["extruder", "extruder1", "extruder3", "extruder10"], extruders);
        Assert.Equal("temperature_sensor cavity", chamber);
        Assert.Equal("heater_generic chamber_heater", KlipperReport.Pick(["extruder", "heater_generic chamber_heater"]).Chamber);
        Assert.Null(KlipperReport.Pick(["extruder", "temperature_sensor raspberry_pi"]).Chamber);
    }

    [Fact(DisplayName = "Printers are local only, named uniquely, at most four, and the API key is write-only")]
    public void ConfigRules()
    {
        var c = KlipperConfig.Normalized(new KlipperConfig
        {
            Enabled = true,
            Printers = [
                new() { Name = "U1", Host = "192.168.1.35", ApiKey = " key " },
                new() { Name = "Cloud", Host = "8.8.8.8" }, // an internet address is never a printer here
                new() { Name = "NAT64", Host = "64:ff9b::808:808" }, // nor one that reaches it through NAT64
                new() { Name = "CGNAT", Host = "100.64.1.2" }, // nor the carrier's side of a NAT
                new() { Name = "U1", Host = "192.168.1.36", Port = 99999 },
                new() { Host = "voron.local", Port = 80 },
                new() { Name = "Bad", Host = "http://x/y" },
                new() { Name = "5", Host = "10.0.0.5" }, new() { Name = "6", Host = "10.0.0.6" },
            ],
        });
        Assert.Equal(["U1", "U1 2", "Printer", "5"], c.Printers.Select(p => p.Name));
        Assert.Equal("key", c.Printers[0].ApiKey);
        Assert.Equal(7125, c.Printers[1].Port);

        var json = JsonSerializer.SerializeToNode(new { klipper = c }, ConfigStore.WriteOpts)!.AsObject();
        KlipperConfig.Redact(json);
        Assert.DoesNotContain("\"key\"", json.ToJsonString());
        Assert.True(json["klipper"]!["printers"]![0]!["apiKeySet"]!.GetValue<bool>());

        // a save without the key keeps it for the same printer, never for a changed address
        var proposed = new AgentConfig { Klipper = new() { Printers = [new() { Name = "U1", Host = "192.168.1.35" }, new() { Name = "U1 2", Host = "192.168.1.99" }] } };
        Assert.True(KlipperConfig.KeepApiKeys(proposed, c));
        Assert.Equal("key", proposed.Klipper.Printers[0].ApiKey);
        Assert.Null(proposed.Klipper.Printers[1].ApiKey);
    }

    [Fact]
    public void ANumberedNameFitsAndStaysOnTheNextSave()
    {
        var long40 = new string('U', 40);
        var c = KlipperConfig.Normalized(new KlipperConfig { Printers = [new() { Name = long40, Host = "10.0.0.1" }, new() { Name = long40, Host = "10.0.0.2" }] });
        var second = c.Printers[1].Name!;
        Assert.EndsWith(" 2", second);
        Assert.True(second.Length <= KlipperConfig.MaxName);
        // the first printer removed: the numbered name is kept as it is, so a widget that saved it still finds it
        var later = KlipperConfig.Normalized(new KlipperConfig { Printers = [new() { Name = second, Host = "10.0.0.2" }] });
        Assert.Equal(second, later.Printers[0].Name);
    }

    [Fact]
    public void ARenamedPrinterNeverTakesAnotherPrintersName()
    {
        // "Spare" renamed to "Desk": it becomes "Desk 3", and the printer already called "Desk 2" keeps its name
        var c = KlipperConfig.Normalized(new KlipperConfig
        {
            Printers = [new() { Name = "Desk", Host = "10.0.0.1" }, new() { Name = "Desk", Host = "10.0.0.2" }, new() { Name = "Desk 2", Host = "10.0.0.3" }],
        });
        Assert.Equal(["Desk", "Desk 3", "Desk 2"], c.Printers.Select(p => p.Name));
    }

    [Fact]
    public void ANameCutOnASpaceEndsWithoutIt()
    {
        var c = KlipperConfig.Normalized(new KlipperConfig { Printers = [new() { Name = new string('A', 39) + " B", Host = "10.0.0.1" }] });
        Assert.Equal(new string('A', 39), c.Printers[0].Name);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    [InlineData("1", false)]
    [InlineData("\"yes\"", false)]
    public void OnlyTrueTurnsThePrintersOn(string value, bool enabled)
    {
        var c = JsonSerializer.Deserialize<KlipperConfig>("{\"enabled\": " + value + "}", new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(enabled, c.Enabled);
    }

    [Fact]
    public void AnM73ProgressOfZeroIsZero()
    {
        // display_status reports the slicer's M73 P0; the file position is already 4 %
        var status = JsonDocument.Parse("{\"print_stats\":{\"state\":\"printing\"},\"display_status\":{\"progress\":0},\"virtual_sdcard\":{\"progress\":0.04}}").RootElement.Clone();
        Assert.Equal(0, KlipperReport.Parse(status, [], null, null, now: 1000)!.Percent);
        // without display_status the file position is the progress
        var bare = JsonDocument.Parse("{\"print_stats\":{\"state\":\"printing\"},\"virtual_sdcard\":{\"progress\":0.04}}").RootElement.Clone();
        Assert.Equal(4, KlipperReport.Parse(bare, [], null, null, now: 1000)!.Percent);
    }

    [Fact]
    public void TwoPrintersAtOneAddressEachTestWithTheirOwnKey()
    {
        var stored = KlipperConfig.Normalized(new KlipperConfig
        {
            Printers = [new() { Name = "Left", Host = "10.0.0.5", Port = 7125 }, new() { Name = "Right", Host = "10.0.0.5", Port = 7125, ApiKey = "right-key" }],
        });
        Assert.Equal("right-key", KlipperConfig.ForTest(new KlipperPrinter { Name = "Right", Host = "10.0.0.5", Port = 7125 }, stored)!.ApiKey);
        Assert.Null(KlipperConfig.ForTest(new KlipperPrinter { Name = "Left", Host = "10.0.0.5", Port = 7125 }, stored)!.ApiKey);
        // a name that matches none falls back to the address, as before
        Assert.Null(KlipperConfig.ForTest(new KlipperPrinter { Name = "Other", Host = "10.0.0.5", Port = 7125 }, stored)!.ApiKey);
    }

    [Fact(DisplayName = "Only /api/klipper is reachable from the phone; the test stays on this computer")]
    public void LanAllowList()
    {
        Assert.True(Lan.AllowedOverLan(new PathString("/api/klipper")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/klipper/test")));
    }

    [Fact(DisplayName = "A printer is asked only while a widget shows it, with its key, and the phone never gets the address or the key")]
    public async Task PollsOnlyWhileShown()
    {
        await using var moonraker = new FakeMoonraker("secret-key");
        var store = new ConfigStore(_configPath);
        string Config(bool widget) => $$"""
            { "klipper": { "enabled": true, "printers": [ { "name": "U1", "host": "127.0.0.1", "port": {{moonraker.Port}}, "apiKey": "secret-key" } ] },
              "pages": [ { "id": "p", "title": "P", "widgets": [ {{(widget ? """{ "type": "klipper", "x": 0, "y": 0, "w": 4, "h": 3 }""" : """{ "type": "clock", "x": 0, "y": 0, "w": 4, "h": 3 }""")}} ] } ] }
            """;
        Assert.Null(store.Save(Config(widget: false)));
        var monitor = new KlipperMonitor(store, NullLogger<KlipperMonitor>.Instance)
        {
            PollEvery = TimeSpan.FromMilliseconds(100), ConfigCheck = TimeSpan.FromMilliseconds(50), FirstRetry = TimeSpan.FromMilliseconds(100),
        };
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(400);
            Assert.Empty(moonraker.Paths); // no widget: nothing is asked
            Assert.Equal("off", monitor.Snapshot().Single().State);

            Assert.Null(store.Save(Config(widget: true)));
            await Until(() => monitor.Snapshot().Single().State == "connected");
            var s = monitor.Snapshot().Single();
            Assert.Equal("printing", s.Job!.Status);
            Assert.Equal(4, s.Job.Tools.Count);
            Assert.Contains("/server/files/metadata", moonraker.Paths);
            Assert.All(moonraker.Keys, k => Assert.Equal("secret-key", k));
            Assert.DoesNotContain("/printer/gcode/script", moonraker.Paths); // read-only

            var phone = JsonSerializer.Serialize(new { enabled = true, printers = monitor.Snapshot() });
            Assert.DoesNotContain("127.0.0.1", phone);
            Assert.DoesNotContain("secret-key", phone);
            // the fields the phone gets, and nothing that could carry the address or port
            var fields = JsonNode.Parse(phone)!["printers"]!.AsArray().SelectMany(x => x!.AsObject().Select(kv => kv.Key)).Distinct().Order();
            Assert.Equal(["ErrorKind", "Job", "Name", "State", "Updated"], fields);
            Assert.DoesNotContain("secret-key", JsonSerializer.Serialize(store.Get().ToPublic()));

            // the widget goes away: the printer is no longer asked
            Assert.Null(store.Save(Config(widget: false)));
            await Until(() => monitor.Snapshot().Single().State == "off");
            await Task.Delay(200);
            var count = moonraker.Paths.Count;
            await Task.Delay(400);
            Assert.Equal(count, moonraker.Paths.Count);
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact(DisplayName = "Test reports Klipper's state, a wrong key as auth, and something that is not Moonraker")]
    public async Task TestKinds()
    {
        await using var moonraker = new FakeMoonraker("k");
        var ok = await KlipperMonitor.TestAsync(new KlipperPrinter { Host = "127.0.0.1", Port = moonraker.Port, ApiKey = "k" }, CancellationToken.None);
        Assert.True(ok.Ok);
        Assert.Equal("ready", ok.KlippyState);
        Assert.Equal("v0.9.3", ok.Version);
        var auth = await KlipperMonitor.TestAsync(new KlipperPrinter { Host = "127.0.0.1", Port = moonraker.Port, ApiKey = "wrong" }, CancellationToken.None);
        Assert.Equal("auth", auth.ErrorKind);
        moonraker.NotMoonraker = true;
        var other = await KlipperMonitor.TestAsync(new KlipperPrinter { Host = "127.0.0.1", Port = moonraker.Port, ApiKey = "k" }, CancellationToken.None);
        Assert.Equal("notMoonraker", other.ErrorKind);
        // JSON with a "result" but without Moonraker's own fields is not Moonraker either
        moonraker.NotMoonraker = false;
        moonraker.Body = """{"result":{}}""";
        var empty = await KlipperMonitor.TestAsync(new KlipperPrinter { Host = "127.0.0.1", Port = moonraker.Port, ApiKey = "k" }, CancellationToken.None);
        Assert.False(empty.Ok);
        Assert.Equal("notMoonraker", empty.ErrorKind);
        Assert.Equal("config", (await KlipperMonitor.TestAsync(null, CancellationToken.None)).ErrorKind);
    }

    [Fact]
    public async Task APublicAddressIsRefusedBeforeAnythingIsSent()
    {
        // the literal branch of the guard: no resolver, no socket
        var resolved = 0;
        Task<IPAddress[]> Count(string _, CancellationToken __) { resolved++; return Task.FromResult(Array.Empty<IPAddress>()); }
        await Assert.ThrowsAsync<KlipperMonitor.NotLocalException>(() => KlipperMonitor.LocalAddressesAsync("8.8.8.8", Count, CancellationToken.None));
        Assert.Equal(0, resolved);
        var test = await KlipperMonitor.TestAsync(new KlipperPrinter { Host = "8.8.8.8", Port = 7125, ApiKey = "k" }, CancellationToken.None);
        Assert.False(test.Ok);
        Assert.Equal("notLocal", test.ErrorKind);

        // a name: only its local addresses are used, and with none it is refused
        Task<IPAddress[]> Public(string _, CancellationToken __) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("64:ff9b::808:808") });
        await Assert.ThrowsAsync<KlipperMonitor.NotLocalException>(() => KlipperMonitor.LocalAddressesAsync("printer.test", Public, CancellationToken.None));
        Task<IPAddress[]> Mixed(string _, CancellationToken __) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("192.168.1.40") });
        Assert.Equal([IPAddress.Parse("192.168.1.40")], await KlipperMonitor.LocalAddressesAsync("printer.test", Mixed, CancellationToken.None));
    }

    [Fact]
    public async Task ATestOfATypedPublicAddressSaysWhy()
    {
        var stored = new KlipperConfig();
        Assert.Equal("notLocal", (await KlipperMonitor.TestTypedAsync(new KlipperPrinter { Host = "8.8.8.8" }, stored, CancellationToken.None)).ErrorKind);
        Assert.Equal("notLocal", (await KlipperMonitor.TestTypedAsync(new KlipperPrinter { Host = "2001:4860:4860::8888" }, stored, CancellationToken.None)).ErrorKind);
        Assert.Equal("config", (await KlipperMonitor.TestTypedAsync(new KlipperPrinter { Host = "" }, stored, CancellationToken.None)).ErrorKind);
        Assert.True(KlipperConfig.IsPublicLiteral(" 8.8.8.8 "));
        Assert.False(KlipperConfig.IsPublicLiteral("192.168.1.40"));
        Assert.False(KlipperConfig.IsPublicLiteral("printer.local")); // a name is checked when it connects
    }

    [Fact]
    public async Task APolledNameThatResolvesToAPublicAddressIsNeverAsked()
    {
        // a bare listener counts connections: the request names "printer.test" as its host, which an HTTP prefix on 127.0.0.1
        // refuses on Linux and macOS, and what matters here is only whether the agent connects at all
        using var tcp = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); // closed even when the setup fails
        tcp.Start();
        var port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        var accepted = 0;
        var accepting = Task.Run(async () =>
        {
            while (true)
            {
                try { using var c = await tcp.AcceptTcpClientAsync(); Interlocked.Increment(ref accepted); }
                catch { return; }
            }
        });
        var target = IPAddress.Parse("8.8.8.8");
        var store = new ConfigStore(_configPath);
        Assert.Null(store.Save($$"""
            { "klipper": { "enabled": true, "printers": [ { "name": "U1", "host": "printer.test", "port": {{port}}, "apiKey": "k" } ] },
              "pages": [ { "id": "p", "title": "P", "widgets": [ { "type": "klipper", "x": 0, "y": 0, "w": 4, "h": 3 } ] } ] }
            """));
        using var http = KlipperMonitor.NewClient((_, _) => Task.FromResult(new[] { target }));
        var monitor = new KlipperMonitor(store, NullLogger<KlipperMonitor>.Instance)
        {
            PollEvery = TimeSpan.FromMilliseconds(100), ConfigCheck = TimeSpan.FromMilliseconds(50), FirstRetry = TimeSpan.FromMilliseconds(100),
            Client = http,
        };
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Until(() => monitor.Snapshot().Single() is { State: "error", ErrorKind: "notLocal" });
            await Task.Delay(300);
            Assert.Equal(0, Volatile.Read(ref accepted));

            // the same name on a local address is connected to as usual
            target = IPAddress.Loopback;
            await Until(() => Volatile.Read(ref accepted) > 0);
        }
        finally
        {
            await monitor.StopAsync(CancellationToken.None);
            tcp.Stop();
            await accepting;
        }
    }

    [Fact]
    public async Task AFailedMetadataReadIsAskedAgainDuringThePrint()
    {
        await using var moonraker = new FakeMoonraker("k") { MetadataFailures = 1 };
        var store = new ConfigStore(_configPath);
        Assert.Null(store.Save($$"""
            { "klipper": { "enabled": true, "printers": [ { "name": "U1", "host": "127.0.0.1", "port": {{moonraker.Port}}, "apiKey": "k" } ] },
              "pages": [ { "id": "p", "title": "P", "widgets": [ { "type": "klipper", "x": 0, "y": 0, "w": 4, "h": 3 } ] } ] }
            """));
        var monitor = new KlipperMonitor(store, NullLogger<KlipperMonitor>.Instance)
        {
            PollEvery = TimeSpan.FromMilliseconds(100), ConfigCheck = TimeSpan.FromMilliseconds(50), FirstRetry = TimeSpan.FromMilliseconds(100),
            MetadataRetry = TimeSpan.FromMilliseconds(200),
        };
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            // the first read answers 500; the same file's metadata is asked again, and only until it is read
            await Until(() => moonraker.Paths.Count(x => x == "/server/files/metadata") >= 2);
            await Task.Delay(600);
            Assert.Equal(2, moonraker.Paths.Count(x => x == "/server/files/metadata"));
            Assert.Equal("connected", monitor.Snapshot().Single().State);
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task AnAnswerOverOneMegabyteIsNotRead()
    {
        await using var moonraker = new FakeMoonraker("k");
        moonraker.Body = """{"result":{"klippy_state":"ready","moonraker_version":"v0.9.3","pad":"__PAD__"}}""".Replace("__PAD__", new string('x', KlipperMonitor.MaxBodyBytes));
        var big = await KlipperMonitor.TestAsync(new KlipperPrinter { Host = "127.0.0.1", Port = moonraker.Port, ApiKey = "k" }, CancellationToken.None);
        Assert.False(big.Ok);
        moonraker.Body = """{"result":{"klippy_state":"ready","moonraker_version":"v0.9.3","pad":"__PAD__"}}""".Replace("__PAD__", new string('x', KlipperMonitor.MaxBodyBytes - 200));
        Assert.True((await KlipperMonitor.TestAsync(new KlipperPrinter { Host = "127.0.0.1", Port = moonraker.Port, ApiKey = "k" }, CancellationToken.None)).Ok);
    }

    private static JsonElement Status(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition());
    }

    /// <summary>Moonraker as a Snapmaker U1 answers it, on loopback, from the saved fixture.</summary>
    private sealed class FakeMoonraker : IAsyncDisposable
    {
        private readonly HttpListener _server = TestPorts.Listen();
        private readonly string _key;
        private readonly Task _loop;
        public readonly ConcurrentQueue<string> PathsQueue = new();
        public readonly ConcurrentQueue<string?> KeysQueue = new();
        public volatile bool NotMoonraker;
        public volatile string? Body; // answer this to everything, when set
        public int MetadataFailures; // answer this many metadata reads with a server error first
        public List<string> Paths => [.. PathsQueue];
        public List<string?> Keys => [.. KeysQueue];
        public int Port => new Uri(_server.Prefixes.Single()).Port;

        public FakeMoonraker(string key)
        {
            _key = key;
            _loop = Task.Run(Serve);
        }

        private async Task Serve()
        {
            var status = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "klipper-u1.json"));
            while (_server.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _server.GetContextAsync(); } catch { return; }
                var path = ctx.Request.Url!.AbsolutePath;
                PathsQueue.Enqueue(path);
                KeysQueue.Enqueue(ctx.Request.Headers["X-Api-Key"]);
                string body;
                if (ctx.Request.Headers["X-Api-Key"] != _key) { ctx.Response.StatusCode = 401; body = """{"error":{"code":401}}"""; }
                else if (NotMoonraker) body = "<html>router</html>";
                else if (Body is { } fixedBody) body = fixedBody;
                else if (path == "/server/files/metadata" && Interlocked.Decrement(ref MetadataFailures) >= 0) { ctx.Response.StatusCode = 500; body = """{"error":{"code":500}}"""; }
                else body = path switch
                {
                    "/server/info" => """{"result":{"klippy_connected":true,"klippy_state":"ready","moonraker_version":"v0.9.3"}}""",
                    "/printer/objects/list" => """{"result":{"objects":["webhooks","print_stats","toolhead","extruder","extruder1","extruder2","extruder3","heater_bed","temperature_sensor cavity","print_task_config"]}}""",
                    "/printer/objects/query" => status,
                    "/server/files/metadata" => """{"result":{"estimated_time":20379,"layer_count":208,"slicer":"SnapmakerOrca"}}""",
                    _ => """{"error":{"code":404}}""",
                };
                var bytes = Encoding.UTF8.GetBytes(body);
                ctx.Response.ContentType = "application/json";
                try { await ctx.Response.OutputStream.WriteAsync(bytes); ctx.Response.Close(); } catch { }
            }
        }

        public async ValueTask DisposeAsync()
        {
            // Close() alone, not Stop() first: Stop() then Dispose() binds the port again on macOS and can throw "Address
            // already in use" (as in MonitorAuditTests); whatever teardown still throws is not the test's business
            try { _server.Close(); } catch (HttpListenerException) { }
            try { await _loop; } catch { }
        }
    }
}
