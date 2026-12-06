using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// Mistral Vibe permission prompts (approach B, #1314): the app-server registry under the Vibe home is read,
/// each open callback is offered to the phone through ApprovalStore with only source + tool name + the callback's
/// own choices (never values or context), and the picked choice is posted back verbatim as pending_callback_answer.
/// A callback answered in the terminal first disappears from the read: the offer is withdrawn, nothing is posted.
/// </summary>
[Collection("Approval request expiry")] // shares the static PhoneLastSeen with the other approval tests
public sealed class VibeApprovalsTests : IDisposable
{
    private sealed class Clock : TimeProvider
    {
        public long Now = 100_000;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Now);
    }

    /// <summary>The fake peer transport: records every request line, answers from a queue of replies
    /// (a null reply = the peer did not answer). Without a queued reply it answers an empty list.</summary>
    private sealed class FakePeer
    {
        public readonly List<string> Lines = [];
        public readonly Queue<string?> Replies = new();
        public Task<string?> Request(int port, string line, CancellationToken ct)
        {
            lock (Lines) Lines.Add(line);
            lock (Replies) return Task.FromResult(Replies.Count > 0 ? Replies.Dequeue() : """{"entries":[]}""");
        }
    }

    private const string ApprovalOne = """
        {"entries":[{"sessionId":"ses_1","title":"Fix the login","cwd":"/home/u/proj","project":{"name":"proj"},"openedAt":100,
          "callback":{"callbackId":"cb_1","kind":"approval","detail":{"choices":["approve","approve_for_session","approve_permanently","deny","cancel_turn"],"toolName":"bash"}}}]}
        """;

    private const string QuestionOne = """
        {"entries":[{"sessionId":"ses_2","title":null,"cwd":null,"openedAt":101,
          "callback":{"callbackId":"cb_2","kind":"user_input","detail":{"choices":["yes","no"],"toolName":null}}}]}
        """;

    private readonly Clock _clock = new();
    private readonly long _phone = Interlocked.Read(ref ApprovalStore.PhoneLastSeen);
    private readonly string _dir = Directory.CreateTempSubdirectory("pb-vibe-approvals-").FullName;
    private readonly PushStore _events;

    public VibeApprovalsTests()
    {
        _events = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "events.json"));
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, long.MaxValue);
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, _phone);
        _events.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    /// <summary>A temp Vibe home whose app-server registry holds one peer (4242 on port 4321, token tok-1).</summary>
    private string VibeHome()
    {
        var home = Path.Combine(_dir, "vibehome");
        var reg = Path.Combine(home, "active", "app-servers");
        Directory.CreateDirectory(reg);
        File.WriteAllText(Path.Combine(reg, "4242.json"), """{"processId":4242,"port":4321,"token":"tok-1"}""");
        return home;
    }

    private VibeApprovals Monitor(ApprovalStore store, FakePeer peer, bool phoneApprovals = true, bool widgetGate = true)
    {
        var cfg = Path.Combine(_dir, "cfg-" + Guid.NewGuid().ToString("N") + ".json");
        var widget = widgetGate ? """{"id":"w","type":"sessions","options":{"vibeApprovals":true}}""" : """{"id":"w","type":"sessions"}""";
        File.WriteAllText(cfg, $$"""
            {"vibe":{"phoneApprovals":{{(phoneApprovals ? "true" : "false")}},"timeoutSec":90},
             "pages":[{"id":"p","title":"P","enabled":true,"widgets":[{{widget}}]}]}
            """);
        return new VibeApprovals(store, NullLogger<VibeApprovals>.Instance,
            config: new ConfigStore(cfg), peer: peer.Request, clock: _clock, vibeHome: VibeHome());
    }

    private ApprovalStore Store() => new(_events, NullLogger<ApprovalStore>.Instance, _clock);

    private static async Task<string?> WaitForLine(FakePeer peer, string contains)
    {
        for (var i = 0; i < 100; i++)
        {
            lock (peer.Lines) if (peer.Lines.FirstOrDefault(l => l.Contains(contains, StringComparison.Ordinal)) is { } hit) return hit;
            await Task.Delay(20);
        }
        return null;
    }

    /// <summary>Waits until the store's pending cards drain (a withdrawn offer leaves the snapshot on its own
    /// continuation, not synchronously inside PollOnceAsync).</summary>
    private static async Task WaitForEmpty(ApprovalStore store)
    {
        for (var i = 0; i < 100 && store.Snapshot().Count > 0; i++) await Task.Delay(20);
    }

    [Fact]
    public async Task OrdinaryApprovalIsOfferedWithChoicesVerbatimAndAnsweredVerbatim()
    {
        var peer = new FakePeer();
        peer.Replies.Enqueue(ApprovalOne);
        var store = Store();
        var monitor = Monitor(store, peer);

        await monitor.PollOnceAsync(CancellationToken.None);

        var card = Assert.Single(store.Snapshot());
        Assert.Equal("Mistral Vibe", card.Source);
        Assert.Equal("bash", card.Tool);                       // the tool name is the card title (allowed, not a value)
        Assert.Equal("question", card.Kind);
        Assert.Equal(["approve", "approve_for_session", "approve_permanently", "deny", "cancel_turn"],
            card.Options!.Select(o => o.Value).ToArray());     // the callback's choices, verbatim
        Assert.True(card.HighRisk);                            // bash is a write-class tool
        // no values or context reach the phone: the payload's title/cwd/project never appear on the card
        Assert.Equal("", card.Cwd);
        Assert.Equal("", card.Project);
        Assert.Equal("", card.Detail);
        Assert.DoesNotContain("/home/u/proj", JsonSerializer.Serialize(card));
        Assert.DoesNotContain("Fix the login", JsonSerializer.Serialize(card));

        // the read went out as one token-authenticated pending_callbacks line
        var read = Assert.Single(peer.Lines, l => l.Contains("pending_callbacks", StringComparison.Ordinal));
        using (var doc = JsonDocument.Parse(read))
        {
            Assert.Equal("tok-1", doc.RootElement.GetProperty("token").GetString());
            Assert.Equal("pending_callbacks", doc.RootElement.GetProperty("method").GetString());
        }

        // the phone picks "deny": posted back verbatim as the answer output
        Assert.True(store.Decide(card.Id, "answer", "deny"));
        var answer = await WaitForLine(peer, "pending_callback_answer");
        Assert.NotNull(answer);
        using var doc2 = JsonDocument.Parse(answer!);
        var a = doc2.RootElement.GetProperty("answer");
        Assert.Equal("ses_1", a.GetProperty("sessionId").GetString());
        Assert.Equal("cb_1", a.GetProperty("callbackId").GetString());
        Assert.Equal("approval", a.GetProperty("kind").GetString());
        Assert.Equal("deny", a.GetProperty("output").GetString());
    }

    private const string McpApproval = """
        {"entries":[{"sessionId":"ses_9","title":"t","cwd":"/x","openedAt":100,
          "callback":{"callbackId":"cb_mcp","kind":"approval","detail":{"choices":["approve","deny"],"toolName":"mcp_github_create_issue"}}}]}
        """;

    [Fact]
    public async Task McpCallbackIsOfferedHighRiskAndAnsweredVerbatim()
    {
        var peer = new FakePeer();
        peer.Replies.Enqueue(McpApproval);
        var store = Store();
        var monitor = Monitor(store, peer);

        await monitor.PollOnceAsync(CancellationToken.None);

        var card = Assert.Single(store.Snapshot());
        Assert.Equal("mcp_github_create_issue", card.Tool);
        Assert.True(card.HighRisk); // every mcp_* tool is high risk
        Assert.Equal("", card.Session); // the session id stays on this machine
        Assert.True(store.Decide(card.Id, "answer", "approve"));
        var answer = await WaitForLine(peer, "pending_callback_answer");
        Assert.NotNull(answer);
        using var doc = JsonDocument.Parse(answer!);
        Assert.Equal("approve", doc.RootElement.GetProperty("answer").GetProperty("output").GetString());
        Assert.Equal("cb_mcp", doc.RootElement.GetProperty("answer").GetProperty("callbackId").GetString());
    }

    [Fact]
    public async Task SwitchOffWithdrawsExistingOffers()
    {
        var peer = new FakePeer();
        peer.Replies.Enqueue(ApprovalOne);
        var store = Store();
        var cfg = Path.Combine(_dir, "cfg-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(cfg, """
            {"vibe":{"phoneApprovals":true,"timeoutSec":90},
             "pages":[{"id":"p","title":"P","enabled":true,"widgets":[{"id":"w","type":"sessions","options":{"vibeApprovals":true}}]}]}
            """);
        var monitor = new VibeApprovals(store, NullLogger<VibeApprovals>.Instance,
            config: new ConfigStore(cfg), peer: peer.Request, clock: _clock, vibeHome: VibeHome());

        await monitor.PollOnceAsync(CancellationToken.None);
        Assert.Single(store.Snapshot());

        // the switch goes off: the next poll withdraws the cards already on the phone
        File.WriteAllText(cfg, """
            {"vibe":{"phoneApprovals":false,"timeoutSec":90},
             "pages":[{"id":"p","title":"P","enabled":true,"widgets":[{"id":"w","type":"sessions","options":{"vibeApprovals":true}}]}]}
            """);
        File.SetLastWriteTimeUtc(cfg, DateTime.UtcNow.AddSeconds(1));
        peer.Replies.Enqueue("""{"entries":[]}""");
        await monitor.PollOnceAsync(CancellationToken.None);
        await WaitForEmpty(store);

        Assert.Empty(store.Snapshot());
        Assert.DoesNotContain(peer.Lines, l => l.Contains("pending_callback_answer", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UserInputCallbackIsOfferedWithItsOwnChoices()
    {
        var peer = new FakePeer();
        peer.Replies.Enqueue(QuestionOne);
        var store = Store();
        var monitor = Monitor(store, peer);

        await monitor.PollOnceAsync(CancellationToken.None);

        var card = Assert.Single(store.Snapshot());
        Assert.Equal("Vibe has a question", card.Tool);
        Assert.Equal(["yes", "no"], card.Options!.Select(o => o.Value).ToArray());
        Assert.False(card.HighRisk); // no tool name: not a write
    }

    [Theory]
    [InlineData("bash", true)]
    [InlineData("process_start", true)]
    [InlineData("edit", true)]
    [InlineData("write", true)]
    [InlineData("mcp_github_create_issue", true)]
    [InlineData("some_future_tool", true)]
    [InlineData("read", false)]
    [InlineData("grep", false)]
    [InlineData(null, true)] // unknown = high risk, fail-closed
    public void HighRiskIsFailClosed(string? tool, bool expected) =>
        Assert.Equal(expected, VibeApprovals.IsHighRisk(tool));

    [Fact]
    public async Task NoPhoneMeansNoReadsAndNoOffers()
    {
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, 0);
        var peer = new FakePeer();
        peer.Replies.Enqueue(ApprovalOne);
        var store = Store();
        var monitor = Monitor(store, peer);

        await monitor.PollOnceAsync(CancellationToken.None);

        Assert.Empty(store.Snapshot());
        Assert.Empty(peer.Lines);
    }

    [Fact]
    public async Task SwitchOffOrWidgetOffMeansNoReads()
    {
        var peer = new FakePeer();
        peer.Replies.Enqueue(ApprovalOne);
        var store = Store();

        await Monitor(store, peer, phoneApprovals: false).PollOnceAsync(CancellationToken.None);
        await Monitor(store, peer, widgetGate: false).PollOnceAsync(CancellationToken.None);

        Assert.Empty(store.Snapshot());
        Assert.Empty(peer.Lines);
    }

    [Fact]
    public async Task TimeoutWithdrawsAndPostsNothing()
    {
        var peer = new FakePeer();
        peer.Replies.Enqueue(ApprovalOne);
        peer.Replies.Enqueue(ApprovalOne); // the callback stays open
        var store = Store();
        var monitor = Monitor(store, peer);

        await monitor.PollOnceAsync(CancellationToken.None);
        var card = Assert.Single(store.Snapshot());

        // the window runs out (the clock moves past expiresAt); the callback is still open but not re-offered
        _clock.Now += 91_000;
        await monitor.PollOnceAsync(CancellationToken.None);
        await WaitForEmpty(store);

        Assert.Empty(store.Snapshot()); // withdrawn
        Assert.DoesNotContain(peer.Lines, l => l.Contains("pending_callback_answer", StringComparison.Ordinal)); // nothing posted
        Assert.Equal(2, peer.Lines.Count(l => l.Contains("pending_callbacks", StringComparison.Ordinal))); // read, not re-offered
        _ = card;
    }

    [Fact]
    public async Task CallbackAnsweredInTerminalIsWithdrawnWithoutPosting()
    {
        var peer = new FakePeer();
        peer.Replies.Enqueue(ApprovalOne);
        peer.Replies.Enqueue("""{"entries":[]}"""); // next read: gone
        var store = Store();
        var monitor = Monitor(store, peer);

        await monitor.PollOnceAsync(CancellationToken.None);
        Assert.Single(store.Snapshot());

        await monitor.PollOnceAsync(CancellationToken.None);
        await WaitForEmpty(store);

        Assert.Empty(store.Snapshot());
        Assert.DoesNotContain(peer.Lines, l => l.Contains("pending_callback_answer", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnreachablePeerKeepsItsCards()
    {
        var peer = new FakePeer();
        peer.Replies.Enqueue(ApprovalOne);
        peer.Replies.Enqueue(null); // the peer does not answer this round
        var store = Store();
        var monitor = Monitor(store, peer);

        await monitor.PollOnceAsync(CancellationToken.None);
        Assert.Single(store.Snapshot());

        await monitor.PollOnceAsync(CancellationToken.None);

        Assert.Single(store.Snapshot()); // an unread peer is not an empty one: the card stays
    }

    [Theory]
    [InlineData(0, "tok", false)]
    [InlineData(70000, "tok", false)]
    [InlineData(4321, "", false)]
    [InlineData(4321, null, false)]
    [InlineData(4321, "tok", true)]
    public void OnlyValidLoopbackPeersAreKept(int port, string? token, bool expected) =>
        Assert.Equal(expected, VibeApprovals.IsLoopbackPeer(port, token));

    [Fact]
    public async Task BadRegistrationsAreSkipped()
    {
        var home = VibeHome();
        var reg = Path.Combine(home, "active", "app-servers");
        File.WriteAllText(Path.Combine(reg, "1.json"), """{"processId":1,"port":0,"token":"x"}""");     // port 0
        File.WriteAllText(Path.Combine(reg, "2.json"), """{"processId":2,"port":5000,"token":""}""");    // no token
        File.WriteAllText(Path.Combine(reg, "3.json"), """not json""");                                 // unreadable
        File.WriteAllText(Path.Combine(reg, "4.json"), """{"processId":4,"port":6000,"token":"y"}""");   // valid
        var peer = new FakePeer();
        var store = Store();
        var cfg = Path.Combine(_dir, "cfg-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(cfg, """
            {"vibe":{"phoneApprovals":true,"timeoutSec":90},
             "pages":[{"id":"p","title":"P","enabled":true,"widgets":[{"id":"w","type":"sessions","options":{"vibeApprovals":true}}]}]}
            """);
        var monitor = new VibeApprovals(store, NullLogger<VibeApprovals>.Instance,
            config: new ConfigStore(cfg), peer: peer.Request, clock: _clock, vibeHome: home);

        await monitor.PollOnceAsync(CancellationToken.None);

        // only the two valid registrations were asked (4242.json from VibeHome() and 4.json here)
        Assert.Equal(2, peer.Lines.Count);
        Assert.DoesNotContain(peer.Lines, l => l.Contains("\"token\":\"x\"", StringComparison.Ordinal));
        Assert.All(peer.Lines, l => Assert.Contains("pending_callbacks", l, StringComparison.Ordinal));
    }

    [Fact]
    public void ParseCallbacksReadsCamelCaseAndIgnoresUnknownFields()
    {
        var reg = new VibeApprovals.Registration(4242, 4321, "tok-1");
        var list = VibeApprovals.ParseCallbacks(ApprovalOne, reg);
        var cb = Assert.Single(list!);
        Assert.Equal("ses_1", cb.SessionId);
        Assert.Equal("cb_1", cb.CallbackId);
        Assert.Equal("approval", cb.Kind);
        Assert.Equal("bash", cb.ToolName);
        Assert.Equal(5, cb.Choices.Length);

        Assert.Null(VibeApprovals.ParseCallbacks("""{"nope":1}""", reg));   // not a read reply
        Assert.Null(VibeApprovals.ParseCallbacks("""not json""", reg));
        // a partial entry makes the whole read unread, not a partial list
        Assert.Null(VibeApprovals.ParseCallbacks("""{"entries":[{"sessionId":"s"}]}""", reg));
        Assert.Null(VibeApprovals.ParseCallbacks("""{"entries":[{"sessionId":"s","callback":{"kind":"approval"}}]}""", reg));
    }
}
