using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PhoneBox.Agent;
using Xunit;

/// <summary>Ollama Cloud usage from fixture JSON. These tests never read OLLAMA_API_KEY or call the network.</summary>
public sealed class OllamaQuotaTests : IDisposable
{
    private const string Key = "fixture-ollama-key";
    private readonly string _root = Directory.CreateTempSubdirectory("phonebox-ollama-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static long At(string iso) =>
        DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUnixTimeMilliseconds();

    private static readonly long Now = At("2026-12-04T12:00:00Z");

    // The two documented shapes (https://docs.ollama.com/api/balance).
    private const string Current = """
        {"included":{"balance_usd":72.5,"allowance_usd":100,"period":{"from":"2026-11-20T00:00:00Z","until":"2026-12-20T00:00:00Z"}},
         "purchased":{"balance_usd":25}}
        """;
    private const string LegacyBody = """
        {"included":{"session":{"remaining_percent":75,"resets_at":"2026-12-04T15:00:00Z"},
                     "weekly":{"remaining_percent":40,"resets_at":"2026-12-07T00:00:00Z"}},
         "purchased":{"balance_usd":0}}
        """;

    private (QuotaMonitor Agent, Script Http, ListLog Log) Agent(string? key = Key)
    {
        var http = new Script();
        var log = new ListLog();
        return (new QuotaMonitor(log) { OllamaKeySource = () => key, HttpHandler = http }, http, log);
    }

    [Fact]
    public void CurrentPlansGiveTheShareOfTheIncludedCreditsUsed()
    {
        var reading = OllamaQuota.Parse(Current, Now);
        Assert.NotNull(reading);
        var limit = Assert.Single(reading.Value.Limits);
        Assert.Equal("Monthly", limit.Label);
        Assert.Equal(27.5, limit.Percent, 6);
        Assert.Equal(At("2026-12-20T00:00:00Z"), limit.ResetsAt);
        Assert.Equal(30 * 86400L, limit.WindowSec);
        Assert.Equal("Purchased $25.00", reading.Value.Extra);
        Assert.Equal("$72.50 left", reading.Value.Plan); // the card's subtitle: the included dollars left
    }

    [Fact]
    public void LegacyPlansGiveTheSessionAndWeeklyLimits()
    {
        var reading = OllamaQuota.Parse(LegacyBody, Now);
        Assert.NotNull(reading);
        Assert.Null(reading.Value.Plan); // no dollars in a legacy reply: the subtitle stays "Ollama Cloud"
        Assert.Collection(reading.Value.Limits,
            session =>
            {
                Assert.Equal("Session", session.Label);
                Assert.Equal(25, session.Percent);
                Assert.Equal(At("2026-12-04T15:00:00Z"), session.ResetsAt);
                Assert.Null(session.WindowSec);
            },
            weekly =>
            {
                Assert.Equal("Weekly", weekly.Label);
                Assert.Equal(60, weekly.Percent);
                Assert.Equal(At("2026-12-07T00:00:00Z"), weekly.ResetsAt);
                Assert.Equal(7 * 86400L, weekly.WindowSec);
            });
        // A purchased balance of zero next to limits is not worth a line.
        Assert.Null(reading.Value.Extra);
    }

    [Fact]
    public void PercentsAreClampedAndAPeriodThatHasNotStartedHasNoWindow()
    {
        var over = OllamaQuota.Parse("""{"included":{"balance_usd":-5,"allowance_usd":100}}""", Now);
        // A negative balance is not a dollar amount: no reading from it.
        Assert.Null(over);

        var spent = OllamaQuota.Parse("""{"included":{"balance_usd":0,"allowance_usd":60,"period":{"from":"2027-01-01T00:00:00Z","until":"2027-02-01T00:00:00Z"}}}""", Now);
        var limit = Assert.Single(spent!.Value.Limits);
        Assert.Equal(100, limit.Percent);
        Assert.Null(limit.WindowSec);
        Assert.Equal("Credits", limit.Label);

        var legacy = OllamaQuota.Parse("""{"included":{"weekly":{"remaining_percent":130}}}""", Now);
        Assert.Equal(0, Assert.Single(legacy!.Value.Limits).Percent);
    }

    [Fact]
    public void PartialAndBadBodiesAreNotReadings()
    {
        Assert.Null(OllamaQuota.Parse("not json", Now));
        Assert.Null(OllamaQuota.Parse("[]", Now));
        Assert.Null(OllamaQuota.Parse("{}", Now));
        Assert.Null(OllamaQuota.Parse("""{"included":{}}""", Now));
        Assert.Null(OllamaQuota.Parse("""{"included":{"balance_usd":10}}""", Now)); // no allowance
        Assert.Null(OllamaQuota.Parse("""{"included":{"balance_usd":10,"allowance_usd":0}}""", Now));
        Assert.Null(OllamaQuota.Parse("""{"included":{"session":{"remaining_percent":"75"}}}""", Now));
    }

    [Fact]
    public void APurchasedBalanceAloneIsAReading()
    {
        var wallet = OllamaQuota.Parse("""{"included":{},"purchased":{"balance_usd":0}}""", Now);
        Assert.NotNull(wallet);
        Assert.Empty(wallet.Value.Limits);
        Assert.Equal("Purchased $0.00", wallet.Value.Extra);
    }

    [Fact]
    public async Task AKeyPublishesTheUsageAndNeverTheKey()
    {
        var (agent, http, log) = Agent();
        http.Reply = _ => Json(Current);
        await agent.OllamaTickAsync(Now, default);

        var ollama = Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama");
        Assert.Equal("Ollama", ollama.Name);
        Assert.Equal("$72.50 left", ollama.Plan);
        Assert.Null(ollama.Error);
        Assert.Equal(27.5, Assert.Single(ollama.Limits).Percent, 6);
        Assert.Equal(["https://ollama.com/api/balance"], http.Urls);
        Assert.Equal([Key], http.Tokens);
        var published = JsonSerializer.Serialize(agent.Snapshot(Now), ConfigStore.WriteOpts);
        Assert.DoesNotContain(Key, published, StringComparison.Ordinal);
        Assert.DoesNotContain(log.Lines, line => line.Contains(Key, StringComparison.Ordinal));

        // Healthy: nothing more is asked for three minutes, as for Grok.
        Assert.Equal(QuotaMonitor.GrokHealthyMs, QuotaMonitor.OllamaHealthyMs);
        await agent.OllamaTickAsync(Now + QuotaMonitor.OllamaHealthyMs - 1, default);
        Assert.Single(http.Urls);
        await agent.OllamaTickAsync(Now + QuotaMonitor.OllamaHealthyMs, default);
        Assert.Equal(2, http.Urls.Count);
    }

    [Fact]
    public async Task NoKeySaysHowToSetOneAndSendsNothing()
    {
        var (agent, http, _) = Agent(key: null);
        http.Reply = _ => throw new InvalidOperationException("a request went out without a key");
        await agent.OllamaTickAsync(Now, default);
        Assert.Empty(http.Urls);
        Assert.Equal(QuotaMonitor.OllamaNoKeyMessage, Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama").Error);
    }

    [Fact]
    public async Task ARefusedKeyIsNotLoggedAndNotSentAgainForHalfAnHour()
    {
        var (agent, http, log) = Agent();
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);
        await agent.OllamaTickAsync(Now, default);
        await agent.OllamaTickAsync(Now + 60_000, default);
        await agent.OllamaTickAsync(Now + 29 * 60_000, default);
        Assert.Single(http.Urls);
        Assert.Contains("did not accept", Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama").Error, StringComparison.Ordinal);
        Assert.DoesNotContain(log.Lines, line => line.Contains(Key, StringComparison.Ordinal));

        await agent.OllamaTickAsync(Now + 31 * 60_000, default);
        Assert.Equal(2, http.Urls.Count);
    }

    [Fact]
    public async Task AFailureKeepsTheLastLimits()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => Json(LegacyBody);
        await agent.OllamaTickAsync(Now, default);
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);
        await agent.OllamaTickAsync(Now + QuotaMonitor.OllamaHealthyMs, default);

        var ollama = Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama");
        Assert.Equal(2, ollama.Limits.Count);
        Assert.Contains("suspended", ollama.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APurchasedBalanceAloneStaysAfterAFailedCheck()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => Json("""{"included":{},"purchased":{"balance_usd":12}}""");
        await agent.OllamaTickAsync(Now, default);
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);
        await agent.OllamaTickAsync(Now + QuotaMonitor.OllamaHealthyMs, default);

        var ollama = Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama");
        Assert.Equal("Purchased $12.00", ollama.Extra);
        Assert.Equal(Now, ollama.UpdatedAt);
        Assert.Contains("suspended", ollama.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnrecognizedReplySaysSo()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => Json("""{"something":"else"}""");
        await agent.OllamaTickAsync(Now, default);
        Assert.Contains("doesn't recognize", Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama").Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task ALimitedReplyWaitsForRetryAfter(HttpStatusCode status)
    {
        var (agent, http, _) = Agent();
        http.Reply = _ =>
        {
            var res = new HttpResponseMessage(status);
            res.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
            return res;
        };
        var started = Environment.TickCount64;
        await agent.OllamaTickAsync(Now, default);
        // The wait starts at the reply. The whole call bounds that elapsed time on a busy runner.
        var elapsed = Environment.TickCount64 - started;
        await agent.OllamaTickAsync(Now + 119_000, default);
        Assert.Single(http.Urls);
        await agent.OllamaTickAsync(Now + 120_000 + elapsed, default);
        Assert.Equal(2, http.Urls.Count);
        Assert.Contains("limiting", Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama").Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALimitedReplyWithoutRetryAfterWaitsFiveMinutes()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        var started = Environment.TickCount64;
        await agent.OllamaTickAsync(Now, default);
        var elapsed = Environment.TickCount64 - started;
        await agent.OllamaTickAsync(Now + 299_000, default);
        Assert.Single(http.Urls);
        await agent.OllamaTickAsync(Now + 300_000 + elapsed, default);
        Assert.Equal(2, http.Urls.Count);
    }

    [Fact]
    public async Task OfflineChecksRetryQuicklyThenBackOff()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => throw new HttpRequestException(HttpRequestError.ConnectionError, "no route");
        var t = Now;
        for (var i = 0; i <= QuotaMonitor.OllamaOfflineRetries; i++)
        {
            await agent.OllamaTickAsync(t, default);
            Assert.Equal(i + 1, http.Urls.Count);
            t += 30_000;
        }
        // The retries are used up: the next check backs off for a minute instead of 30 seconds.
        await agent.OllamaTickAsync(t, default);
        Assert.Equal(QuotaMonitor.OllamaOfflineRetries + 1, http.Urls.Count);
        await agent.OllamaTickAsync(t + 30_000, default);
        Assert.Equal(QuotaMonitor.OllamaOfflineRetries + 2, http.Urls.Count);
        Assert.Contains("Could not reach Ollama", Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama").Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AClockSetBackKeepsAPendingRetryAfter()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ =>
        {
            var res = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            res.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(30));
            return res;
        };
        await agent.OllamaTickAsync(Now, default);
        await agent.OllamaTickAsync(Now - 7_200_000, default);
        Assert.Single(http.Urls);
    }

    [Fact]
    public void OllamaIsKnownButOffByDefault()
    {
        var path = Path.Combine(_root, "config.json");
        File.WriteAllText(path, """{"codexBar":{"providers":["claude","ollama","unknown"]}}""");
        Assert.Equal(["claude", "ollama"], new ConfigStore(path).Get().CodexBar.Providers);

        var fresh = Path.Combine(_root, "fresh.json");
        File.WriteAllText(fresh, "{}");
        var config = new ConfigStore(fresh).Get();
        Assert.DoesNotContain("ollama", config.CodexBar.Providers);
        Assert.False(config.ShowOllamaQuota());
    }

    [Fact]
    public async Task AFreshConfigNeverAsksOllama()
    {
        var path = Path.Combine(_root, "fresh.json");
        File.WriteAllText(path, "{}");
        var http = new Script { Reply = _ => throw new InvalidOperationException("Ollama was asked with the default settings") };
        var keyRead = false;
        var agent = new QuotaMonitor(new ConfigStore(path), new ListLog())
        {
            OllamaKeySource = () => { keyRead = true; return Key; },
            HttpHandler = http,
        };
        await agent.OllamaTickAsync(Now, default);
        Assert.Empty(http.Urls);
        Assert.False(keyRead);
        Assert.DoesNotContain(agent.Snapshot(Now), p => p.Id == "ollama");
    }

    private (QuotaMonitor Agent, Script Http) Configured(string config)
    {
        var path = Path.Combine(_root, "config.json");
        File.WriteAllText(path, config);
        var http = new Script { Reply = _ => Json(Current) };
        return (new QuotaMonitor(new ConfigStore(path), new ListLog()) { OllamaKeySource = () => Key, HttpHandler = http }, http);
    }

    // A second, enabled page without quotas: the agent re-enables the first page when every page is off.
    private static string Page(string widget, bool enabled = true) =>
        "{\"pages\":[{\"id\":\"p\",\"title\":\"P\",\"enabled\":" + (enabled ? "true" : "false") + ",\"widgets\":[" + widget + "]},"
        + "{\"id\":\"other\",\"title\":\"Other\",\"enabled\":true,\"widgets\":[{\"id\":\"n\",\"type\":\"note\",\"x\":0,\"y\":0,\"w\":4,\"h\":2,\"options\":{}}]}]}";

    [Theory]
    [InlineData("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{"providers":["claude","ollama"]}}""", true)]
    [InlineData("""{"id":"q","type":"codexbar","x":0,"y":0,"w":12,"h":6,"options":{"providers":["ollama"]}}""", true)]
    [InlineData("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{"providers":["claude","grok"]}}""", false)]
    [InlineData("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{}}""", false)]
    [InlineData("""{"id":"r","type":"quotaring","x":0,"y":0,"w":3,"h":3,"options":{"provider":"ollama"}}""", true)]
    [InlineData("""{"id":"r","type":"quotaring","x":0,"y":0,"w":3,"h":3,"options":{"provider":"claude"}}""", false)]
    [InlineData("""{"id":"c","type":"clock","x":0,"y":0,"w":6,"h":4,"options":{"status":true,"providers":["ollama"]}}""", true)]
    [InlineData("""{"id":"c","type":"clock","x":0,"y":0,"w":6,"h":4,"options":{"status":false,"providers":["ollama"]}}""", false)]
    [InlineData("""{"id":"n","type":"note","x":0,"y":0,"w":6,"h":4,"options":{}}""", false)]
    public async Task OllamaIsAskedOnlyWhileAnEnabledPageShowsIt(string widget, bool asked)
    {
        var (agent, http) = Configured(Page(widget));
        await agent.OllamaTickAsync(Now, default);
        Assert.Equal(asked, http.Urls.Count > 0);
        if (!asked) Assert.DoesNotContain(agent.Snapshot(Now), p => p.Id == "ollama");
    }

    [Fact]
    public async Task AWidgetOnADisabledPageDoesNotAskOllama()
    {
        var (agent, http) = Configured(Page("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{"providers":["ollama"]}}""", enabled: false));
        await agent.OllamaTickAsync(Now, default);
        Assert.Empty(http.Urls);
    }

    [Fact]
    public async Task AQuotasWidgetWithoutItsOwnListFollowsTheSharedOne()
    {
        var widget = """{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{}}""";
        var (on, onHttp) = Configured(Page(widget)[..^1] + ""","codexBar":{"providers":["claude","ollama"]}}""");
        await on.OllamaTickAsync(Now, default);
        Assert.NotEmpty(onHttp.Urls);

        var (off, offHttp) = Configured(Page(widget)[..^1] + ""","codexBar":{"providers":["claude","grok"]}}""");
        await off.OllamaTickAsync(Now, default);
        Assert.Empty(offHttp.Urls);
    }

    [Fact]
    public async Task TurningOllamaOffDropsTheCard()
    {
        var (agent, http) = Configured(Page("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{"providers":["ollama"]}}"""));
        await agent.OllamaTickAsync(Now, default);
        Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama");

        // The same card, then a config where no page shows Ollama any more.
        var (later, laterHttp) = Configured(Page("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{"providers":["claude"]}}"""));
        later.SetStateForTest(ollama: Assert.Single(agent.Snapshot(Now), p => p.Id == "ollama"));
        await later.OllamaTickAsync(Now + QuotaMonitor.OllamaHealthyMs, default);
        Assert.Empty(laterHttp.Urls);
        Assert.DoesNotContain(later.Snapshot(Now), p => p.Id == "ollama");
        Assert.Single(http.Urls);
    }

    [Fact]
    public void AFreshCodexBarReadingWinsAndAStaleOneDoesNot()
    {
        var (agent, _, _) = Agent();
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var local = new QuotaProvider("ollama", "Ollama", "Ollama Cloud", [new QuotaLimit("Weekly", 10, null, 604800, "normal")], null, now, null);
        var fresh = new QuotaProvider("ollama", "Ollama", "CodexBar", [new QuotaLimit("Weekly", 99, null, 604800, "normal")], null, now, null, Source: "codexbar");
        agent.SetStateForTest(ollama: local, external: [fresh]);
        Assert.Equal(99, Assert.Single(agent.Snapshot(now), p => p.Id == "ollama").Limits[0].Percent);

        var stale = fresh with { UpdatedAt = now - 700_000 };
        agent.SetStateForTest(ollama: local, external: [stale]);
        Assert.Equal(10, Assert.Single(agent.Snapshot(now), p => p.Id == "ollama").Limits[0].Percent);
    }

    [Fact]
    public void TheKeySavedInSettingsWinsOverTheEnvironment()
    {
        Assert.Equal("saved", OllamaQuota.PickKey(" saved ", () => "from-env"));
        Assert.Equal("from-env", OllamaQuota.PickKey(null, () => "from-env"));
        Assert.Equal("from-env", OllamaQuota.PickKey("  ", () => "from-env"));
        Assert.Null(OllamaQuota.PickKey(null, () => null));
    }

    [Fact]
    public async Task TheAgentSendsTheKeySavedInSettings()
    {
        var path = Path.Combine(_root, "config.json");
        File.WriteAllText(path, Page("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{"providers":["ollama"]}}""")[..^1]
            + ""","ollama":{"apiKey":" saved-key "}}""");
        var http = new Script { Reply = _ => Json(Current) };
        var agent = new QuotaMonitor(new ConfigStore(path), new ListLog()) { HttpHandler = http };
        await agent.OllamaTickAsync(Now, default);
        Assert.Equal(["saved-key"], http.Tokens);
    }

    [Fact]
    public void TheSavedKeyIsWriteOnlyAndNeverReachesThePhone()
    {
        var cfg = new AgentConfig { Ollama = new() { ApiKey = Key } };
        var shown = JsonSerializer.SerializeToNode(cfg, ConfigStore.WriteOpts)!.AsObject();
        OllamaConfig.Redact(shown);
        Assert.DoesNotContain(Key, shown.ToJsonString(), StringComparison.Ordinal);
        Assert.True(shown["ollama"]!["apiKeySet"]!.GetValue<bool>());

        // GET /api/settings: the desktop settings page gets the other keys and tokens back, but not this one; any other
        // client gets none of them.
        foreach (var settingsPage in new[] { true, false })
        {
            var settings = JsonSerializer.SerializeToNode(cfg, ConfigStore.WriteOpts)!.AsObject();
            if (!settingsPage) SettingsSecrets.Redact(settings);
            OllamaConfig.Redact(settings);
            Assert.DoesNotContain(Key, settings.ToJsonString(ConfigStore.WriteOpts), StringComparison.Ordinal);
        }

        var none = JsonSerializer.SerializeToNode(new AgentConfig(), ConfigStore.WriteOpts)!.AsObject();
        OllamaConfig.Redact(none);
        Assert.False(none["ollama"]!["apiKeySet"]!.GetValue<bool>());

        Assert.DoesNotContain(Key, JsonSerializer.Serialize(cfg.ToPublic(), ConfigStore.WriteOpts), StringComparison.Ordinal);
    }

    [Fact]
    public void ASaveWithoutTheKeyKeepsItAndAnEmptyOneClearsIt()
    {
        var path = Path.Combine(_root, "config.json");
        File.WriteAllText(path, "{\"ollama\":{\"apiKey\":\"" + Key + "\"}}");
        var store = new ConfigStore(path);
        Assert.Equal(Key, store.Get().Ollama.ApiKey);

        var page = JsonSerializer.Serialize(new { ollama = new { apiKeySet = true } }); // what the page sends back
        var proposed = JsonSerializer.Deserialize<AgentConfig>(page, ConfigStore.ReadOpts);
        Assert.True(ConfigStore.KeepWriteOnly(proposed, store.Get()));
        Assert.Null(store.Save(JsonSerializer.Serialize(proposed, ConfigStore.WriteOpts)));
        Assert.Equal(Key, store.Get().Ollama.ApiKey);

        var cleared = JsonSerializer.Serialize(new { ollama = new { apiKey = "" } });
        Assert.False(OllamaConfig.KeepApiKey(JsonSerializer.Deserialize<AgentConfig>(cleared, ConfigStore.ReadOpts), store.Get().Ollama));
        Assert.Null(store.Save(cleared));
        Assert.Null(store.Get().Ollama.ApiKey);
    }

    private static HttpResponseMessage Json(string body)
    {
        var res = new HttpResponseMessage(HttpStatusCode.OK);
        res.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return res;
    }

    private sealed class Script : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];
        public List<string> Tokens { get; } = [];
        public Func<HttpRequestMessage, HttpResponseMessage> Reply { get; set; } = static _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.AbsoluteUri);
            Tokens.Add(request.Headers.Authorization?.Parameter ?? "");
            return Task.FromResult(Reply(request));
        }
    }

    private sealed class ListLog : ILogger<QuotaMonitor>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add(formatter(state, exception));
    }
}
