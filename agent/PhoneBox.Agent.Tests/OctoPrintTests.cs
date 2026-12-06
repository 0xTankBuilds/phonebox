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
/// The OctoPrint printer widget: OctoPrint's /api/job and /api/printer answers become the job the phone gets (in the Klipper
/// printer widget's shape), a printer is asked only while a widget shows it, and the address and the API key never reach
/// the phone.
/// </summary>
public sealed class OctoPrintTests : IDisposable
{
    private readonly string _configPath = Path.Combine(Path.GetTempPath(), $"phonebox-octoprint-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        try { File.Delete(_configPath); } catch (IOException) { }
    }

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact(DisplayName = "A print on OctoPi: state, progress, OctoPrint's time left, file, nozzle and bed; no chamber when it has none")]
    public void ParsesAPrint()
    {
        var job = OctoPrintReport.Parse(Json(Fixture("octoprint-job.json")), Json(Fixture("octoprint-printer.json")), now: 1000)!;
        Assert.Equal("printing", job.Status);
        Assert.Equal(42, job.Percent);
        Assert.Equal(4890, job.RemainingSec); // OctoPrint's own estimate
        Assert.Equal(1000, job.RemainingAt);
        Assert.Equal(3640, job.ElapsedSec);
        Assert.Equal("Benchy_0.2mm_PLA_2h22m", job.File); // no ".gcode", no folders
        Assert.Null(job.Layer);
        Assert.Null(job.Layers);
        Assert.Equal(59.8, job.Bed);
        Assert.Equal(60, job.BedTarget);
        Assert.Null(job.Chamber); // "actual": null
        var tool = Assert.Single(job.Tools);
        Assert.Equal(0, tool.Index);
        Assert.Equal(215, tool.Temp);
        Assert.Equal(215, tool.Target);
        Assert.Null(job.Message);
    }

    [Theory]
    [InlineData("Printing", 50.0, true, "printing")]
    [InlineData("Printing from SD", 50.0, true, "printing")]
    [InlineData("Starting print from SD", 0.0, true, "printing")]
    [InlineData("Finishing", 100.0, true, "printing")]
    [InlineData("Pausing", 50.0, true, "paused")]
    [InlineData("Paused", 50.0, true, "paused")]
    [InlineData("Cancelling", 50.0, true, "cancelled")]
    [InlineData("Operational", 100.0, true, "complete")] // OctoPrint keeps the finished job at 100 %
    [InlineData("Operational", 37.0, true, "standby")] // a cancelled job, back to idle
    [InlineData("Operational", null, false, "standby")]
    [InlineData("Error: Thermal Runaway", null, true, "error")]
    [InlineData("Offline after error", null, false, "error")]
    [InlineData("Offline", null, false, "offline")]
    [InlineData("Detecting serial connection", null, false, "offline")]
    [InlineData(null, null, false, "offline")]
    public void MapsTheStates(string? state, double? completion, bool hasFile, string expected) =>
        Assert.Equal(expected, OctoPrintReport.Status(state, completion, hasFile));

    [Fact(DisplayName = "Without OctoPrint's estimate the time left comes from the pace; a paused print keeps it; an error says why")]
    public void TimeLeftAndErrors()
    {
        var pace = OctoPrintReport.Parse(Json("""{"state":"Printing","job":{"file":{"name":"a.gcode"}},"progress":{"completion":25,"printTime":600,"printTimeLeft":null}}"""), null, 5)!;
        Assert.Equal(1800, pace.RemainingSec);
        Assert.Empty(pace.Tools); // the printer answered 409: no temperatures, no failure
        var paused = OctoPrintReport.Parse(Json("""{"state":"Paused","job":{"file":{"name":"a.gcode"}},"progress":{"completion":25,"printTime":600,"printTimeLeft":900}}"""), null, 5)!;
        Assert.Equal("paused", paused.Status);
        Assert.Equal(900, paused.RemainingSec);
        var idle = OctoPrintReport.Parse(Json("""{"state":"Operational","job":{"file":{"name":null}},"progress":{"completion":null,"printTime":null,"printTimeLeft":null}}"""), null, 5)!;
        Assert.Equal("standby", idle.Status);
        Assert.Null(idle.Percent);
        Assert.Null(idle.RemainingSec);
        var error = OctoPrintReport.Parse(Json("""{"state":"Error: Heating failed","error":"Heating failed, system stopped! Heater_ID: 0"}"""), null, 5)!;
        Assert.Equal("error", error.Status);
        Assert.Equal("Heating failed, system stopped! Heater_ID: 0", error.Message);
        Assert.Null(OctoPrintReport.Parse(Json("[]"), null, 5));
    }

    [Fact(DisplayName = "Two tool heads come in order with their numbers")]
    public void ToolHeads()
    {
        var printer = Json("""{"temperature":{"tool1":{"actual":180.04,"target":0},"tool0":{"actual":210.5,"target":210},"tool9":{"actual":20},"toolx":{"actual":1},"bed":{"actual":55,"target":55},"chamber":{"actual":31.2,"target":null}}}""");
        var job = OctoPrintReport.Parse(Json("""{"state":"Printing","progress":{"completion":3}}"""), printer, 5)!;
        Assert.Equal([0, 1], job.Tools.Select(t => t.Index));
        Assert.Equal([210.5, 180], job.Tools.Select(t => t.Temp!.Value));
        Assert.Equal(31.2, job.Chamber);
    }

    [Fact(DisplayName = "Printers are local only, named uniquely, at most four, and the API key is write-only")]
    public void ConfigRules()
    {
        var c = OctoPrintConfig.Normalized(new OctoPrintConfig
        {
            Enabled = true,
            Printers = [
                new() { Name = "Ender", Host = "192.168.1.40", ApiKey = " key " },
                new() { Name = "Cloud", Host = "8.8.8.8" },
                new() { Name = "Ender", Host = "192.168.1.41", Port = 99999 },
                new() { Host = "octopi.local", Port = 5000 },
                new() { Name = "5", Host = "10.0.0.5" }, new() { Name = "6", Host = "10.0.0.6" },
            ],
        });
        Assert.Equal(["Ender", "Ender 2", "Printer", "5"], c.Printers.Select(p => p.Name));
        Assert.Equal("key", c.Printers[0].ApiKey);
        Assert.Equal(80, c.Printers[1].Port);
        Assert.Equal(5000, c.Printers[2].Port);

        var json = JsonSerializer.SerializeToNode(new { octoPrint = c }, ConfigStore.WriteOpts)!.AsObject();
        OctoPrintConfig.Redact(json);
        Assert.DoesNotContain("\"key\"", json.ToJsonString());
        Assert.True(json["octoPrint"]!["printers"]![0]!["apiKeySet"]!.GetValue<bool>());

        // a save without the key keeps it for the same printer, never for a changed address
        var proposed = new AgentConfig { OctoPrint = new() { Printers = [new() { Name = "Ender", Host = "192.168.1.40" }, new() { Name = "Ender 2", Host = "192.168.1.99" }] } };
        Assert.True(OctoPrintConfig.KeepApiKeys(proposed, c));
        Assert.Equal("key", proposed.OctoPrint.Printers[0].ApiKey);
        Assert.Null(proposed.OctoPrint.Printers[1].ApiKey);
        Assert.True(ConfigStore.KeepWriteOnly(new AgentConfig { OctoPrint = new() { Printers = [new() { Name = "Ender", Host = "192.168.1.40" }] } }, new AgentConfig { OctoPrint = c }));
    }

    [Fact(DisplayName = "The settings file's section is \"octoPrint\" and is off unless it says true")]
    public void SavedSection()
    {
        var store = new ConfigStore(_configPath);
        Assert.False(store.Get().OctoPrint.Enabled);
        Assert.Null(store.Save("""{ "octoPrint": { "enabled": true, "printers": [ { "name": "Ender", "host": "192.168.1.40", "apiKey": "k" } ] } }"""));
        Assert.True(store.Get().OctoPrint.Configured);
        Assert.Equal("k", store.Get().OctoPrint.Printers.Single().ApiKey);
        Assert.DoesNotContain("\"k\"", JsonSerializer.Serialize(store.Get().ToPublic()));
    }

    [Fact(DisplayName = "Only /api/octoprint is reachable from the phone; the test stays on this computer")]
    public void LanAllowList()
    {
        Assert.True(Lan.AllowedOverLan(new PathString("/api/octoprint")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/octoprint/test")));
    }

    [Fact]
    public async Task ATestOfATypedPublicAddressSaysWhy()
    {
        var stored = new OctoPrintConfig();
        Assert.Equal("notLocal", (await OctoPrintMonitor.TestTypedAsync(new OctoPrintPrinter { Host = "8.8.8.8", ApiKey = "k" }, stored, CancellationToken.None)).ErrorKind);
        Assert.Equal("config", (await OctoPrintMonitor.TestTypedAsync(new OctoPrintPrinter { Host = "" }, stored, CancellationToken.None)).ErrorKind);
        Assert.Equal("auth", (await OctoPrintMonitor.TestTypedAsync(new OctoPrintPrinter { Host = "192.168.1.40" }, stored, CancellationToken.None)).ErrorKind); // no key at all
    }

    [Fact(DisplayName = "Test reports OctoPrint's version and state, a wrong key as auth, and something that is not OctoPrint")]
    public async Task TestKinds()
    {
        await using var octo = new FakeOctoPrint("k");
        var ok = await OctoPrintMonitor.TestAsync(new OctoPrintPrinter { Host = "127.0.0.1", Port = octo.Port, ApiKey = "k" }, CancellationToken.None);
        Assert.True(ok.Ok);
        Assert.Equal("1.10.3", ok.Version);
        Assert.Equal("Printing", ok.State);
        var auth = await OctoPrintMonitor.TestAsync(new OctoPrintPrinter { Host = "127.0.0.1", Port = octo.Port, ApiKey = "wrong" }, CancellationToken.None);
        Assert.Equal("auth", auth.ErrorKind);
        octo.Body = "<html>router</html>";
        Assert.Equal("notOctoPrint", (await OctoPrintMonitor.TestAsync(new OctoPrintPrinter { Host = "127.0.0.1", Port = octo.Port, ApiKey = "k" }, CancellationToken.None)).ErrorKind);
        octo.Body = """{"result":{}}""";
        Assert.Equal("notOctoPrint", (await OctoPrintMonitor.TestAsync(new OctoPrintPrinter { Host = "127.0.0.1", Port = octo.Port, ApiKey = "k" }, CancellationToken.None)).ErrorKind);
        Assert.Equal("config", (await OctoPrintMonitor.TestAsync(null, CancellationToken.None)).ErrorKind);
    }

    [Fact(DisplayName = "A printer is asked only while a widget shows it, with its key, and the phone never gets the address or the key")]
    public async Task PollsOnlyWhileShown()
    {
        await using var octo = new FakeOctoPrint("secret-key");
        var store = new ConfigStore(_configPath);
        string Config(bool widget) => $$"""
            { "octoPrint": { "enabled": true, "printers": [ { "name": "Ender", "host": "127.0.0.1", "port": {{octo.Port}}, "apiKey": "secret-key" } ] },
              "pages": [ { "id": "p", "title": "P", "widgets": [ {{(widget ? """{ "type": "octoprint", "x": 0, "y": 0, "w": 4, "h": 3 }""" : """{ "type": "clock", "x": 0, "y": 0, "w": 4, "h": 3 }""")}} ] } ] }
            """;
        Assert.Null(store.Save(Config(widget: false)));
        var monitor = new OctoPrintMonitor(store, NullLogger<OctoPrintMonitor>.Instance)
        {
            PollEvery = TimeSpan.FromMilliseconds(100), ConfigCheck = TimeSpan.FromMilliseconds(50), FirstRetry = TimeSpan.FromMilliseconds(100),
        };
        await monitor.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(400);
            Assert.Empty(octo.Paths); // no widget: nothing is asked
            Assert.Equal("off", monitor.Snapshot().Single().State);

            Assert.Null(store.Save(Config(widget: true)));
            await Until(() => monitor.Snapshot().Single().State == "connected");
            var s = monitor.Snapshot().Single();
            Assert.Equal("printing", s.Job!.Status);
            Assert.Equal(42, s.Job.Percent);
            Assert.Single(s.Job.Tools);
            Assert.All(octo.Keys, k => Assert.Equal("secret-key", k));
            Assert.All(octo.Methods, m => Assert.Equal("GET", m)); // read-only: no command is ever posted

            var phone = JsonSerializer.Serialize(new { enabled = true, printers = monitor.Snapshot() });
            Assert.DoesNotContain("127.0.0.1", phone);
            Assert.DoesNotContain("secret-key", phone);
            var fields = JsonNode.Parse(phone)!["printers"]!.AsArray().SelectMany(x => x!.AsObject().Select(kv => kv.Key)).Distinct().Order();
            Assert.Equal(["ErrorKind", "Job", "Name", "State", "Updated"], fields);

            // OctoPrint without a connection to the printer: /api/printer answers 409, which is not a failure
            octo.PrinterConflict = true;
            octo.JobState = "Offline";
            await Until(() => monitor.Snapshot().Single() is { State: "connected", Job.Status: "offline" });
            Assert.Empty(monitor.Snapshot().Single().Job!.Tools);

            // the widget goes away: the printer is no longer asked
            Assert.Null(store.Save(Config(widget: false)));
            await Until(() => monitor.Snapshot().Single().State == "off");
            await Task.Delay(200);
            var count = octo.Paths.Count;
            await Task.Delay(400);
            Assert.Equal(count, octo.Paths.Count);
        }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    [Fact(DisplayName = "A wrong key shows as an auth error on the widget")]
    public async Task AWrongKeyIsAnAuthError()
    {
        await using var octo = new FakeOctoPrint("right");
        var store = new ConfigStore(_configPath);
        Assert.Null(store.Save($$"""
            { "octoPrint": { "enabled": true, "printers": [ { "name": "Ender", "host": "127.0.0.1", "port": {{octo.Port}}, "apiKey": "wrong" } ] },
              "pages": [ { "id": "p", "title": "P", "widgets": [ { "type": "octoprint", "x": 0, "y": 0, "w": 4, "h": 3 } ] } ] }
            """));
        var monitor = new OctoPrintMonitor(store, NullLogger<OctoPrintMonitor>.Instance)
        {
            PollEvery = TimeSpan.FromMilliseconds(100), ConfigCheck = TimeSpan.FromMilliseconds(50), FirstRetry = TimeSpan.FromMilliseconds(100),
        };
        await monitor.StartAsync(CancellationToken.None);
        try { await Until(() => monitor.Snapshot().Single() is { State: "error", ErrorKind: "auth" }); }
        finally { await monitor.StopAsync(CancellationToken.None); }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition());
    }

    /// <summary>OctoPrint as OctoPi answers it during a print, on loopback, from the saved fixtures.</summary>
    private sealed class FakeOctoPrint : IAsyncDisposable
    {
        private readonly HttpListener _server = TestPorts.Listen();
        private readonly string _key;
        private readonly Task _loop;
        private readonly ConcurrentQueue<string> _paths = new();
        private readonly ConcurrentQueue<string?> _keys = new();
        private readonly ConcurrentQueue<string> _methods = new();
        public volatile string? Body; // answer this to everything, when set
        public volatile bool PrinterConflict; // /api/printer answers 409, as when the printer is not connected
        public volatile string JobState = "Printing";
        public List<string> Paths => [.. _paths];
        public List<string?> Keys => [.. _keys];
        public List<string> Methods => [.. _methods];
        public int Port => new Uri(_server.Prefixes.Single()).Port;

        public FakeOctoPrint(string key)
        {
            _key = key;
            _loop = Task.Run(Serve);
        }

        private async Task Serve()
        {
            var job = Fixture("octoprint-job.json");
            var printer = Fixture("octoprint-printer.json");
            while (_server.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _server.GetContextAsync(); } catch { return; }
                var path = ctx.Request.Url!.AbsolutePath;
                _paths.Enqueue(path);
                _keys.Enqueue(ctx.Request.Headers["X-Api-Key"]);
                _methods.Enqueue(ctx.Request.HttpMethod);
                string body;
                if (ctx.Request.Headers["X-Api-Key"] != _key) { ctx.Response.StatusCode = 403; body = """{"error":"You don't have the permission to access the requested resource."}"""; }
                else if (Body is { } fixedBody) body = fixedBody;
                else if (path == "/api/printer" && PrinterConflict) { ctx.Response.StatusCode = 409; body = """{"error":"Printer is not operational"}"""; }
                else body = path switch
                {
                    "/api/version" => """{"api":"0.1","server":"1.10.3","text":"OctoPrint 1.10.3"}""",
                    "/api/job" => job.Replace("\"state\": \"Printing\"", $"\"state\": \"{JobState}\""),
                    "/api/printer" => printer,
                    _ => """{"error":"Not found"}""",
                };
                var bytes = Encoding.UTF8.GetBytes(body);
                ctx.Response.ContentType = "application/json";
                try { await ctx.Response.OutputStream.WriteAsync(bytes); ctx.Response.Close(); } catch { }
            }
        }

        public async ValueTask DisposeAsync()
        {
            try { _server.Close(); } catch (HttpListenerException) { }
            try { await _loop; } catch { }
        }
    }
}
