using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

[Collection("Approval request expiry")]
public sealed class CopilotApprovalsTests : IDisposable
{
    private readonly long _phone = Interlocked.Read(ref ApprovalStore.PhoneLastSeen);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pb-copilot-approvals-" + Guid.NewGuid().ToString("N"));
    private readonly ApprovalStore _approvals;
    private readonly CopilotApprovals _copilot;

    public CopilotApprovalsTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "config.json"), """{"claude":{"phoneApprovals":true,"onlyWhenAway":false}}""");
        var push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "push.json"));
        _approvals = new ApprovalStore(push, NullLogger<ApprovalStore>.Instance);
        _copilot = new CopilotApprovals(new ConfigStore(Path.Combine(_dir, "config.json")), _approvals,
            new SessionMonitor(NullLogger<SessionMonitor>.Instance), NullLogger<CopilotApprovals>.Instance);
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3_600_000);
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, _phone);
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static JsonElement Body(string id, string tool = "bash", string args = """{"command":"terraform apply"}""", string session = "s1") =>
        JsonDocument.Parse($$"""{"request_id":"{{id}}","source":"github-copilot-cli","session_id":"{{session}}","tool_name":"{{tool}}","tool_args":{{args}},"cwd":"/infra/production"}""").RootElement.Clone();

    private static string Prop(object state, string name) =>
        JsonSerializer.SerializeToElement(state).GetProperty(name) is { ValueKind: not JsonValueKind.Null } v ? v.ToString() : "";

    private async Task<string> StatusAsync(string id, string want, string session = "s1")
    {
        for (var i = 0; i < 100; i++)
        {
            var status = Prop(_copilot.Get(id, session)!, "status");
            if (status == want) return status;
            await Task.Delay(50);
        }
        return Prop(_copilot.Get(id, session)!, "status");
    }

    private async Task<Approval> CardAsync()
    {
        for (var i = 0; i < 100; i++)
        {
            if (_approvals.Snapshot().FirstOrDefault() is { } a) return a;
            await Task.Delay(50);
        }
        throw new Xunit.Sdk.XunitException("no card reached the phone");
    }

    [Fact]
    public async Task ThePhoneApprovesExactlyThatRequestAndOnlyOnce()
    {
        var id = Guid.NewGuid().ToString();
        Assert.Equal(200, _copilot.Create(Body(id)).Status);
        var card = await CardAsync();
        Assert.Equal("Copilot CLI", card.Source);
        Assert.Equal("Run a command", card.Tool);
        Assert.Equal("terraform apply", card.Detail);
        Assert.Equal("/infra/production", card.Cwd);
        Assert.Equal("pending", Prop(_copilot.Get(id, "s1")!, "status"));

        Assert.True(_approvals.Decide(card.Id, "allow"));
        Assert.Equal("approved", await StatusAsync(id, "approved"));
        Assert.False(_approvals.Decide(card.Id, "deny"));
        Assert.Equal("approved", Prop(_copilot.Get(id, "s1")!, "status"));
    }

    [Fact]
    public async Task ADeclineIsDenied()
    {
        var id = Guid.NewGuid().ToString();
        _copilot.Create(Body(id));
        Assert.True(_approvals.Decide((await CardAsync()).Id, "deny"));
        Assert.Equal("denied", await StatusAsync(id, "denied"));
        Assert.Equal("denied", Prop(_copilot.Get(id, "s1")!, "decision"));
    }

    [Fact]
    public void AMalformedOrRepeatedRequestIsRefused()
    {
        Assert.Equal(400, _copilot.Create(Body("not-a-uuid")).Status);
        Assert.Equal(400, _copilot.Create(Body(Guid.NewGuid().ToString(), tool: "")).Status);
        var id = Guid.NewGuid().ToString();
        Assert.Equal(200, _copilot.Create(Body(id)).Status);
        Assert.Equal(409, _copilot.Create(Body(id)).Status);
        Assert.Equal(400, _copilot.Create(JsonDocument.Parse("[1]").RootElement).Status);
    }

    [Fact]
    public void ARequestIsBoundToItsSession()
    {
        var id = Guid.NewGuid().ToString();
        _copilot.Create(Body(id));
        Assert.Null(_copilot.Get(id, "another"));
        Assert.Null(_copilot.Get(id, null));
        Assert.False(_copilot.Cancel(id, "another"));
        Assert.Null(_copilot.Get(Guid.NewGuid().ToString(), "s1"));
    }

    [Fact]
    public async Task ACancelledRequestLeavesThePhoneAndCannotBeApproved()
    {
        var id = Guid.NewGuid().ToString();
        _copilot.Create(Body(id));
        var card = await CardAsync();
        Assert.True(_copilot.Cancel(id, "s1"));
        Assert.Equal("denied", Prop(_copilot.Get(id, "s1")!, "status"));
        Assert.Equal("cancelled", Prop(_copilot.Get(id, "s1")!, "reason"));
        for (var i = 0; i < 100 && _approvals.Snapshot().Count > 0; i++) await Task.Delay(50);
        Assert.Empty(_approvals.Snapshot());
        Assert.False(_approvals.Decide(card.Id, "allow"));
    }

    [Fact]
    public async Task ABridgeThatStopsPollingIsCancelled()
    {
        _copilot.StaleAfterMs = 100;
        var id = Guid.NewGuid().ToString();
        _copilot.Create(Body(id));
        await CardAsync();
        // no poll in between: every Get counts as the bridge being alive
        await Task.Delay(1500);
        Assert.Equal("denied", Prop(_copilot.Get(id, "s1")!, "status"));
        Assert.Equal("cancelled", Prop(_copilot.Get(id, "s1")!, "reason"));
    }

    [Fact]
    public async Task WithoutAPhoneTheBridgeIsToldToLetCopilotAsk()
    {
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, 0);
        var id = Guid.NewGuid().ToString();
        _copilot.Create(Body(id));
        Assert.Equal("skipped", await StatusAsync(id, "skipped"));
        Assert.Equal("no_phone", Prop(_copilot.Get(id, "s1")!, "reason"));
        Assert.Empty(_approvals.Snapshot());
    }

    [Fact]
    public async Task HistoryHoldsFinishedRequestsWithoutTheirArguments()
    {
        var id = Guid.NewGuid().ToString();
        _copilot.Create(Body(id, args: """{"command":"echo secret-value"}"""));
        _approvals.Decide((await CardAsync()).Id, "allow");
        await StatusAsync(id, "approved");
        var text = JsonSerializer.Serialize(_copilot.History());
        Assert.Contains(id, text);
        Assert.DoesNotContain("secret-value", text);
        Assert.DoesNotContain("/infra", text);
    }

    private sealed class Clock : TimeProvider
    {
        public long Now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Now);
    }

    private CopilotApprovals Make(string config, TimeProvider? clock = null, ApprovalStore? approvals = null)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, config);
        return new CopilotApprovals(new ConfigStore(path), approvals ?? _approvals,
            new SessionMonitor(NullLogger<SessionMonitor>.Instance), NullLogger<CopilotApprovals>.Instance, clock ?? TimeProvider.System);
    }

    private static async Task<JsonElement?> ReadAsync(Stream body, long? length)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Body = body;
        ctx.Request.ContentLength = length;
        return await CopilotApprovals.ReadBody(ctx.Request);
    }

    [Fact]
    public async Task ABodyOverTheLimitIsRefusedEvenWithoutAContentLength()
    {
        var big = new MemoryStream(new byte[CopilotApprovals.MaxBody + 1].Select(_ => (byte)'1').ToArray());
        Assert.Null(await ReadAsync(big, null));
        Assert.Null(await ReadAsync(new MemoryStream("{}"u8.ToArray()), CopilotApprovals.MaxBody + 1));
        Assert.NotNull(await ReadAsync(new MemoryStream("{}"u8.ToArray()), null));
    }

    [Fact]
    public void TooManyWaitingRequestsAreRefusedAndARepeatedIdIsStillAConflict()
    {
        var first = Guid.NewGuid().ToString();
        Assert.Equal(200, _copilot.Create(Body(first)).Status);
        for (var i = 1; i < CopilotApprovals.MaxPending; i++) Assert.Equal(200, _copilot.Create(Body(Guid.NewGuid().ToString())).Status);
        Assert.Equal(429, _copilot.Create(Body(Guid.NewGuid().ToString())).Status);
        Assert.Equal(409, _copilot.Create(Body(first)).Status);
    }

    [Fact]
    public async Task ConcurrentRequestsCannotPassTheLimit()
    {
        var bodies = Enumerable.Range(0, 60).Select(_ => Body(Guid.NewGuid().ToString())).ToList();
        var results = await Task.WhenAll(bodies.Select(b => Task.Run(() => _copilot.Create(b).Status)));
        Assert.Equal(CopilotApprovals.MaxPending, results.Count(r => r == 200));
        Assert.Equal(60 - CopilotApprovals.MaxPending, results.Count(r => r == 429));
    }

    [Fact]
    public async Task ADisabledSettingLetsCopilotAsk()
    {
        var copilot = Make("""{"claude":{"phoneApprovals":false}}""");
        var id = Guid.NewGuid().ToString();
        copilot.Create(Body(id));
        for (var i = 0; i < 100 && Prop(copilot.Get(id, "s1")!, "status") == "pending"; i++) await Task.Delay(50);
        Assert.Equal("skipped", Prop(copilot.Get(id, "s1")!, "status"));
        Assert.Equal("disabled", Prop(copilot.Get(id, "s1")!, "reason"));
        Assert.Empty(_approvals.Snapshot());
    }

    [Fact]
    public async Task AComputerInUseLetsCopilotAskWhenOnlyWhenAway()
    {
        // Idle is the machine's real idle time: a PC left alone for a minute is "away" and the request goes to the phone
        if (Idle.Seconds() >= 60) return;
        var copilot = Make("""{"claude":{"phoneApprovals":true,"onlyWhenAway":true}}""");
        var id = Guid.NewGuid().ToString();
        copilot.Create(Body(id));
        for (var i = 0; i < 100 && Prop(copilot.Get(id, "s1")!, "status") == "pending"; i++) await Task.Delay(50);
        Assert.Equal("skipped", Prop(copilot.Get(id, "s1")!, "status"));
        Assert.Equal("computer_in_use", Prop(copilot.Get(id, "s1")!, "reason"));
    }

    [Fact]
    public async Task NoAnswerInTimeEndsAsExpired()
    {
        // the card's deadline is 10 s out; the approval store's clock runs 9.9 s ahead so the wait is short
        var ahead = new Clock { Now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 9_900 };
        var push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "expiry-push.json"));
        var copilot = Make("""{"claude":{"phoneApprovals":true,"onlyWhenAway":false}}""",
            approvals: new ApprovalStore(push, NullLogger<ApprovalStore>.Instance, ahead));
        var id = Guid.NewGuid().ToString();
        copilot.Create(JsonDocument.Parse($$"""{"request_id":"{{id}}","session_id":"s1","tool_name":"bash","tool_args":{"command":"ls"},"timeout_sec":10}""").RootElement.Clone());
        for (var i = 0; i < 100 && Prop(copilot.Get(id, "s1")!, "status") == "pending"; i++) await Task.Delay(50);
        Assert.Equal("expired", Prop(copilot.Get(id, "s1")!, "status"));
        Assert.Equal("timeout", Prop(copilot.Get(id, "s1")!, "reason"));
        Assert.Equal("", Prop(copilot.Get(id, "s1")!, "decision"));
    }

    [Fact]
    public async Task FinishedRequestsAreForgottenAfterTheRetentionPeriod()
    {
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, 0);
        var clock = new Clock();
        var copilot = Make("""{"claude":{"phoneApprovals":true,"onlyWhenAway":false}}""", clock);
        var id = Guid.NewGuid().ToString();
        copilot.Create(Body(id));
        for (var i = 0; i < 100 && Prop(copilot.Get(id, "s1")!, "status") == "pending"; i++) await Task.Delay(50);
        Assert.Equal("skipped", Prop(copilot.Get(id, "s1")!, "status"));

        clock.Now += 59 * 60_000;
        copilot.Create(Body(Guid.NewGuid().ToString()));
        Assert.NotNull(copilot.Get(id, "s1"));
        clock.Now += 2 * 60_000;
        copilot.Create(Body(Guid.NewGuid().ToString()));
        Assert.Null(copilot.Get(id, "s1"));
    }

    [Theory]
    [InlineData("bash", """{"command":"ls"}""", "Bash", "command")]
    [InlineData("powershell", """{"command":"dir"}""", "Bash", "command")]
    [InlineData("edit", """{"path":"/a.txt","old_str":"x","new_str":"y"}""", "Edit", "file_path")]
    [InlineData("create", """{"path":"/a.txt","file_text":"hi"}""", "Write", "file_path")]
    [InlineData("view", """{"path":"/a.txt"}""", "Read", "file_path")]
    [InlineData("web_fetch", """{"url":"https://example.com"}""", "WebFetch", "url")]
    [InlineData("custom_tool", """{"x":1}""", "custom_tool", "x")]
    public void ToolsAreShownAsTheirClaudeEquivalents(string tool, string args, string name, string field)
    {
        var request = CopilotApprovals.ToPermissionRequest(tool, (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(args)!, "/w", "s");
        Assert.Equal(name, request.GetProperty("tool_name").GetString());
        Assert.True(request.GetProperty("tool_input").TryGetProperty(field, out _));
    }
}
