using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PhoneBox.Agent;
using Xunit;

/// <summary>Mistral Vibe quota from fixture JSON. These tests never read MISTRAL_API_KEY or call the network.</summary>
public sealed class VibeQuotaTests : IDisposable
{
    private const string Key = "fixture-vibe-key";
    private readonly string _root = Directory.CreateTempSubdirectory("phonebox-vibe-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static long At(string iso) =>
        DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUnixTimeMilliseconds();

    private static readonly long Now = At("2026-12-04T12:00:00Z");

    // The budget response shape from Mistral API
    private const string BudgetJson = """
        {"vibe_budget":{"usage_percentage":45.5,"initial_budget":100,"reset_at":"2026-12-20T00:00:00Z","payg_enabled":false}}
        """;

    private const string BudgetJsonPayg = """
        {"vibe_budget":{"usage_percentage":75.0,"initial_budget":100,"reset_at":"2026-12-20T00:00:00Z","payg_enabled":true}}
        """;

    private const string SubscriptionJson = """
        {"plan_name":"vibe-pro","vibe_payg_enabled":false}
        """;

    private (QuotaMonitor Agent, Script Http, ListLog Log) Agent(string? key = Key)
    {
        var http = new Script();
        var log = new ListLog();
        return (new QuotaMonitor(log) { VibeKeySource = () => key, HttpHandler = http }, http, log);
    }

    private static HttpResponseMessage Json(string body)
    {
        var res = new HttpResponseMessage(HttpStatusCode.OK);
        res.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return res;
    }

    [Fact]
    public void BudgetParsingCreatesMonthlyLimitWithSeverity()
    {
        var reading = VibeQuota.ParseBudget(BudgetJson, null, null);
        Assert.NotNull(reading);
        Assert.Equal("Monthly budget", Assert.Single(reading.Value.Limits).Label);
        Assert.Equal(45.5, reading.Value.Limits[0].Percent);
        Assert.Equal(At("2026-12-20T00:00:00Z"), reading.Value.Limits[0].ResetsAt);
        Assert.Equal("normal", reading.Value.Limits[0].Severity);
        Assert.False(reading.Value.Payg);
    }

    [Fact]
    public void BudgetParsingRespectsPaygFlag()
    {
        var reading = VibeQuota.ParseBudget(BudgetJsonPayg, null, null);
        Assert.NotNull(reading);
        Assert.True(reading.Value.Payg);
        // 75% is below 80, so severity should be normal
        Assert.Equal("normal", Assert.Single(reading.Value.Limits).Severity);
    }

    [Fact]
    public void SubscriptionParsingExtractsPlanName()
    {
        var plan = VibeQuota.ParseSubscriptionPlan(SubscriptionJson);
        Assert.Equal("vibe-pro", plan);
    }

    [Fact]
    public void SubscriptionParsingHandlesMissingPlan()
    {
        Assert.Null(VibeQuota.ParseSubscriptionPlan("{}"));
        Assert.Null(VibeQuota.ParseSubscriptionPlan("not json"));
    }

    [Fact]
    public void BudgetParsingHandlesMissingFields()
    {
        Assert.Null(VibeQuota.ParseBudget("{}", null, null));
        Assert.Null(VibeQuota.ParseBudget("not json", null, null));
    }

    [Fact]
    public void BudgetParsingUsesSubscriptionPaygAsFallback()
    {
        // When budget doesn't have payg_enabled but subscription does
        var reading = VibeQuota.ParseBudget("{\"vibe_budget\":{\"usage_percentage\":10}}", null, true);
        Assert.NotNull(reading);
        Assert.True(reading.Value.Payg);
    }

    [Fact]
    public void SeverityIsCriticalAt95Percent()
    {
        var reading = VibeQuota.ParseBudget("{\"vibe_budget\":{\"usage_percentage\":95,\"reset_at\":\"2026-12-20T00:00:00Z\"}}", null, null);
        Assert.NotNull(reading);
        Assert.Equal("critical", reading.Value.Limits[0].Severity);
    }

    [Fact]
    public void SeverityIsWarningAt80Percent()
    {
        var reading = VibeQuota.ParseBudget("{\"vibe_budget\":{\"usage_percentage\":80,\"reset_at\":\"2026-12-20T00:00:00Z\"}}", null, null);
        Assert.NotNull(reading);
        Assert.Equal("warning", reading.Value.Limits[0].Severity);
    }

    [Fact]
    public void SeverityIsNormalBelow80Percent()
    {
        var reading = VibeQuota.ParseBudget("{\"vibe_budget\":{\"usage_percentage\":79,\"reset_at\":\"2026-12-20T00:00:00Z\"}}", null, null);
        Assert.NotNull(reading);
        Assert.Equal("normal", reading.Value.Limits[0].Severity);
    }

    [Fact]
    public async Task AKeyPublishesTheUsageAndNeverTheKey()
    {
        var (agent, http, log) = Agent();
        http.Reply = req => req.RequestUri!.AbsolutePath.EndsWith("/budget", StringComparison.Ordinal)
            ? Json(BudgetJson)
            : Json(SubscriptionJson);
        await agent.VibeTickAsync(Now, default);

        var vibe = Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe");
        Assert.Equal("Mistral Vibe", vibe.Name);
        // Plan comes from subscription when available
        Assert.Equal("vibe-pro", vibe.Plan);
        Assert.Null(vibe.Error);
        Assert.Equal(45.5, Assert.Single(vibe.Limits).Percent);
        Assert.Equal([VibeQuota.SubscriptionUrl, VibeQuota.BudgetUrl], http.Urls);
        Assert.Equal([Key, Key], http.Tokens);
        var published = JsonSerializer.Serialize(agent.Snapshot(Now), ConfigStore.WriteOpts);
        Assert.DoesNotContain(Key, published, StringComparison.Ordinal);
        Assert.DoesNotContain(log.Lines, line => line.Contains(Key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task NoKeySendsNothing()
    {
        var (agent, http, _) = Agent(key: null);
        http.Reply = _ => throw new InvalidOperationException("a request went out without a key");
        await agent.VibeTickAsync(Now, default);
        Assert.Empty(http.Urls);
        Assert.DoesNotContain(agent.Snapshot(Now), p => p.Id == "vibe");
    }

    [Fact]
    public async Task RefusedKey403ShowsNotAVibePlanKey()
    {
        var (agent, http, log) = Agent();
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);
        await agent.VibeTickAsync(Now, default);

        var vibe = Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe");
        Assert.Contains("Not a Vibe plan key", vibe.Error);
        Assert.DoesNotContain(log.Lines, line => line.Contains(Key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task RefusedKey404ShowsNotAVibePlanKey()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        await agent.VibeTickAsync(Now, default);

        var vibe = Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe");
        Assert.Contains("Not a Vibe plan key", vibe.Error);
    }

    [Fact]
    public async Task RefusedKey402ShowsNotAVibePlanKey()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.PaymentRequired);
        await agent.VibeTickAsync(Now, default);

        var vibe = Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe");
        Assert.Contains("Not a Vibe plan key", vibe.Error);
    }

    [Fact]
    public async Task TheSameRefusedKeyIsNotSentAgainFor30Minutes()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);
        await agent.VibeTickAsync(Now, default);

        await agent.VibeTickAsync(Now + 60_000, default);
        await agent.VibeTickAsync(Now + 29 * 60_000, default);
        Assert.Single(http.Urls);

        await agent.VibeTickAsync(Now + 31 * 60_000, default);
        Assert.Equal(2, http.Urls.Count);
    }

    [Fact]
    public async Task ALimitedReplyWaitsForRetryAfter()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ =>
        {
            var res = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            res.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
            return res;
        };
        var started = Environment.TickCount64;
        await agent.VibeTickAsync(Now, default);
        var elapsed = Environment.TickCount64 - started;
        await agent.VibeTickAsync(Now + 119_000, default);
        // Both subscription and budget endpoints are called, so 2 URLs per tick
        Assert.Equal(2, http.Urls.Count);
        await agent.VibeTickAsync(Now + 120_000 + elapsed, default);
        Assert.Equal(4, http.Urls.Count);
        Assert.Contains("limiting", Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe").Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALimitedReplyWithoutRetryAfterWaitsFiveMinutes()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        var started = Environment.TickCount64;
        await agent.VibeTickAsync(Now, default);
        var elapsed = Environment.TickCount64 - started;
        await agent.VibeTickAsync(Now + 299_000, default);
        // Both subscription and budget endpoints are called, so 2 URLs per tick
        Assert.Equal(2, http.Urls.Count);
        await agent.VibeTickAsync(Now + 300_000 + elapsed, default);
        Assert.Equal(4, http.Urls.Count);
    }

    [Fact]
    public async Task OfflineChecksRetryQuicklyThenBackOff()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => throw new HttpRequestException(HttpRequestError.ConnectionError, "no route");
        var t = Now;
        for (var i = 0; i <= QuotaMonitor.VibeOfflineRetries; i++)
        {
            await agent.VibeTickAsync(t, default);
            Assert.Equal(i + 1, http.Urls.Count);
            t += 30_000;
        }
        await agent.VibeTickAsync(t, default);
        Assert.Equal(QuotaMonitor.VibeOfflineRetries + 1, http.Urls.Count);
        await agent.VibeTickAsync(t + 30_000, default);
        Assert.Equal(QuotaMonitor.VibeOfflineRetries + 2, http.Urls.Count);
        Assert.Contains("Could not reach Mistral Vibe", Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe").Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnrecognizedReplySaysSo()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => Json("""{"something":"else"}""");
        await agent.VibeTickAsync(Now, default);
        Assert.Contains("does not recognize", Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe").Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailureKeepsTheLastLimits()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => Json(BudgetJson);
        await agent.VibeTickAsync(Now, default);
        http.Reply = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);
        await agent.VibeTickAsync(Now + QuotaMonitor.VibeHealthyMs, default);

        var vibe = Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe");
        Assert.Equal(1, vibe.Limits.Count);
        Assert.Contains("Not a Vibe plan key", vibe.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PaygFlagAppearsInExtra()
    {
        var (agent, http, _) = Agent();
        http.Reply = req => req.RequestUri!.AbsolutePath.EndsWith("/budget", StringComparison.Ordinal)
            ? Json(BudgetJsonPayg)
            : Json(SubscriptionJson);
        await agent.VibeTickAsync(Now, default);

        var vibe = Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe");
        Assert.Equal("Pay-as-you-go", vibe.Extra);
    }

    [Fact]
    public async Task PlanFromSubscriptionIsUsed()
    {
        var (agent, http, _) = Agent();
        http.Reply = req => req.RequestUri!.AbsolutePath.EndsWith("/budget", StringComparison.Ordinal)
            ? Json(BudgetJson)
            : Json(SubscriptionJson);
        await agent.VibeTickAsync(Now, default);

        var vibe = Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe");
        Assert.Equal("vibe-pro", vibe.Plan);
    }

    [Fact]
    public async Task PlanFromBudgetFallsBackToMistralVibe()
    {
        var (agent, http, _) = Agent();
        http.Reply = _ => Json(BudgetJson);
        await agent.VibeTickAsync(Now, default);

        var vibe = Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe");
        Assert.Equal("Mistral Vibe", vibe.Plan);
    }

    [Fact]
    public async Task VibeIsAskedOnlyWhileAnEnabledPageShowsIt()
    {
        var path = Path.Combine(_root, "config.json");
        
        // A page with Vibe enabled - both endpoints should be called
        File.WriteAllText(path, Page("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{"providers":["claude","vibe"]}}"""));
        var config = new ConfigStore(path);
        var http = new Script();
        var log = new ListLog();
        var agent = new QuotaMonitor(config, log) { VibeKeySource = () => Key, HttpHandler = http };
        agent.SetStateForTest(claude: new QuotaProvider("claude", "Claude", "Claude Pro", [], null, Now, null));

        http.Reply = _ => Json(BudgetJson);
        await agent.VibeTickAsync(Now, default);
        // Both subscription and budget are called
        Assert.Equal(2, http.Urls.Count);

        // Disable the page with Vibe - no more requests
        var urlCount = http.Urls.Count;
        File.WriteAllText(path, Page("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{"providers":["claude"]}}"""));
        var fresh = new ConfigStore(path);
        var freshAgent = new QuotaMonitor(fresh, new ListLog()) { VibeKeySource = () => Key, HttpHandler = http };
        await freshAgent.VibeTickAsync(Now, default);
        Assert.Equal(urlCount, http.Urls.Count);

        // A page with Vibe but disabled - no requests
        File.WriteAllText(path, Page("""{"id":"q","type":"quotas","x":0,"y":0,"w":12,"h":6,"options":{"providers":["claude","vibe"]}}""", false));
        fresh = new ConfigStore(path);
        freshAgent = new QuotaMonitor(fresh, new ListLog()) { VibeKeySource = () => Key, HttpHandler = http };
        await freshAgent.VibeTickAsync(Now, default);
        Assert.Equal(urlCount, http.Urls.Count);

        // A Quota ring with Vibe - requests resume
        File.WriteAllText(path, Page("""{"id":"r","type":"quotaring","x":0,"y":0,"w":3,"h":3,"options":{"provider":"vibe"}}"""));
        fresh = new ConfigStore(path);
        freshAgent = new QuotaMonitor(fresh, new ListLog()) { VibeKeySource = () => Key, HttpHandler = http };
        await freshAgent.VibeTickAsync(Now, default);
        Assert.Equal(urlCount + 2, http.Urls.Count);
    }

    [Fact]
    public async Task VibeGatedOnByDefaultConfig()
    {
        var path = Path.Combine(_root, "config.json");
        File.WriteAllText(path, "{}");
        var config = new ConfigStore(path);
        var http = new Script();
        var log = new ListLog();
        var agent = new QuotaMonitor(config, log) { VibeKeySource = () => Key, HttpHandler = http };

        http.Reply = _ => Json(BudgetJson);
        await agent.VibeTickAsync(Now, default);
        // With empty config, default pages are added including "ai" which has a quotas widget
        // and CodexBar.Providers includes "vibe" by default, so Vibe IS shown
        Assert.Equal(2, http.Urls.Count); // Both subscription and budget endpoints

        // With a fresh config, Vibe should be in the default providers
        var fresh = new ConfigStore(path);
        Assert.Contains("vibe", fresh.Get().CodexBar.Providers);
    }

    // Tests for injectable credential resolution (C2 + S2)

    [Fact]
    public void ResolveKeyWithInjectableReaders_ReturnsEnvKey()
    {
        var envKey = "env-test-key";
        var result = VibeQuota.ResolveKey(() => envKey, null, null);
        Assert.Equal(envKey, result);
    }

    [Fact]
    public void ResolveKeyWithInjectableReaders_ReturnsVibeHomeEnvKey()
    {
        var customHome = Path.Combine(_root, "custom-vibe-home");
        Directory.CreateDirectory(customHome);
        var envPath = Path.Combine(customHome, ".env");
        File.WriteAllText(envPath, "MISTRAL_API_KEY=home-env-test-key\n");

        try
        {
            var result = VibeQuota.ResolveKey(null, customHome, null);
            Assert.Equal("home-env-test-key", result);
        }
        finally
        {
            File.Delete(envPath);
        }
    }

    [Fact]
    public void ResolveKeyWithInjectableReaders_ReturnsKeyringKey()
    {
        var keyringKey = "keyring-test-key";
        var result = VibeQuota.ResolveKey(null, null, () => keyringKey);
        Assert.Equal(keyringKey, result);
    }

    [Fact]
    public void ResolveKeyWithInjectableReaders_KeyringOnlyCredential()
    {
        // keyring-only credential (env and .env empty)
        var result = VibeQuota.ResolveKey(() => null, null, () => "keyring-only-key");
        Assert.Equal("keyring-only-key", result);
    }

    [Fact]
    public void ResolveKeyWithInjectableReaders_VibeHomeOverride()
    {
        // VIBE_HOME override (a custom VIBE_HOME whose .env is read)
        var customHome = Path.Combine(_root, "override-vibe-home");
        Directory.CreateDirectory(customHome);
        var envPath = Path.Combine(customHome, ".env");
        File.WriteAllText(envPath, "MISTRAL_API_KEY=override-key\n");

        try
        {
            var result = VibeQuota.ResolveKey(() => null, customHome, null);
            Assert.Equal("override-key", result);
        }
        finally
        {
            File.Delete(envPath);
            Directory.Delete(customHome);
        }
    }

    [Fact]
    public void ResolveKeyWithInjectableReaders_NoCredentialAnywhere()
    {
        // no-credential-anywhere (all sources empty -> the "no key" state, no exception)
        var result = VibeQuota.ResolveKey(() => null, null, () => null);
        Assert.Null(result);
    }

    [Fact]
    public void ResolveKeyWithInjectableReaders_PriorityOrder()
    {
        // Test that env takes priority over .env and keyring
        var customHome = Path.Combine(_root, "priority-vibe-home");
        Directory.CreateDirectory(customHome);
        var envPath = Path.Combine(customHome, ".env");
        File.WriteAllText(envPath, "MISTRAL_API_KEY=env-file-key\n");

        try
        {
            var result = VibeQuota.ResolveKey(() => "env-var-key", customHome, () => "keyring-key");
            Assert.Equal("env-var-key", result);
        }
        finally
        {
            File.Delete(envPath);
            Directory.Delete(customHome);
        }
    }

    [Fact]
    public void ResolveKeyWithInjectableReaders_DotEnvTakesPriorityOverKeyring()
    {
        var customHome = Path.Combine(_root, "priority2-vibe-home");
        Directory.CreateDirectory(customHome);
        var envPath = Path.Combine(customHome, ".env");
        File.WriteAllText(envPath, "MISTRAL_API_KEY=dotenv-key\n");

        try
        {
            var result = VibeQuota.ResolveKey(() => null, customHome, () => "keyring-key");
            Assert.Equal("dotenv-key", result);
        }
        finally
        {
            File.Delete(envPath);
            Directory.Delete(customHome);
        }
    }

    [Fact]
    public async Task BudgetParsingCreatesMonthlyLimitWithWindowSec()
    {
        var reading = VibeQuota.ParseBudget(BudgetJson, null, null);
        Assert.NotNull(reading);
        Assert.Single(reading.Value.Limits);
        var limit = reading.Value.Limits[0];
        Assert.Equal("Monthly budget", limit.Label);
        Assert.Equal(45.5, limit.Percent);
        Assert.Equal(At("2026-12-20T00:00:00Z"), limit.ResetsAt);
        // 30 days in seconds = 2592000
        Assert.Equal(2592000, limit.WindowSec);
        Assert.Equal("normal", limit.Severity);
        Assert.False(reading.Value.Payg);
    }

    [Fact]
    public async Task QuotaProviderNameIsMistralVibe()
    {
        var (agent, http, _) = Agent();
        http.Reply = req => req.RequestUri!.AbsolutePath.EndsWith("/budget", StringComparison.Ordinal)
            ? Json(BudgetJson)
            : Json(SubscriptionJson);
        await agent.VibeTickAsync(Now, default);

        var vibe = Assert.Single(agent.Snapshot(Now), p => p.Id == "vibe");
        Assert.Equal("Mistral Vibe", vibe.Name);
    }

    private static string Page(string widget, bool enabled = true) =>
        "{\"pages\":[{\"id\":\"p\",\"title\":\"P\",\"enabled\":" + (enabled ? "true" : "false") + ",\"widgets\":[" + widget + "]},"
        + "{\"id\":\"other\",\"title\":\"Other\",\"enabled\":true,\"widgets\":[{\"id\":\"n\",\"type\":\"note\",\"x\":0,\"y\":0,\"w\":4,\"h\":2,\"options\":{}}]}]}";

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
