using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public sealed class SlackMonitorTests : IDisposable
{
    private const string Token = "xoxp-test-token-1";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pb-slack-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTime _time = new(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000));
    private readonly FakeSlack _slack = new();
    private readonly ListLogger<SlackMonitor> _log = new();
    private readonly PushStore _push;

    public SlackMonitorTests()
    {
        Directory.CreateDirectory(_dir);
        _push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "data.json"));
    }

    public void Dispose()
    {
        _push.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }

    // ---------------------------------------------------------------- set-up

    private static string Json(bool enabled = true, string? token = Token, bool widget = true, bool pageEnabled = true, bool text = true, bool toast = false) =>
        JsonSerializer.Serialize(new
        {
            slack = new { enabled, token },
            // the agent keeps one page on, so the widget's page is the second one
            pages = new[]
            {
                new { id = "home", title = "Home", enabled = true, widgets = Array.Empty<object>() },
                new { id = "p", title = "P", enabled = pageEnabled, widgets = widget ? new object[] { new { id = "s", type = "slack", x = 0, y = 0, w = 4, h = 4, options = new { text, toast } } } : [] },
            },
        });

    private (ConfigStore Store, SlackMonitor Monitor) Start(string json)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, json);
        var store = new ConfigStore(path);
        return (store, new SlackMonitor(store, _push, _log, _slack, _time));
    }

    private string Ts(int minutesAgo, int n = 0) => $"{_time.Now.AddMinutes(-minutesAgo).ToUnixTimeSeconds()}.{n:000000}";

    private static JsonObject Match(string channel, string ts, string user = "UANN", string text = "hello", bool im = false,
        bool mpim = false, string? name = null, string? thread = null, string? username = null, bool unnamed = false) => new()
        {
            ["ts"] = ts,
            ["user"] = user,
            ["username"] = username ?? user.ToLowerInvariant(),
            ["text"] = text,
            ["permalink"] = $"https://team.slack.com/archives/{channel}/p1" + (thread is null ? "" : $"?thread_ts={thread}&cid={channel}"),
            ["channel"] = new JsonObject
            {
                ["id"] = channel,
                ["name"] = unnamed ? null : name ?? (im ? user : "general"),
                ["is_im"] = im,
                ["is_mpim"] = mpim,
                ["user"] = im ? user : null,
            },
        };

    // ---------------------------------------------------------------- when it asks

    [Theory]
    [InlineData(false, Token, true, true)]   // Slack off
    [InlineData(true, null, true, true)]     // no token
    [InlineData(true, Token, false, true)]   // no widget
    [InlineData(true, Token, true, false)]   // the widget's page is off
    [InlineData(true, "xoxb-bot-token", true, true)] // not a user token: never sent
    public async Task NoRequestWithoutTokenSlackOrWidget(bool enabled, string? token, bool widget, bool pageEnabled)
    {
        var (_, monitor) = Start(Json(enabled, token, widget, pageEnabled));
        Assert.Equal((false, 0, (long?)null), monitor.Refresh()); // a tap is refused without a wait on the phone
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        Assert.Empty(monitor.Snapshot(true).Items);
        Assert.Null(monitor.Snapshot(true).Checked);
    }

    [Fact]
    public async Task RequestsGoOnlyToSlackWithTheTokenInTheHeader()
    {
        _slack.Direct.Add(Match("D1", Ts(1), im: true));
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.NotEmpty(_slack.Calls);
        Assert.All(_slack.Calls, c =>
        {
            Assert.StartsWith("https://slack.com/api/", c.Uri.AbsoluteUri);
            Assert.Equal("Bearer " + Token, c.Auth);
            Assert.DoesNotContain(Token, c.Uri.AbsoluteUri);
        });
        Assert.Equal("auth.test", _slack.Calls[0].Method);
        Assert.Equal(2, _slack.Calls.Count(c => c.Method == "search.messages"));

        // auth.test once per token; the next poll waits a minute
        _slack.Calls.Clear();
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        _time.Now += TimeSpan.FromSeconds(61);
        await monitor.Tick(CancellationToken.None);
        Assert.DoesNotContain(_slack.Calls, c => c.Method == "auth.test");
        Assert.Equal(2, _slack.Calls.Count(c => c.Method == "search.messages"));
    }

    [Fact]
    public void TheProductionHandlerFollowsNoRedirect() => Assert.False(SlackMonitor.CreateHandler().AllowAutoRedirect);

    // ---------------------------------------------------------------- what it shows

    [Fact]
    public async Task MatchesAreMergedWithoutDuplicatesAndOwnMessagesLeftOut()
    {
        var dm = Match("D1", Ts(2), im: true, text: "<@UME> look");
        _slack.Mentions.Add(dm);
        _slack.Direct.Add(dm.DeepClone().AsObject());           // the same message in both searches
        _slack.Direct.Add(Match("D1", Ts(1), user: "UME", im: true)); // your own message
        _slack.Mentions.Add(Match("C1", Ts(3), user: "UBOB", text: "hey <@UME>"));
        _slack.ConversationMarks["D1"] = "1.000000";
        _slack.ConversationMarks["C1"] = "1.000000";
        _slack.People["UANN"] = "Ann";
        _slack.People["UBOB"] = "Bob";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        _time.Now += TimeSpan.FromMinutes(1);
        await monitor.Tick(CancellationToken.None);

        var s = monitor.Snapshot(true);
        Assert.True(s.Connected);
        Assert.Equal(2, s.Count);
        Assert.Equal(2, s.Items.Count);
        var first = s.Items[0]; // newest first
        Assert.Equal(new SlackMessage("dm", "Ann", "Ann", first.At, "@me look"), first);
        Assert.Equal(new SlackMessage("mention", "Bob", "#general", s.Items[1].At, "hey @me"), s.Items[1]);

        // the phone gets five fields per item, nothing else
        var json = JsonSerializer.SerializeToElement(first, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(new[] { "kind", "sender", "conversation", "at", "text" }, json.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task AMatchOfTypeImIsADirectMessage()
    {
        var dm = Match("D1", Ts(1));
        dm["type"] = "im";
        dm["channel"]!.AsObject().Remove("is_im");
        _slack.Direct.Add(dm);
        _slack.ConversationMarks["D1"] = "1.000000";
        _slack.People["UANN"] = "Ann";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        var item = Assert.Single(monitor.Snapshot(true).Items);
        Assert.Equal(("dm", "Ann", "Ann"), (item.Kind, item.Sender, item.Conversation)); // the sender is the conversation
    }

    [Fact]
    public async Task ItemsWaitForTheirReadMarkAndOnlyTwentyMarksAreFetchedPerPoll()
    {
        for (var i = 0; i < 25; i++)
        {
            _slack.Direct.Add(Match("D" + i, Ts(10 + i), im: true));
            _slack.ConversationMarks["D" + i] = "1.000000";
        }
        _slack.Direct.Add(Match("D99", Ts(5), im: true));
        _slack.ConversationMarks["D99"] = Ts(4); // read: after this item
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(20, _slack.Calls.Count(c => c.Method == "conversations.info"));
        var first = monitor.Snapshot(true);
        Assert.True(first.Count < 21);
        Assert.Equal(first.Count, first.Items.Count);

        _time.Now += TimeSpan.FromMinutes(1);
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(25, monitor.Snapshot(true).Count); // all marks fetched; D99 is read
    }

    [Fact]
    public async Task OnTheFirstPollTheNewestConversationsGetTheirReadMarksFirst()
    {
        for (var i = 24; i >= 0; i--) // oldest first, so the order found is not the order wanted
        {
            _slack.Direct.Add(Match("D" + i, Ts(10 + i), im: true, text: "message " + i));
            _slack.ConversationMarks["D" + i] = "1.000000";
        }
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        var s = monitor.Snapshot(true);
        Assert.Equal(20, s.Count);
        Assert.Equal("message 0", s.Items[0].Text);
        Assert.Equal(Enumerable.Range(0, 20).Select(i => "message " + i), s.Items.Select(i => i.Text));
    }

    [Fact]
    public async Task AReplyInAThreadWithoutAReadMarkUsesItsConversationsMark()
    {
        var parent = Ts(60);
        _slack.Mentions.Add(Match("C1", Ts(30), thread: parent, text: "<@UME> in a thread"));
        _slack.ThreadMarks["C1:" + parent] = null; // a thread you do not follow: no last_read
        _slack.ConversationMarks["C1"] = Ts(20);   // the conversation is read after the reply
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None); // the thread's mark
        await Poll(monitor);                        // then the conversation's
        Assert.Contains(_slack.Calls, c => c.Method == "conversations.info" && c.Uri.Query.Contains("channel=C1"));
        Assert.Equal(0, monitor.Snapshot(true).Count);

        _slack.ConversationMarks["C1"] = Ts(40); // "Mark unread" in Slack: before the reply
        await Poll(monitor);
        Assert.Equal(1, monitor.Snapshot(true).Count);
    }

    [Fact]
    public async Task AMentionInAChannelWithoutAReadMarkIsNotShownOrToasted()
    {
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the toast baseline
        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Mentions.Add(Match("C1", Ts(0), text: "<@UME> hello"));
        _slack.ConversationMarks["C1"] = null; // a channel you have not joined: conversations.info gives no last_read
        await monitor.Tick(CancellationToken.None);
        Assert.Contains(_slack.Calls, c => c.Method == "conversations.info");
        Assert.Equal(0, monitor.Snapshot(true).Count);
        Assert.Empty(monitor.Snapshot(true).Items);
        Assert.Empty(Toasts());
    }

    [Fact]
    public async Task ANewItemInAJustCheckedConversationGetsItsMarkRefreshedInTheNextPoll()
    {
        // 41 unread conversations: poll 1 checks the newest 20, poll 2 the next 20 (D20 among them), 1 waits
        for (var i = 0; i < 41; i++)
        {
            _slack.Direct.Add(Match("D" + i, Ts(100 + i), im: true));
            _slack.ConversationMarks["D" + i] = "1.000000";
        }
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        await Poll(monitor);
        Assert.Equal(40, monitor.Snapshot(true).Count);

        // a new message in D20, just checked, that you already read on the computer
        _time.Now += TimeSpan.FromSeconds(30);
        _slack.Direct.Add(Match("D20", Ts(0), im: true, text: "read already"));
        _slack.ConversationMarks["D20"] = Ts(0);
        _time.Now += TimeSpan.FromSeconds(30);
        _slack.Calls.Clear();
        await monitor.Tick(CancellationToken.None);
        Assert.Contains(_slack.Calls, c => c.Method == "conversations.info" && c.Uri.Query.Contains("channel=D20"));
        Assert.DoesNotContain(monitor.Snapshot(true).Items, i => i.Text == "read already");
    }

    [Fact]
    public async Task AReadMarkMovedBackInSlackShowsAtTheNextPoll()
    {
        _slack.Direct.Add(Match("D1", Ts(5), im: true));
        _slack.ConversationMarks["D1"] = Ts(0); // read
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(0, monitor.Snapshot(true).Count);
        Assert.Equal(1, _slack.Calls.Count(c => c.Method == "conversations.info"));

        _slack.ConversationMarks["D1"] = Ts(10); // "Mark unread" in Slack
        await Poll(monitor);
        Assert.Equal(2, _slack.Calls.Count(c => c.Method == "conversations.info"));
        Assert.Equal(1, monitor.Snapshot(true).Count);
    }

    [Fact]
    public async Task AnItemWithoutAReadMarkIsNotShownAndItsMarksAreNotFetchedEveryPoll()
    {
        var parent = Ts(60);
        _slack.Mentions.Add(Match("C1", Ts(30), thread: parent, text: "<@UME> in a thread"));
        _slack.ThreadMarks["C1:" + parent] = null; // a thread you do not follow
        _slack.ConversationMarks["C1"] = null;     // in a channel you have not joined
        var (_, monitor) = Start(Json());
        for (var poll = 0; poll < 5; poll++)
        {
            if (poll == 2) // the thread's mark, then the conversation's: Slack keeps neither
            {
                Assert.Contains(_slack.Calls, c => c.Method == "conversations.replies");
                Assert.Contains(_slack.Calls, c => c.Method == "conversations.info");
                _slack.Calls.Clear();
            }
            await Poll(monitor);
            Assert.Equal(0, monitor.Snapshot(true).Count);
            Assert.Empty(monitor.Snapshot(true).Items);
        }
        Assert.DoesNotContain(_slack.Calls, c => c.Method.StartsWith("conversations.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUnavailableReadMarkLookupDropsTheCachedMark()
    {
        _slack.Direct.Add(Match("D1", Ts(5), im: true, text: "old"));
        _slack.ConversationMarks["D1"] = "1.000000"; // an old mark: everything after it is unread
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Equal("old", Assert.Single(monitor.Snapshot(true).Items).Text);

        // a new message, and the conversation's lookup is now not_in_channel
        _slack.Direct.Add(Match("D1", Ts(0), im: true, text: "new"));
        _slack.Override = m => m == "conversations.info" ? FakeSlack.Respond(FakeSlack.Error("not_in_channel")) : null;
        await Poll(monitor);
        Assert.True(monitor.Snapshot(true).Connected);
        Assert.Empty(monitor.Snapshot(true).Items); // not judged on the old mark: no mark, so not shown

        _slack.Calls.Clear();
        await Poll(monitor); // and not looked up again at every poll
        Assert.DoesNotContain(_slack.Calls, c => c.Method == "conversations.info");
    }

    [Fact]
    public async Task AThreadIsNotJudgedOnItsConversationsCachedMarkOnceThatLookupIsUnavailable()
    {
        var parent = Ts(60);
        _slack.Mentions.Add(Match("C1", Ts(30), thread: parent, text: "<@UME> old reply"));
        _slack.ThreadMarks["C1:" + parent] = null;   // a thread you do not follow: its conversation's mark counts
        _slack.ConversationMarks["C1"] = "1.000000"; // an old mark
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None); // the thread's mark
        await Poll(monitor);                        // then the conversation's
        Assert.Equal(1, monitor.Snapshot(true).Count);

        _slack.Mentions.Add(Match("C1", Ts(0), thread: parent, text: "<@UME> new reply"));
        _slack.Override = m => m == "conversations.info" ? FakeSlack.Respond(FakeSlack.Error("not_in_channel")) : null;
        _slack.Calls.Clear();
        await Poll(monitor);
        Assert.Contains(_slack.Calls, c => c.Method == "conversations.info");
        Assert.True(monitor.Snapshot(true).Connected);
        Assert.Equal(0, monitor.Snapshot(true).Count);
        Assert.Empty(monitor.Snapshot(true).Items);
    }

    [Fact]
    public async Task ASearchAtItsCapWhoseOldestMatchIsReadGivesNoPlus()
    {
        for (var i = 0; i < 50; i++) _slack.Mentions.Add(Match("C" + (i % 3), Ts(100 + i)));
        _slack.ConversationMarks["C0"] = _slack.ConversationMarks["C1"] = _slack.ConversationMarks["C2"] = Ts(0); // all read
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.False(monitor.Snapshot(true).Capped);
        Assert.Equal(0, monitor.Snapshot(true).Count);
    }

    [Fact]
    public async Task ASearchAtItsCapWhoseOldestMatchIsUnreadGivesAPlus()
    {
        for (var i = 0; i < 49; i++) _slack.Mentions.Add(Match("CREAD", Ts(100 + i)));
        _slack.Mentions.Add(Match("COLD", Ts(200))); // the oldest of the 50
        _slack.ConversationMarks["CREAD"] = Ts(0);
        _slack.ConversationMarks["COLD"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.True(monitor.Snapshot(true).Capped);
        Assert.Equal(1, monitor.Snapshot(true).Count);

        _slack.Mentions.RemoveAt(0); // 49 matches: no cap
        await Poll(monitor);
        Assert.False(monitor.Snapshot(true).Capped);
    }

    /// <summary>Fifty matches, all read, one a minute from `newest` minutes ago: a page at its cap, newest first.</summary>
    private void Fill(List<JsonObject> page, int newest, int count = 50)
    {
        var dm = page == _slack.Direct;
        var channel = dm ? "DFILL" : "CFILL";
        for (var i = 0; i < count; i++) page.Add(Match(channel, Ts(newest + i), im: dm));
        _slack.ConversationMarks[channel] = Ts(-600);
    }

    private JsonObject Watched(bool dm, int minutesAgo) =>
        dm ? Match("D1", Ts(minutesAgo), im: true, text: "watched") : Match("C9", Ts(minutesAgo), text: "watched");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMessageDeletedInSlackLeavesTheListThoughBothSearchesAreAtTheirCap(bool dm)
    {
        var (own, other) = dm ? (_slack.Direct, _slack.Mentions) : (_slack.Mentions, _slack.Direct);
        own.Add(Watched(dm, 60));
        Fill(own, 100);  // its own page reaches back past it
        Fill(other, 1);  // the other page is capped and stops before it
        _slack.ConversationMarks["D1"] = _slack.ConversationMarks["C9"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Equal("watched", Assert.Single(monitor.Snapshot(true).Items).Text);

        own.RemoveAt(0);
        await Poll(monitor);
        Assert.Empty(monitor.Snapshot(true).Items);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnItemOlderThanItsCappedPageStays(bool dm)
    {
        var own = dm ? _slack.Direct : _slack.Mentions; // the other search returns nothing: complete
        Fill(own, 1, 49);
        own.Add(Watched(dm, 60)); // the oldest of the 50
        _slack.ConversationMarks["D1"] = _slack.ConversationMarks["C9"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Equal("watched", Assert.Single(monitor.Snapshot(true).Items).Text);

        own.Insert(0, Match(dm ? "DFILL" : "CFILL", Ts(0), im: dm)); // a newer match pushes it off the page
        await Poll(monitor);
        Assert.Equal("watched", Assert.Single(monitor.Snapshot(true).Items).Text);
    }

    [Fact]
    public async Task AnItemOneSearchStillReturnsStays()
    {
        var both = Match("D1", Ts(60), im: true, text: "<@UME> watched");
        _slack.Mentions.Add(both);
        Fill(_slack.Mentions, 100); // the mention page reaches back past it
        _slack.Direct.Add(both.DeepClone().AsObject());
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Single(monitor.Snapshot(true).Items);

        _slack.Mentions.RemoveAt(0); // the mention is edited out: the message is still a DM
        await Poll(monitor);
        Assert.Single(monitor.Snapshot(true).Items);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ADirectMessageOlderThanTheCappedDmPageStaysWhenItsMentionIsEditedOut(bool im, bool mpim)
    {
        Fill(_slack.Direct, 1); // the DM page stops before it: only the mention search finds it
        _slack.Mentions.Add(Match("D1", Ts(60), im: im, mpim: mpim, text: "<@UME> watched"));
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Equal("dm", Assert.Single(monitor.Snapshot(true).Items).Kind);

        _slack.Mentions.Clear(); // the mention search is complete and no longer returns it; the message still exists
        await Poll(monitor);
        Assert.Single(monitor.Snapshot(true).Items);
    }

    [Fact]
    public async Task AGroupMessageOnlyTheMentionSearchFindsStaysWhenOlderThanTheCappedMentionPage()
    {
        Fill(_slack.Mentions, 1, 49);
        _slack.Mentions.Add(Match("G1", Ts(60), mpim: true, name: "mpdm-ann--bob--me-1", text: "<@UME> watched"));
        _slack.ConversationMarks["G1"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Equal("dm", Assert.Single(monitor.Snapshot(true).Items).Kind);

        _slack.Mentions.Insert(0, Match("CFILL", Ts(0))); // off the mention page; the complete DM search never had it
        await Poll(monitor);
        Assert.Single(monitor.Snapshot(true).Items);
    }

    [Fact]
    public async Task AnItemAsOldAsACappedPagesOldestMatchStays()
    {
        Fill(_slack.Mentions, 1, 48);
        _slack.Mentions.Add(Match("CFILL", Ts(60)));
        _slack.Mentions.Add(Match("C9", Ts(60), text: "watched")); // the same time as the match before it
        _slack.ConversationMarks["C9"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Single(monitor.Snapshot(true).Items);

        _slack.Mentions.Insert(0, Match("CFILL", Ts(0))); // of the two at that time, only the other stays on the page
        await Poll(monitor);
        Assert.Single(monitor.Snapshot(true).Items);
    }

    [Fact]
    public async Task ACappedPageWithNoReadableTimePrunesNothing()
    {
        _slack.Mentions.Add(Match("C9", Ts(60), text: "watched"));
        _slack.ConversationMarks["C9"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Single(monitor.Snapshot(true).Items);

        _slack.Mentions.Clear();
        for (var i = 0; i < 50; i++) _slack.Mentions.Add(Match("CFILL", "soon"));
        await Poll(monitor);
        Assert.Single(monitor.Snapshot(true).Items);
    }

    [Fact]
    public async Task AnOldestMatchStillWaitingForItsReadMarkGivesNoPlus()
    {
        for (var i = 0; i < 50; i++)
        {
            _slack.Direct.Add(Match("D" + i, Ts(10 + i), im: true));
            _slack.ConversationMarks["D" + i] = "1.000000";
        }
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None); // 20 marks, newest first: the oldest waits
        Assert.Equal(20, monitor.Snapshot(true).Count);
        Assert.False(monitor.Snapshot(true).Capped);
        await Poll(monitor);
        Assert.False(monitor.Snapshot(true).Capped);
        await Poll(monitor);
        Assert.Equal(50, monitor.Snapshot(true).Count);
        Assert.True(monitor.Snapshot(true).Capped);
    }

    [Fact]
    public void SlackMarkupBecomesOneLineOfLiteralText()
    {
        Assert.Equal("@Ann see link and #general <b>x</b> & @here [link]",
            SlackMonitor.Plain("<@U1> see <https://x.y|link> and <#C1|general>\n&lt;b&gt;x&lt;/b&gt; &amp; <!here> <mailto:mail@x.y>",
                id => id == "U1" ? "Ann" : null));
        Assert.Equal("@… v<major>.<minor> #…", SlackMonitor.Plain("<@U2> v<major>.<minor> <#C2>", _ => null));
        Assert.Equal(SlackMonitor.MaxText, SlackMonitor.Plain(new string('a', 500), _ => null).Length);
        Assert.Equal("ann, bob, me", SlackMonitor.GroupName("mpdm-ann--bob--me-1"));
        Assert.Equal("1700000000.000100", SlackMonitor.ThreadOf("https://t.slack.com/archives/C1/p1?thread_ts=1700000000.000100&cid=C1"));
        Assert.Null(SlackMonitor.ThreadOf("https://t.slack.com/archives/C1/p1"));
    }

    [Theory]
    [InlineData("see <https://team.slack.com/archives/C1/p1700000000000100?thread_ts=1.2&amp;cid=C1>", "see team.slack.com")]
    [InlineData("<http://Example.com:8080/a/b?token=secret#x> ok", "example.com ok")]
    [InlineData("<mailto:ann@x.y> or <tel:+15551234> or <slack://open?team=T1>", "[link] or [link] or [link]")]
    [InlineData("<https://x.y/secret|the notes>", "the notes")] // a label stays: it is what the sender wrote
    public void ALinkWithoutALabelShowsOnlyItsHost(string text, string expected) =>
        Assert.Equal(expected, SlackMonitor.Plain(text, _ => null));

    [Theory]
    [InlineData("<http://example.com/secret/path|example.com/secret/path>", "example.com")]
    [InlineData("<https://team.slack.com/archives/C123/p1700000000000100|https://team.slack.com/archives/C123/p1700000000000100>", "team.slack.com")]
    [InlineData("<https://x.y/secret|the spec>", "the spec")]
    public void ALinkLabelThatIsAUrlShowsOnlyItsHost(string text, string expected) =>
        Assert.Equal(expected, SlackMonitor.Plain(text, _ => null));

    [Fact]
    public async Task NoUserOrChannelIdReachesThePhoneOrAToastWhenNamesAreUnknown()
    {
        // no names known: users.info answers user_not_found, the handle is empty, the channel has no name
        _slack.ConversationMarks["D0AAA1"] = _slack.ConversationMarks["C0BBB1"] = _slack.ConversationMarks["G0CCC1"] = "1.000000";
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the toast baseline
        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Direct.Add(Match("D0AAA1", Ts(0), user: "U0ANN", im: true, username: "", text: "hi <@U0ZED>"));
        _slack.Mentions.Add(Match("C0BBB1", Ts(0, 1), user: "W0BOB", unnamed: true, username: "", text: "<@UME> see <#C0DDD9> and <#G0EEE7>"));
        _slack.Direct.Add(Match("G0CCC1", Ts(0, 2), user: "U0CAT", mpim: true, name: "mpdm-cat--me-1", username: ""));
        await monitor.Tick(CancellationToken.None);

        var s = monitor.Snapshot(true);
        Assert.Equal(3, s.Count);
        var shown = JsonSerializer.Serialize(s, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            + string.Join("\n", Toasts().Select(t => t.GetRawText()));
        Assert.Single(Toasts()); // three new items: one summary toast
        Assert.DoesNotMatch(@"\b[UWCGD][A-Z0-9]{2,}\b", shown);
        var dm = s.Items.Single(i => i.Text!.StartsWith("hi"));
        Assert.Equal(("…", "…", "hi @…"), (dm.Sender, dm.Conversation, dm.Text));
        var mention = s.Items.Single(i => i.Kind == "mention");
        Assert.Equal(("…", "#…", "@me see #… and #…"), (mention.Sender, mention.Conversation, mention.Text));
        Assert.Equal("cat, me", s.Items.Single(i => i.Conversation.Contains(',')).Conversation);
    }

    [Fact]
    public async Task NamesAreFoldedToOneLineAndCutLikeText()
    {
        _slack.People["UANN"] = "Ann\nB\u202E" + new string('x', 100);
        _slack.People["UEMO"] = new string('a', 59) + "😀" + new string('b', 10); // the emoji sits on the cut
        _slack.ConversationMarks["D1"] = _slack.ConversationMarks["D2"] = _slack.ConversationMarks["C1"] = "1.000000";
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the toast baseline
        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Direct.Add(Match("D1", Ts(0), user: "UANN", im: true));
        await monitor.Tick(CancellationToken.None);
        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Direct.Add(Match("D2", Ts(0), user: "UEMO", im: true));
        _slack.Mentions.Add(Match("C1", Ts(0, 1), user: "UNEW", username: "new\r\nhandle" + new string('h', 80), name: "general\tchat" + new string('c', 80)));
        await monitor.Tick(CancellationToken.None);

        // every name on its own: the snapshot's, the first toast's (one item), and the two in the summary toast
        var summary = Toasts()[1].GetProperty("text").GetString()!;
        Assert.DoesNotMatch(@"[\r\n\t]", summary);
        var names = monitor.Snapshot(true).Items.SelectMany(i => new[] { i.Sender, i.Conversation })
            .Append(Toasts()[0].GetProperty("text").GetString()!).Concat(summary.Split(", ")).ToList();
        Assert.All(names, n =>
        {
            Assert.DoesNotMatch(@"[\r\n\t]", n);
            Assert.True(n.Length <= SlackMonitor.MaxName + 1, n); // "#" and a cut name
            Assert.False(char.IsHighSurrogate(n[^1]), n);
        });
        Assert.StartsWith("Ann B\u202Exxx", Toasts()[0].GetProperty("text").GetString());
        var items = monitor.Snapshot(true).Items;
        Assert.Equal(new string('a', 59), items.Single(i => i.Sender.StartsWith('a')).Sender);
        Assert.StartsWith("new handlehhh", items.Single(i => i.Kind == "mention").Sender);
        Assert.StartsWith("#general chatccc", items.Single(i => i.Kind == "mention").Conversation);
    }

    [Fact]
    public async Task TheTextReachesThePhoneOnlyWithTheWidgetsOption()
    {
        _slack.Direct.Add(Match("D1", Ts(1), im: true, text: "private text"));
        _slack.ConversationMarks["D1"] = "1.000000";
        _slack.People["UANN"] = "Ann";
        var (store, monitor) = Start(Json(text: false));
        Assert.False(SlackMonitor.TextWanted(store.Get()));
        await monitor.Tick(CancellationToken.None);
        var item = Assert.Single(monitor.Snapshot(false).Items);
        Assert.Equal(new SlackMessage("dm", "Ann", "Ann", item.At, null), item);
        Assert.DoesNotContain("private text", JsonSerializer.Serialize(monitor.Snapshot(false)));
        Assert.Null(Assert.Single(monitor.Snapshot(true).Items).Text); // the option is off

        Assert.Null(store.Save(Json(text: true)));
        Assert.True(SlackMonitor.TextWanted(store.Get()));
        Assert.Equal("private text", Assert.Single(monitor.Snapshot(true).Items).Text);
        Assert.Null(Assert.Single(monitor.Snapshot(false).Items).Text);
        Assert.Null(store.Save(Json(text: true, pageEnabled: false))); // only a widget on an enabled page counts
        Assert.False(SlackMonitor.TextWanted(store.Get()));
    }

    [Fact]
    public async Task SnapshotChecksTheTextOptionAgainstItsOwnConfigRead()
    {
        _slack.Direct.Add(Match("D1", Ts(1), im: true, text: "private text"));
        _slack.ConversationMarks["D1"] = "1.000000";
        var (store, monitor) = Start(Json(text: true));
        await monitor.Tick(CancellationToken.None);
        var includeText = SlackMonitor.TextWanted(store.Get()); // /api/slack reads the option: on
        Assert.True(includeText);
        Assert.Null(store.Save(Json(text: false)));              // a settings save turns it off before Snapshot reads the config
        Assert.Null(Assert.Single(monitor.Snapshot(includeText).Items).Text);
    }

    [Fact]
    public async Task AnItemFoundAfterItsReadMarkWasFetchedWaitsForTheMarkToBeFetchedAgain()
    {
        // 21 conversations with a read message each; after two polls every mark is known
        for (var i = 0; i < 21; i++)
        {
            _slack.Direct.Add(Match("D" + i, Ts(100 + i), im: true));
            _slack.ConversationMarks["D" + i] = Ts(90);
        }
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        await Poll(monitor);
        Assert.Equal(0, monitor.Snapshot(true).Count);

        // a new message in each of the 21, all read in Slack: a poll fetches 20 marks, so one conversation keeps an old mark
        for (var i = 0; i < 21; i++)
        {
            _slack.Direct.Add(Match("D" + i, Ts(0, 1), im: true, text: "read already"));
            _slack.ConversationMarks["D" + i] = Ts(0, 2);
        }
        _slack.Calls.Clear();
        await Poll(monitor);
        var fetched = _slack.Calls.Where(c => c.Method == "conversations.info").Select(c => HttpUtility.ParseQueryString(c.Uri.Query)["channel"]).ToList();
        Assert.Equal(20, fetched.Count);
        Assert.Equal(0, monitor.Snapshot(true).Count); // the 21st is not judged on its old mark
        var waiting = Assert.Single(Enumerable.Range(0, 21).Select(i => "D" + i).Except(fetched));

        _slack.Calls.Clear();
        await Poll(monitor);
        Assert.Contains(_slack.Calls, c => c.Method == "conversations.info" && HttpUtility.ParseQueryString(c.Uri.Query)["channel"] == waiting);
        Assert.Equal(0, monitor.Snapshot(true).Count);
    }

    [Fact]
    public async Task ScopesOutsideTheManifestAreListedForTheSettingsPage()
    {
        _slack.Scopes = string.Join(",", SlackMonitor.Scopes);
        var (store, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(monitor.ExtraScopes());

        _slack.Scopes = "search:read, chat:write,users:read,admin";
        Assert.Null(store.Save(Json(token: "xoxp-new-token-2"))); // a new token: auth.test again
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(["admin", "chat:write"], monitor.ExtraScopes());
    }

    [Fact]
    public async Task ThePhonesSnapshotHasNoScopes()
    {
        _slack.Scopes = "search:read, chat:write,users:read,admin";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.NotEmpty(monitor.ExtraScopes());
        var shown = JsonSerializer.Serialize(monitor.Snapshot(true), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.DoesNotContain("scope", shown, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("chat:write", shown);
    }

    // ---------------------------------------------------------------- errors

    [Theory]
    [InlineData("conversations.info", "internal_error", true)]
    [InlineData("conversations.info", "fatal_error", true)]
    [InlineData("users.info", "internal_error", true)]
    [InlineData("conversations.info", "channel_not_found", false)]
    [InlineData("conversations.info", "not_in_channel", false)]
    [InlineData("users.info", "user_not_visible", false)]
    public async Task ALookupErrorFailsThePollUnlessTheThingIsNotThereForTheUser(string method, string error, bool fails)
    {
        _slack.Direct.Add(Match("D1", Ts(5), im: true, text: "kept"));
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        var good = monitor.Snapshot(true);

        // a message already read in Slack, from a new person in a new conversation: its lookups get the error
        _slack.Direct.Add(Match("D2", Ts(0), user: "UBOB", im: true, text: "read already"));
        _slack.ConversationMarks["D2"] = Ts(0, 1);
        // only D2's and UBOB's lookups (the call being answered is the last one recorded): D1's mark is fetched as usual
        _slack.Override = m => m == method && _slack.Calls[^1].Uri.Query is var q && (q.Contains("D2") || q.Contains("UBOB"))
            ? FakeSlack.Respond(FakeSlack.Error(error)) : null;
        await Poll(monitor);
        var s = monitor.Snapshot(true);
        Assert.DoesNotContain(s.Items, i => i.Text == "read already");
        Assert.Equal("kept", Assert.Single(s.Items).Text);
        Assert.Equal(!fails, s.Connected);
        if (!fails) return;
        Assert.Contains(error, s.Error);
        Assert.Equal(good.Updated, s.Updated); // the last list, with its age

        _slack.Override = null;
        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(59);
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        _time.Now += TimeSpan.FromSeconds(2); // tried again after a minute
        await monitor.Tick(CancellationToken.None);
        Assert.True(monitor.Snapshot(true).Connected);
    }

    [Fact]
    public async Task ARejectedTokenMakesNoCallUntilTheTokenOrTheSwitchChanges()
    {
        _slack.Override = m => m == "auth.test" ? FakeSlack.Respond(FakeSlack.Error("invalid_auth")) : null;
        var (store, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Single(_slack.Calls);
        for (var i = 0; i < 120; i++) // 10 minutes of turns
        {
            _time.Now += TimeSpan.FromSeconds(5);
            await monitor.Tick(CancellationToken.None);
        }
        Assert.Single(_slack.Calls);
        Assert.Contains("invalid_auth", monitor.Snapshot(true).Error); // the error stays meanwhile

        // Slack off and on again: one more try
        Assert.Null(store.Save(Json(enabled: false)));
        await monitor.Tick(CancellationToken.None);
        Assert.Null(store.Save(Json()));
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(2, _slack.Calls.Count);
        _time.Now += TimeSpan.FromMinutes(10);
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(2, _slack.Calls.Count);

        // a new token
        _slack.Override = null;
        Assert.Null(store.Save(Json(token: "xoxp-new-token-2")));
        await monitor.Tick(CancellationToken.None);
        Assert.Equal("Bearer xoxp-new-token-2", _slack.Calls[2].Auth);
        Assert.True(monitor.Snapshot(true).Connected);
    }

    [Fact]
    public async Task AKeptListLosesItsTextOnceItIsMoreThanAnHourOld()
    {
        _slack.Direct.Add(Match("D1", Ts(1), im: true, text: "private text"));
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json(text: true));
        await monitor.Tick(CancellationToken.None);
        _slack.Override = m => m == "search.messages" ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : null;
        for (var i = 0; i < 30; i++) // an hour of failed polls, further and further apart
        {
            _time.Now += TimeSpan.FromMinutes(2);
            await monitor.Tick(CancellationToken.None);
        }
        Assert.False(monitor.Snapshot(true).Connected);
        Assert.Equal("private text", Assert.Single(monitor.Snapshot(true).Items).Text);

        _time.Now += TimeSpan.FromMinutes(2);
        await monitor.Tick(CancellationToken.None);
        var stale = Assert.Single(monitor.Snapshot(true).Items);
        Assert.Null(stale.Text); // the rest of the row stays
        Assert.Equal("dm", stale.Kind);

        _slack.Override = null;
        _time.Now += TimeSpan.FromMinutes(15); // the longest wait after a failure: a poll is due
        await monitor.Tick(CancellationToken.None);
        Assert.Equal("private text", Assert.Single(monitor.Snapshot(true).Items).Text);
    }

    [Theory]
    [InlineData("auth.test")]
    [InlineData("search.messages")]
    public async Task EveryFailureBacksOffUpToFifteenMinutes(string method)
    {
        // an HTTP error, a Slack error and a rate limit in turn: one count for all of them
        var n = 0;
        _slack.Override = m => m != method ? null : (n++ % 3) switch
        {
            0 => new HttpResponseMessage(HttpStatusCode.InternalServerError),
            1 => FakeSlack.Respond(FakeSlack.Error("internal_error")),
            _ => FakeSlack.Respond(FakeSlack.Error("ratelimited")),
        };
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        foreach (var minutes in new[] { 1, 2, 4, 8, 15, 15 })
        {
            Assert.False(monitor.Snapshot(true).Connected);
            _slack.Calls.Clear();
            _time.Now += TimeSpan.FromSeconds(minutes * 60 - 1);
            await monitor.Tick(CancellationToken.None);
            Assert.Empty(_slack.Calls);
            _time.Now += TimeSpan.FromSeconds(1);
            await monitor.Tick(CancellationToken.None);
            Assert.NotEmpty(_slack.Calls);
        }

        // a success starts the wait over at 1 minute
        _slack.Override = null;
        _time.Now += TimeSpan.FromMinutes(15);
        await monitor.Tick(CancellationToken.None);
        Assert.True(monitor.Snapshot(true).Connected);
        _slack.Override = m => m == "search.messages" ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : null;
        await Poll(monitor);
        Assert.False(monitor.Snapshot(true).Connected);
        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(59);
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        _time.Now += TimeSpan.FromSeconds(1);
        await monitor.Tick(CancellationToken.None);
        Assert.NotEmpty(_slack.Calls);
    }


    [Fact]
    public async Task ARateLimitKeepsTheListAndWaitsForRetryAfter()
    {
        _slack.Direct.Add(Match("D1", Ts(1), im: true));
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        var good = monitor.Snapshot(true);
        Assert.Equal(1, good.Count);

        _slack.Override = method => method == "search.messages"
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(300)) } } : null;
        _time.Now += TimeSpan.FromMinutes(1);
        await monitor.Tick(CancellationToken.None);
        var kept = monitor.Snapshot(true);
        Assert.False(kept.Connected);
        Assert.Contains("rate limiting", kept.Error);
        Assert.Equal(good.Updated, kept.Updated);
        Assert.Equal(good.Items, kept.Items);

        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(299);
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        _slack.Override = null;
        _time.Now += TimeSpan.FromSeconds(2);
        await monitor.Tick(CancellationToken.None);
        Assert.NotEmpty(_slack.Calls);
        Assert.True(monitor.Snapshot(true).Connected);
    }

    [Theory]
    [InlineData(3600, 3600)] // Slack's own wait, up to an hour
    [InlineData(7200, 3600)] // capped at an hour
    [InlineData(30, 60)]     // never sooner than the back-off
    public async Task ARateLimitWaitsForRetryAfterUpToAnHour(int retryAfter, int waits)
    {
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        _slack.Override = method => method == "search.messages"
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(retryAfter)) } } : null;
        await Poll(monitor);
        Assert.False(monitor.Snapshot(true).Connected);

        _slack.Override = null;
        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(waits - 1);
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        _time.Now += TimeSpan.FromSeconds(2);
        await monitor.Tick(CancellationToken.None);
        Assert.NotEmpty(_slack.Calls);
    }

    [Theory]
    [InlineData("internal_error", false)]
    [InlineData("ratelimited", false)]
    [InlineData("invalid_auth", true)]
    [InlineData("token_revoked", true)]
    [InlineData("account_inactive", true)]
    public async Task OkFalseKeepsTheListUnlessTheTokenNoLongerWorks(string error, bool clears)
    {
        _slack.Direct.Add(Match("D1", Ts(1), im: true, text: "private text"));
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        var good = monitor.Snapshot(true);

        _slack.Override = method => method == "search.messages" ? FakeSlack.Respond(FakeSlack.Error(error)) : null;
        _time.Now += TimeSpan.FromMinutes(1);
        await monitor.Tick(CancellationToken.None);
        var s = monitor.Snapshot(true);
        Assert.False(s.Connected);
        Assert.NotNull(s.Error);
        Assert.DoesNotContain(Token, s.Error);
        Assert.NotNull(s.Checked); // a failed attempt ends a tap's wait too, also when the list is cleared
        Assert.NotEqual(good.Checked, s.Checked);
        if (clears)
        {
            Assert.Contains(error, s.Error);
            Assert.Empty(s.Items);
            Assert.Equal(0, s.Count);
            Assert.Null(s.Updated);
        }
        else
        {
            Assert.Equal(good.Items, s.Items);
            Assert.Equal(good.Updated, s.Updated);
        }
        // any failure waits at least a minute
        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(50);
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        // nothing private or secret reaches the log
        Assert.All(_log.Lines, l => { Assert.DoesNotContain(Token, l); Assert.DoesNotContain("private text", l); Assert.DoesNotContain("Ann", l); });
    }

    [Fact]
    public async Task ATokenChangeDropsLateAnswersAndStartsOver()
    {
        _slack.Direct.Add(Match("D1", Ts(1), im: true, text: "old account"));
        _slack.ConversationMarks["D1"] = "1.000000";
        var (store, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(1, monitor.Snapshot(true).Count);

        // the token changes while a poll waits for Slack: its answer is for the old token
        _slack.OnCall = method => { if (method == "search.messages") Assert.Null(store.Save(Json(token: "xoxp-new-token-2"))); };
        _time.Now += TimeSpan.FromMinutes(1);
        await monitor.Tick(CancellationToken.None);
        _slack.OnCall = null;
        Assert.Empty(monitor.Snapshot(true).Items);
        Assert.Equal(0, monitor.Snapshot(true).Count);

        _slack.Calls.Clear();
        _slack.Direct.Clear();
        await monitor.Tick(CancellationToken.None);
        Assert.Equal("auth.test", _slack.Calls[0].Method);
        Assert.All(_slack.Calls, c => Assert.Equal("Bearer xoxp-new-token-2", c.Auth));
        Assert.True(monitor.Snapshot(true).Connected);
        Assert.Empty(monitor.Snapshot(true).Items);

        // clearing the token empties it too
        Assert.Null(store.Save(Json(token: "")));
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(monitor.Snapshot(true).Items);
        Assert.False(monitor.Snapshot(true).Connected);
    }

    // ---------------------------------------------------------------- the refresh button

    private int Searches() { lock (_slack.Calls) return _slack.Calls.Count(c => c.Method == "search.messages"); }

    [Fact]
    public async Task ATapWithinThirtySecondsIsRefusedAndChangesNothing()
    {
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(10);
        Assert.Equal((false, 20, (long?)null), monitor.Refresh());
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);

        // without taps, a poll each minute
        _time.Now += TimeSpan.FromSeconds(49);
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        _time.Now += TimeSpan.FromSeconds(2);
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(2, Searches());
    }

    [Fact]
    public async Task ManyTapsAtOnceCauseOnePoll()
    {
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        var before = monitor.Snapshot(true).Checked;
        Assert.NotNull(before);
        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(31);
        var taps = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(monitor.Refresh)));
        Assert.All(taps, t => Assert.Equal((true, 0, before), t)); // the phone waits for a Checked after this one
        await monitor.Tick(CancellationToken.None);
        Assert.NotEqual(before, monitor.Snapshot(true).Checked);
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(2, Searches());
        Assert.False(monitor.Refresh().Accepted);
    }

    [Fact]
    public async Task ATapAtAnyMomentOfAPollIsRefusedOrWaitsForTheNextChecked()
    {
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        var before = monitor.Snapshot(true).Checked;
        var taps = new List<(bool Accepted, int RetryIn, long? Checked)>();
        // a tap at each clock read of the scheduled poll, the last ones after its end
        _time.OnRead = () =>
        {
            var hook = _time.OnRead;
            _time.OnRead = null;
            taps.Add(monitor.Refresh());
            _time.OnRead = hook;
        };
        await Poll(monitor);
        _time.OnRead = null;
        Assert.NotEqual(before, monitor.Snapshot(true).Checked);
        Assert.Contains(taps, t => t.Accepted);
        Assert.Contains(taps, t => !t.Accepted);
        Assert.All(taps, t => Assert.True(!t.Accepted || t.Checked == before, $"accepted with the new Checked {t.Checked}"));

        _slack.Calls.Clear(); // the accepted taps joined this poll
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
    }

    [Fact]
    public async Task ATapIsDroppedWhenSlackIsTurnedOffBeforeThePoll()
    {
        var (store, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(31);
        Assert.True(monitor.Refresh().Accepted);
        Assert.Null(store.Save(Json(enabled: false)));
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
    }

    [Fact]
    public async Task ATapNeverShortensARateLimitWait()
    {
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        _slack.Override = method => method == "search.messages"
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(300)) } } : null;
        await Poll(monitor);
        _slack.Override = null;
        _slack.Calls.Clear();

        _time.Now += TimeSpan.FromSeconds(31);
        Assert.Equal((false, 269, (long?)null), monitor.Refresh());
        await monitor.Tick(CancellationToken.None);
        _time.Now += TimeSpan.FromSeconds(268);
        Assert.Equal((false, 1, (long?)null), monitor.Refresh());
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        _time.Now += TimeSpan.FromSeconds(2); // the wait ends when it would have without taps
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(2, Searches());
    }

    [Fact]
    public async Task ATapRetriesThirtySecondsAfterAFailureAndTheAutomaticRetryKeepsBackingOff()
    {
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        _slack.Override = method => method == "search.messages" ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : null;
        await Poll(monitor);
        var failed = monitor.Snapshot(true);
        Assert.False(failed.Connected);

        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(31);
        Assert.True(monitor.Refresh().Accepted);
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(1, Searches()); // the first search fails again
        var again = monitor.Snapshot(true);
        Assert.Equal(failed.Error, again.Error);
        Assert.NotEqual(failed.Checked, again.Checked); // the same error still ends the phone's wait

        // the tapped poll was the second failure in a row: the automatic retry comes 2 minutes after it, not 1
        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromSeconds(119);
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
        _time.Now += TimeSpan.FromSeconds(2);
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(1, Searches());
    }

    [Fact]
    public async Task ATapWakesTheRunningLoopAtOnce()
    {
        var (_, monitor) = Start(Json());
        using var cts = new CancellationTokenSource();
        await monitor.StartAsync(cts.Token);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (monitor.Snapshot(true).Checked is null && DateTime.UtcNow < deadline) await Task.Delay(10);
            Assert.NotNull(monitor.Snapshot(true).Checked);
            lock (_slack.Calls) _slack.Calls.Clear();

            _time.Now += TimeSpan.FromSeconds(31);
            Assert.True(monitor.Refresh().Accepted);
            deadline = DateTime.UtcNow.AddSeconds(2); // the loop's own turn is 5 s
            while (Searches() == 0 && DateTime.UtcNow < deadline) await Task.Delay(10);
            Assert.True(Searches() > 0);
        }
        finally
        {
            await monitor.StopAsync(CancellationToken.None);
            monitor.Dispose();
        }
    }

    [Fact]
    public async Task AStrictLookupErrorEndsTheAttemptLikeAnyFailure()
    {
        _slack.Direct.Add(Match("D1", Ts(1), im: true));
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        var before = monitor.Snapshot(true).Checked;
        _slack.Override = m => m == "conversations.info" ? FakeSlack.Respond(FakeSlack.Error("internal_error")) : null;
        _time.Now += TimeSpan.FromSeconds(31);
        Assert.True(monitor.Refresh().Accepted);
        await monitor.Tick(CancellationToken.None);
        var failed = monitor.Snapshot(true);
        Assert.Contains("internal_error", failed.Error);
        Assert.NotEqual(before, failed.Checked); // the phone's wait ends
        _time.Now += TimeSpan.FromSeconds(29);
        Assert.Equal((false, 1, (long?)null), monitor.Refresh()); // the floor was set by the failed attempt
    }

    [Fact]
    public async Task ATapIsRefusedWithoutAWaitWhileSlackRefusesTheToken()
    {
        _slack.Override = m => m == "auth.test" ? FakeSlack.Respond(FakeSlack.Error("invalid_auth")) : null;
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        _slack.Calls.Clear();
        _time.Now += TimeSpan.FromMinutes(5);
        Assert.Equal((false, 0, (long?)null), monitor.Refresh());
        await monitor.Tick(CancellationToken.None);
        Assert.Empty(_slack.Calls);
    }

    [Fact]
    public async Task ATapEndsWithANewCheckedAlsoWhenTheNewItemsOnlyWaitForTheirReadMarks()
    {
        for (var i = 0; i < 21; i++)
        {
            _slack.Direct.Add(Match("D" + i, Ts(100 + i), im: true));
            _slack.ConversationMarks["D" + i] = Ts(90);
        }
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        await Poll(monitor);
        for (var i = 0; i < 21; i++) _slack.Direct.Add(Match("D" + i, Ts(0, 1), im: true)); // one of them waits for its mark
        var before = monitor.Snapshot(true).Checked;
        _time.Now += TimeSpan.FromSeconds(31);
        var tap = monitor.Refresh();
        Assert.Equal((true, 0, before), tap);
        await monitor.Tick(CancellationToken.None);
        var after = monitor.Snapshot(true);
        Assert.NotEqual(before, after.Checked); // one new Checked for the attempt
        Assert.Equal(20, after.Count);          // 20 new items shown, the 21st still waits
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(after.Checked, monitor.Snapshot(true).Checked); // no attempt, no new Checked
    }

    // ---------------------------------------------------------------- the token is write-only

    [Fact]
    public void SettingsGetsNoTokenOnlyWhetherOneIsSet()
    {
        var cfg = new AgentConfig { Slack = new() { Enabled = true, Token = Token } };
        var shown = JsonSerializer.SerializeToNode(cfg, ConfigStore.WriteOpts)!.AsObject();
        SlackConfig.Redact(shown);
        Assert.DoesNotContain(Token, shown.ToJsonString());
        Assert.True(shown["slack"]!["tokenSet"]!.GetValue<bool>());
        Assert.True(shown["slack"]!["enabled"]!.GetValue<bool>());
        var none = JsonSerializer.SerializeToNode(new AgentConfig(), ConfigStore.WriteOpts)!.AsObject();
        SlackConfig.Redact(none);
        Assert.False(none["slack"]!["tokenSet"]!.GetValue<bool>());

        // and the phone's copy of the configuration never carries it
        Assert.DoesNotContain(Token, JsonSerializer.Serialize(cfg.ToPublic(), ConfigStore.WriteOpts));
    }

    [Fact]
    public void ASaveWithoutATokenKeepsItAndAnEmptyOneClearsIt()
    {
        var (store, _) = Start(Json());
        var page = JsonSerializer.Serialize(new { slack = new { enabled = true, tokenSet = true } }); // what the page sends back
        var proposed = JsonSerializer.Deserialize<AgentConfig>(page, ConfigStore.ReadOpts);
        Assert.True(SlackConfig.KeepToken(proposed, store.Get().Slack));
        Assert.Null(store.Save(JsonSerializer.Serialize(proposed, ConfigStore.WriteOpts)));
        Assert.Equal(Token, store.Get().Slack.Token);

        var cleared = JsonSerializer.Serialize(new { slack = new { enabled = true, token = "" } });
        Assert.False(SlackConfig.KeepToken(JsonSerializer.Deserialize<AgentConfig>(cleared, ConfigStore.ReadOpts), store.Get().Slack));
        Assert.Null(store.Save(cleared));
        Assert.Null(store.Get().Slack.Token);
    }

    [Fact]
    public void RedactRemovesTheTokenFromText() =>
        Assert.Equal("bad [redacted]", SlackMonitor.Redact("bad " + Token, Token));

    // ---------------------------------------------------------------- toasts

    private List<JsonElement> Toasts() => _push.Since(0).Where(e => e.Kind == "notify").Select(e => e.Data!.Value).ToList();

    /// <summary>A toast's fields: only a title and a text.</summary>
    private static string Shown(JsonElement toast) =>
        string.Join(" | ", toast.EnumerateObject().Select(p => p.Name + "=" + p.Value.GetString()));

    private async Task Poll(SlackMonitor monitor)
    {
        _time.Now += TimeSpan.FromMinutes(1);
        await monitor.Tick(CancellationToken.None);
    }

    [Fact]
    public async Task EachNewItemAfterTheBaselineToastsOnceWithNamesOnly()
    {
        _slack.People["UANN"] = "Ann";
        _slack.People["UBOB"] = "Bob";
        _slack.Direct.Add(Match("D1", Ts(5), im: true, text: "there before"));
        _slack.ConversationMarks["D1"] = _slack.ConversationMarks["D2"] = _slack.ConversationMarks["C1"] = "1.000000";
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        Assert.Equal(1, monitor.Snapshot(true).Count);
        Assert.Empty(Toasts());

        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Direct.Add(Match("D2", Ts(0), user: "UBOB", im: true, text: "secret words"));
        await monitor.Tick(CancellationToken.None);
        var toast = Assert.Single(Toasts());
        Assert.Equal("title=Slack | text=Bob", Shown(toast)); // a direct message: the sender is the conversation

        await Poll(monitor);
        Assert.Single(Toasts()); // only once

        _slack.Mentions.Add(Match("C1", Ts(0), user: "UBOB", text: "<@UME> more secret words"));
        await Poll(monitor);
        Assert.Equal(2, Toasts().Count);
        Assert.Equal("title=Slack | text=Bob · #general", Shown(Toasts()[1]));
        Assert.All(Toasts(), t => Assert.DoesNotContain("secret", Shown(t)));
    }

    [Fact]
    public async Task AnOlderItemFoundAfterTheBaselineCausesNoToast()
    {
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline, with nothing unread
        _slack.Direct.Add(Match("D1", Ts(30), im: true)); // sent before the baseline, found only now
        _slack.ConversationMarks["D1"] = "1.000000";
        await Poll(monitor);
        Assert.Equal(1, monitor.Snapshot(true).Count);
        Assert.Empty(Toasts());
    }

    [Fact]
    public async Task AnItemWaitingForItsReadMarkAtTheBaselineCausesNoToastLater()
    {
        for (var i = 0; i < 25; i++) _slack.Direct.Add(Match("D" + i, Ts(1), im: true));
        for (var i = 0; i < 25; i++) _slack.ConversationMarks["D" + i] = "1.000000";
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // 20 marks: 5 items still wait
        Assert.True(monitor.Snapshot(true).Count < 25);
        await Poll(monitor);
        Assert.Equal(25, monitor.Snapshot(true).Count);
        Assert.Empty(Toasts());
    }

    [Fact]
    public async Task NoToastAfterATokenChangeTurningTheOptionOnOrARestart()
    {
        _slack.ConversationMarks["D1"] = _slack.ConversationMarks["D2"] = _slack.ConversationMarks["D3"] = "1.000000";
        var (store, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None);

        // a token change: the new token's first poll is a new baseline
        Assert.Null(store.Save(Json(token: "xoxp-new-token-2", toast: true)));
        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Direct.Add(Match("D1", Ts(0), im: true));
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(1, monitor.Snapshot(true).Count);
        Assert.Empty(Toasts());

        // the option off, a new item, then on: the first poll with it on is a new baseline
        Assert.Null(store.Save(Json(token: "xoxp-new-token-2")));
        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Direct.Add(Match("D2", Ts(0), im: true));
        await monitor.Tick(CancellationToken.None);
        Assert.Null(store.Save(Json(token: "xoxp-new-token-2", toast: true)));
        await Poll(monitor);
        Assert.Empty(Toasts());

        // a restart: a new monitor starts with a new baseline, so nothing is toasted twice
        var restarted = new SlackMonitor(store, _push, _log, _slack, _time);
        _slack.Direct.Add(Match("D3", Ts(0), im: true));
        await restarted.Tick(CancellationToken.None);
        Assert.Equal(3, restarted.Snapshot(true).Count);
        Assert.Empty(Toasts());

        // after the baseline, a new item toasts again
        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Direct.Add(Match("D3", Ts(0, 1), im: true));
        await restarted.Tick(CancellationToken.None);
        Assert.Single(Toasts());
    }

    [Theory]
    [InlineData(new[] { 0 }, "title=Slack | text=Ann")]                  // one new item: its own toast
    [InlineData(new[] { 0, 1 }, "title=Slack (2) | text=Ann, Bob")]      // two or more: one summary
    [InlineData(new[] { 0, 1, 2, 0, 1 }, "title=Slack (5) | text=Ann, Bob +1")]
    [InlineData(new[] { 0, 0 }, "title=Slack (2) | text=Ann")]
    public async Task OneToastAPoll(int[] from, string expected)
    {
        var senders = new[] { ("UANN", "Ann"), ("UBOB", "Bob"), ("UCAT", "Cat") };
        foreach (var (id, name) in senders) _slack.People[id] = name;
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        _time.Now += TimeSpan.FromMinutes(1);
        for (var i = 0; i < from.Length; i++)
        {
            _slack.Direct.Add(Match("D" + from[i], Ts(0, i + 1), user: senders[from[i]].Item1, im: true, text: "secret " + i));
            _slack.ConversationMarks["D" + from[i]] = "1.000000";
        }
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(from.Length, monitor.Snapshot(true).Count);
        Assert.Equal([expected], Toasts().Select(Shown));

        await Poll(monitor);
        Assert.Equal([expected], Toasts().Select(Shown)); // none again for the items of that poll
    }

    [Fact]
    public async Task TurningTheToastOptionOffAndOnBetweenTwoPollsStartsANewBaseline()
    {
        _slack.ConversationMarks["D1"] = "1.000000";
        var (store, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        Assert.Null(store.Save(Json(toast: false)));
        _time.Now += TimeSpan.FromSeconds(20);
        await monitor.Tick(CancellationToken.None); // no poll due: the option is seen off all the same
        _time.Now += TimeSpan.FromSeconds(10);
        _slack.Direct.Add(Match("D1", Ts(0), im: true)); // arrives while the option is off
        Assert.Null(store.Save(Json(toast: true)));
        _time.Now += TimeSpan.FromSeconds(31);
        await monitor.Tick(CancellationToken.None); // the next poll: a new baseline
        Assert.Equal(1, monitor.Snapshot(true).Count);
        Assert.Empty(Toasts());
    }

    [Fact]
    public async Task TurningTheToastOptionOffDuringAPollAndOnBeforeTheNextStartsANewBaseline()
    {
        _slack.ConversationMarks["D1"] = "1.000000";
        var (store, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        _slack.Direct.Add(Match("D1", Ts(0, 1), im: true)); // arrives while the option is off
        _slack.OnCall = method => { if (method == "search.messages") Assert.Null(store.Save(Json(toast: false))); };
        await Poll(monitor); // off while this poll waits for Slack
        _slack.OnCall = null;
        Assert.Null(store.Save(Json(toast: true)));
        await Poll(monitor); // on again before this turn: a new baseline
        Assert.Equal(1, monitor.Snapshot(true).Count);
        Assert.Empty(Toasts());
    }

    [Fact]
    public async Task TurningTheToastOptionOffDuringAFailedPollAndOnBeforeTheNextStartsANewBaseline()
    {
        _slack.ConversationMarks["D1"] = "1.000000";
        var (store, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        _slack.Direct.Add(Match("D1", Ts(0, 1), im: true)); // arrives while the option is off
        _slack.OnCall = method => { if (method == "search.messages") Assert.Null(store.Save(Json(toast: false))); };
        _slack.Override = method => method == "search.messages" ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : null;
        await Poll(monitor); // off while this poll waits for Slack, and the poll fails
        _slack.OnCall = null;
        _slack.Override = null;
        Assert.Null(store.Save(Json(toast: true)));
        await Poll(monitor); // on again before this turn, after the one-minute back-off: a new baseline
        Assert.Equal(1, monitor.Snapshot(true).Count);
        Assert.Empty(Toasts());
    }

    [Fact]
    public async Task NoToastWhenSlackIsTurnedOffOrTheTokenChangesBeforeTheToast()
    {
        // no await between the poll's last check and the toast, so a test through Tick cannot save there: the toast is called directly
        var (store, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        _time.Now += TimeSpan.FromMinutes(1);
        var ts = Ts(0, 1);
        List<SlackMonitor.Item> unread = [new("D1:" + ts, "D1", null, SlackMonitor.ParseTs(ts)!.Value, "dm", "UANN", "ann", null, "hello")];
        foreach (var json in new[] { Json(enabled: false, toast: true), Json(token: "xoxp-new-token-2", toast: true) })
        {
            Assert.Null(store.Save(json));
            monitor.Toast(unread, _time.Now, Token);
        }
        Assert.Empty(Toasts());
        Assert.Equal(0, monitor.ToastedCount); // the history is not touched

        Assert.Null(store.Save(Json(toast: true)));
        monitor.Toast(unread, _time.Now, Token); // the poll's token is still active: the same item toasts
        Assert.Single(Toasts());
    }

    [Fact]
    public async Task TheBaselineIsInSlacksTimeWhenTheComputersClockRunsFast()
    {
        _slack.Date = _time.Now.AddHours(-1); // the computer's clock is an hour ahead of Slack's
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline, with nothing found
        _slack.Direct.Add(Match("D1", Ts(59), im: true)); // sent after the baseline in Slack's time
        await Poll(monitor);
        Assert.Single(Toasts());
        await Poll(monitor);
        Assert.Single(Toasts());
    }

    [Fact]
    public async Task AnItemSentJustBeforeTheBaselineAndFoundLaterCausesNoToast()
    {
        _slack.Date = _time.Now;
        _slack.ConversationMarks["D1"] = _slack.ConversationMarks["D2"] = "1.000000";
        _slack.Direct.Add(Match("D1", Ts(60), im: true)); // the newest item found at the baseline is an hour old
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        _slack.Direct.Add(Match("D2", Ts(1), im: true)); // sent a minute before the baseline, found only now (an index delay)
        await Poll(monitor);
        await Poll(monitor);
        Assert.Equal(2, monitor.Snapshot(true).Count);
        Assert.Empty(Toasts());
    }

    [Fact]
    public async Task AnItemSentAfterTheBaselineToastsAndOneSentJustBeforeDoesNot()
    {
        _slack.People["UANN"] = "Ann";
        _slack.People["UBOB"] = "Bob";
        _slack.Date = _time.Now;
        _slack.ConversationMarks["D1"] = _slack.ConversationMarks["D2"] = _slack.ConversationMarks["D3"] = "1.000000";
        _slack.Direct.Add(Match("D1", Ts(60), im: true)); // the newest item found at the baseline is an hour old
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        _slack.Direct.Add(Match("D2", Ts(1), im: true)); // before the baseline, found only now
        _slack.Direct.Add(Match("D3", Ts(0, 1), user: "UBOB", im: true)); // after the baseline: genuinely new
        await Poll(monitor);
        Assert.Equal(3, monitor.Snapshot(true).Count);
        Assert.Equal(["title=Slack | text=Bob"], Toasts().Select(Shown));
    }

    [Fact]
    public async Task AToastedItemThatLeavesBothSearchesAndReturnsIsNotToastedAgain()
    {
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        var match = Match("D1", Ts(0, 1), im: true);
        _slack.Direct.Add(match);
        await Poll(monitor);
        Assert.Single(Toasts());
        _slack.Direct.Clear();
        await Poll(monitor);
        Assert.Equal(0, monitor.Snapshot(true).Count);
        _slack.Direct.Add(match);
        await Poll(monitor);
        Assert.Equal(1, monitor.Snapshot(true).Count);
        Assert.Single(Toasts());
    }

    [Fact]
    public async Task AToastedItemThatReturnsAfterANewerOneIsNotToastedAgain()
    {
        _slack.ConversationMarks["D1"] = _slack.ConversationMarks["D2"] = "1.000000";
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        var a = Match("D1", Ts(0, 1), im: true);
        _slack.Direct.Add(a);
        await Poll(monitor);
        _slack.Direct.Insert(0, Match("D2", Ts(0, 1), im: true)); // newer
        await Poll(monitor);
        Assert.Equal(2, Toasts().Count);
        _slack.Direct.Remove(a); // it leaves while the newer one stays
        await Poll(monitor);
        Assert.Equal(1, monitor.Snapshot(true).Count);
        _slack.Direct.Add(a);
        await Poll(monitor);
        Assert.Equal(2, monitor.Snapshot(true).Count);
        Assert.Equal(2, Toasts().Count);
    }

    [Fact]
    public async Task AToastedItemPushedOffItsCappedPageIsNotToastedAgain()
    {
        _slack.ConversationMarks["C1"] = "1.000000";
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        var x = Match("C1", Ts(0, 1), text: "<@UME> x");
        _slack.Mentions.Add(x);
        await Poll(monitor);
        Assert.Single(Toasts());
        _time.Now += TimeSpan.FromHours(1);
        _slack.Mentions.Clear();
        Fill(_slack.Mentions, 1); // 50 newer read mentions
        _slack.Mentions.Add(x); // off the page, still listed and unread
        for (var i = 0; i < 3; i++) await Poll(monitor);
        Assert.Equal(1, monitor.Snapshot(true).Count);
        Assert.Single(Toasts());
    }

    [Fact]
    public async Task TheToastHistoryStaysBoundedWhileAnOldMentionStaysListed()
    {
        _slack.Date = _time.Now;
        _slack.Mentions.Add(Match("C1", Ts(60), text: "<@UME> old")); // found at the baseline, and in every answer
        _slack.ConversationMarks["C1"] = "1.000000";
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        for (var i = 0; i < 5; i++)
        {
            _slack.ConversationMarks["D" + i] = "1.000000";
            _slack.Direct.Clear(); // new direct messages roll through
            _slack.Direct.Add(Match("D" + i, Ts(0, 1), im: true));
            await Poll(monitor);
        }
        Assert.Equal(5, Toasts().Count);
        _time.Now += TimeSpan.FromDays(1);
        _slack.Date = _time.Now;
        _slack.ConversationMarks["D5"] = "1.000000";
        _slack.Direct.Clear();
        _slack.Direct.Add(Match("D5", Ts(0, 1), im: true));
        await Poll(monitor);
        Assert.Equal(6, Toasts().Count);
        Assert.Equal(1, monitor.ToastedCount);
    }

    [Fact]
    public async Task TheBaselineIsTheDateOfTheMentionSearchNotOfALaterAnswer()
    {
        var t = _time.Now;
        _slack.OnCall = method => _slack.Date = method == "search.messages" ? t : t.AddMinutes(5);
        _slack.ConversationMarks["D1"] = _slack.ConversationMarks["D2"] = "1.000000";
        _slack.Direct.Add(Match("D1", Ts(60), im: true)); // its read-mark lookup answers last, with a later Date
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        _slack.Direct.Insert(0, Match("D2", Ts(-2), im: true)); // sent between the search's answer and the lookup's
        await Poll(monitor);
        Assert.Single(Toasts());
    }

    [Fact]
    public async Task TheToastHistoryKeepsListedItemsAndForgetsTheOthersADayOld()
    {
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        for (var i = 0; i < 5; i++)
        {
            _slack.ConversationMarks["D" + i] = "1.000000";
            _slack.Direct.Clear(); // the last item leaves the list
            _slack.Direct.Add(Match("D" + i, Ts(0, 1), im: true));
            await Poll(monitor);
        }
        Assert.Equal(5, Toasts().Count);
        Assert.Equal(5, monitor.ToastedCount); // not a day old yet
        _time.Now += TimeSpan.FromDays(1);
        await Poll(monitor);
        Assert.Equal(1, monitor.ToastedCount); // the listed one stays, though it is more than a day old
        Assert.Equal(5, Toasts().Count);
    }

    [Fact]
    public async Task ToastsAreOffByDefault()
    {
        var (_, monitor) = Start(Json());
        await monitor.Tick(CancellationToken.None);
        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Direct.Add(Match("D1", Ts(0), im: true));
        _slack.ConversationMarks["D1"] = "1.000000";
        await monitor.Tick(CancellationToken.None);
        Assert.Equal(1, monitor.Snapshot(true).Count);
        Assert.Empty(Toasts());
    }

    [Fact]
    public async Task AToastNeverCarriesTheTextEvenWithShowMessageTextOn()
    {
        _slack.People["UBOB"] = "Bob";
        _slack.ConversationMarks["D1"] = "1.000000";
        var (_, monitor) = Start(Json(text: true, toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        _time.Now += TimeSpan.FromMinutes(1);
        _slack.Direct.Add(Match("D1", Ts(0), user: "UBOB", im: true, text: "secret words"));
        await monitor.Tick(CancellationToken.None);
        Assert.Equal("secret words", Assert.Single(monitor.Snapshot(true).Items).Text);
        Assert.Equal(["title=Slack | text=Bob"], Toasts().Select(Shown));
    }

    [Fact]
    public async Task AnItemWaitingForItsReadMarkIsNotToasted()
    {
        // 21 conversations with a read message each; after two polls every mark is known
        for (var i = 0; i < 21; i++)
        {
            _slack.Direct.Add(Match("D" + i, Ts(100 + i), im: true));
            _slack.ConversationMarks["D" + i] = Ts(90);
        }
        var (_, monitor) = Start(Json(toast: true));
        await monitor.Tick(CancellationToken.None); // the baseline
        await Poll(monitor);

        // a new message in each, all read in Slack: one conversation's mark is not fetched in this poll, and its old mark
        // would call the message unread
        for (var i = 0; i < 21; i++)
        {
            _slack.Direct.Add(Match("D" + i, Ts(0, 1), im: true, text: "read already"));
            _slack.ConversationMarks["D" + i] = Ts(0, 2);
        }
        _slack.Calls.Clear();
        await Poll(monitor);
        Assert.Equal(20, _slack.Calls.Count(c => c.Method == "conversations.info"));
        Assert.Empty(Toasts());
        await Poll(monitor); // its mark: read
        Assert.Empty(Toasts());

        // a message that is unread: toasted once its mark is fetched
        _slack.Direct.Add(Match("D0", Ts(0, 3), im: true));
        await Poll(monitor);
        Assert.Single(Toasts());
    }

    // ---------------------------------------------------------------- fakes

    private sealed class FakeTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        /// <summary>Runs at each clock read, before it returns: a test can act at that moment of the monitor's work.</summary>
        public Action? OnRead;
        public override DateTimeOffset GetUtcNow()
        {
            OnRead?.Invoke();
            return Now;
        }
    }

    /// <summary>Slack's Web API, as far as the monitor uses it.</summary>
    private sealed class FakeSlack : HttpMessageHandler
    {
        public readonly List<(string Method, Uri Uri, string? Auth)> Calls = [];
        public readonly List<JsonObject> Mentions = [];
        public readonly List<JsonObject> Direct = [];
        public readonly Dictionary<string, string?> ConversationMarks = [];
        public readonly Dictionary<string, string?> ThreadMarks = [];
        public readonly Dictionary<string, string> People = [];
        public Func<string, HttpResponseMessage?>? Override;
        public Action<string>? OnCall;
        /// <summary>auth.test's X-OAuth-Scopes header; none when null.</summary>
        public string? Scopes;
        /// <summary>Slack's clock: the Date header of each answer; none when null.</summary>
        public DateTimeOffset? Date;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            var method = uri.AbsolutePath["/api/".Length..];
            lock (Calls) Calls.Add((method, uri, request.Headers.Authorization?.ToString()));
            OnCall?.Invoke(method);
            if (Override?.Invoke(method) is { } overridden) return Task.FromResult(overridden);
            var q = HttpUtility.ParseQueryString(uri.Query);
            JsonObject body = method switch
            {
                "auth.test" => new() { ["ok"] = true, ["user_id"] = "UME", ["user"] = "me" },
                "search.messages" => new()
                {
                    ["ok"] = true,
                    ["messages"] = new JsonObject { ["matches"] = new JsonArray((q["query"] == "to:me" ? Direct : Mentions).Take(50).Select(m => (JsonNode)m.DeepClone()).ToArray()) },
                },
                "users.info" => People.TryGetValue(q["user"]!, out var name)
                    ? new() { ["ok"] = true, ["user"] = new JsonObject { ["profile"] = new JsonObject { ["display_name"] = name } } }
                    : Error("user_not_found"),
                "conversations.info" => ConversationMarks.TryGetValue(q["channel"]!, out var mark)
                    ? new() { ["ok"] = true, ["channel"] = new JsonObject { ["id"] = q["channel"], ["last_read"] = mark } }
                    : Error("channel_not_found"),
                "conversations.replies" => ThreadMarks.TryGetValue(q["channel"] + ":" + q["ts"], out var threadMark)
                    ? new() { ["ok"] = true, ["messages"] = new JsonArray(new JsonObject { ["ts"] = q["ts"], ["last_read"] = threadMark }) }
                    : Error("thread_not_found"),
                _ => Error("unknown_method"),
            };
            var response = Respond(body);
            response.Headers.Date = Date;
            if (method == "auth.test" && Scopes is not null) response.Headers.Add("X-OAuth-Scopes", Scopes);
            return Task.FromResult(response);
        }

        public static JsonObject Error(string code) => new() { ["ok"] = false, ["error"] = code };

        public static HttpResponseMessage Respond(JsonObject body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    }
}
