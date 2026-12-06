using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// Always allow on WorkBuddy's card: the memory (~/.workbuddy/phonebox-always.json, keyed by
/// workspace + tool), the switch it sits behind (Settings › General › WorkBuddy, off by default), the
/// high-risk, question and countdown exclusions on the agent, the settings page's list and Forget, and
/// the end-to-end path (a remembered request is allowed without a card; the phone's Always answer is
/// remembered and returned as allow).
/// </summary>
[Collection("Approval request expiry")] // shares the static PhoneLastSeen with ApprovalExpiryTests
public sealed class WorkBuddyAlwaysTests : IDisposable
{
    private readonly long _phone = Interlocked.Read(ref ApprovalStore.PhoneLastSeen);
    private readonly string _home = Directory.CreateTempSubdirectory("pb-wb-always-").FullName;
    private readonly string _dir = Directory.CreateTempSubdirectory("pb-wb-always-cfg-").FullName;
    private readonly PushStore _events;
    // a fully qualified workspace on whatever system runs the tests (nothing is created there)
    private readonly string _app;

    public WorkBuddyAlwaysTests()
    {
        _events = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "events.json"));
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, long.MaxValue);
        Directory.CreateDirectory(Path.Combine(_home, ".workbuddy"));
        Directory.CreateDirectory(Path.Combine(_home, ".claude"));
        File.WriteAllText(Path.Combine(_home, ".workbuddy", "settings.json"), "{}");
        _app = Path.Combine(_home, "Work", "app");
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, _phone);
        _events.Dispose();
        try { Directory.Delete(_home, recursive: true); } catch (IOException) { }
        Directory.Delete(_dir, recursive: true);
    }

    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();

    private ApprovalStore Store(ILogger<ApprovalStore>? log = null) => new(_events, log ?? NullLogger<ApprovalStore>.Instance);
    private static SessionMonitor Sessions() => new(NullLogger<SessionMonitor>.Instance);

    /// <summary>A WorkBuddy setup that reaches the phone: Ask on the phone and an AI sessions widget that allows it,
    /// with Allow always on or off. Written to the same file each time, so a store made earlier reads it again.</summary>
    private ConfigStore WidgetConfig(bool alwaysAllow = true, int countdown = 10, int timeout = 90, bool claude = false)
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            claude = new { phoneApprovals = claude, timeoutSec = 30 },
            workBuddy = new { phoneApprovals = true, alwaysAllow, alwaysCountdownSec = countdown, timeoutSec = timeout },
            pages = new[] { new { enabled = true, widgets = new[] { new { type = "sessions", options = new { workBuddyApprovals = true } } } } },
        }));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(Interlocked.Increment(ref _writes)));
        return new ConfigStore(path);
    }
    private static int _writes;

    private JsonElement Request(string tool = "Read", string? cwd = null, string file = "a.txt") =>
        Json(JsonSerializer.Serialize(new { tool_name = tool, session_id = "s", cwd = cwd ?? _app, tool_input = new { file_path = file } }));

    // the home is passed through, like the hook's own optional homeDir: nothing here
    // ever writes into the real ~/.workbuddy
    private Task<object?> WorkBuddyAsync(JsonElement input, ConfigStore cfg, ApprovalStore store) =>
        ClaudeHook.HandleWorkBuddyAsync(input, cfg, store, Sessions(), CancellationToken.None, homeDir: _home);

    private static async Task<Approval> CardAsync(ApprovalStore store)
    {
        for (var i = 0; i < 100; i++)
        {
            if (store.Snapshot() is [var card]) return card;
            await Task.Delay(20);
        }
        throw new TimeoutException("no card reached the phone");
    }

    private static JsonElement Decision(object? output) =>
        JsonSerializer.SerializeToElement(output).GetProperty("hookSpecificOutput").GetProperty("decision");

    private static string FileOf(string home) => Path.Combine(home, ".workbuddy", "phonebox-always.json");

    // ---------------------------------------------------------------- the memory itself

    [Fact]
    public void RememberThenIsAlways()
    {
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Read", _home));
        Assert.True(WorkBuddyAlways.Remember(_app, "Read", _home));
        Assert.True(WorkBuddyAlways.IsAlways(_app, "Read", _home));
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Grep", _home));
        Assert.False(WorkBuddyAlways.IsAlways(Path.Combine(_home, "Work", "other"), "Read", _home));
    }

    [Fact]
    public void SpellingsOfTheSameFolderMatch()
    {
        WorkBuddyAlways.Remember(_app, "Read", _home);
        Assert.True(WorkBuddyAlways.IsAlways(_app + Path.DirectorySeparatorChar, "Read", _home));
        Assert.True(WorkBuddyAlways.IsAlways(Path.Combine(_home, "Work", ".", "app"), "Read", _home));
        Assert.True(WorkBuddyAlways.IsAlways(Path.Combine(_home, "Work", "x", "..", "app"), "Read", _home));
        if (OperatingSystem.IsWindows())
        {
            Assert.True(WorkBuddyAlways.IsAlways(_app.Replace('\\', '/'), "Read", _home));
            Assert.True(WorkBuddyAlways.IsAlways(_app.ToUpperInvariant(), "Read", _home));
        }
    }

    [Fact]
    public void ADifferentFolderNeverMatches()
    {
        WorkBuddyAlways.Remember(_app, "Read", _home);
        Assert.False(WorkBuddyAlways.IsAlways(_app + "2", "Read", _home));                       // a sibling with a longer name
        Assert.False(WorkBuddyAlways.IsAlways(Path.Combine(_app, "sub"), "Read", _home));        // a folder inside it
        Assert.False(WorkBuddyAlways.IsAlways(Path.Combine(_home, "Work"), "Read", _home));      // the folder above it
        Assert.False(WorkBuddyAlways.IsAlways(Path.Combine(_home, "Other", "app"), "Read", _home)); // the same name elsewhere
        Assert.False(WorkBuddyAlways.IsAlways("app", "Read", _home));                            // relative: never matched
        Assert.False(WorkBuddyAlways.IsAlways(".", "Read", _home));
        Assert.False(WorkBuddyAlways.IsAlways(_app + "|Read", "Read", _home));
        // on Linux and macOS (a volume can be case-sensitive) two names that differ only in case, or by a trailing
        // space, are two folders
        if (!OperatingSystem.IsWindows())
        {
            Assert.False(WorkBuddyAlways.IsAlways(Path.Combine(_home, "Work", "APP"), "Read", _home));
            Assert.False(WorkBuddyAlways.IsAlways(_app + " ", "Read", _home));
        }
    }

    [Fact]
    public void ARememberedEntrySurvivesAReReadFromTheFile()
    {
        WorkBuddyAlways.Remember(_app, "Read", _home);
        // the file really holds the entry (a fresh home reads it back)
        var home2 = Directory.CreateTempSubdirectory("pb-wb-always-2-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(home2, ".workbuddy"));
            File.WriteAllText(FileOf(home2), File.ReadAllText(FileOf(_home)));
            Assert.True(WorkBuddyAlways.IsAlways(_app, "Read", home2));
            var entry = Assert.Single(WorkBuddyAlways.All(home2));
            Assert.Equal(_app, entry.Path);
            Assert.Equal("Read", entry.Tool);
        }
        finally { Directory.Delete(home2, recursive: true); }
    }

    [Fact]
    public void TheFileIsReplacedWholeAndNoTemporaryFileIsLeft()
    {
        WorkBuddyAlways.Remember(_app, "Read", _home);
        WorkBuddyAlways.Remember(_app, "Grep", _home);
        Assert.Equal(2, JsonDocument.Parse(File.ReadAllText(FileOf(_home))).RootElement.EnumerateObject().Count());
        Assert.Equal([FileOf(_home)], Directory.GetFiles(Path.GetDirectoryName(FileOf(_home))!, "phonebox-always*"));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(FileOf(_home)));
    }

    [Fact]
    public void ABrokenFileReadsAsEmptyAndDoesNotThrow()
    {
        File.WriteAllText(FileOf(_home), "{ not json");
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Read", _home));
        Assert.Empty(WorkBuddyAlways.All(_home));
        // and the next Remember replaces it with a working file
        Assert.True(WorkBuddyAlways.Remember(_app, "Read", _home));
        Assert.True(WorkBuddyAlways.IsAlways(_app, "Read", _home));
    }

    [Fact]
    public void AFileThatCannotBeReadIsNoAnswerAndIsNotWrittenOver()
    {
        WorkBuddyAlways.Remember(_app, "Read", _home);
        Assert.True(WorkBuddyAlways.IsAlways(_app, "Read", _home));
        // the file is replaced by something that cannot be read as a file
        File.Delete(FileOf(_home));
        Directory.CreateDirectory(FileOf(_home));
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Read", _home));         // the cached entry no longer counts
        Assert.False(WorkBuddyAlways.Remember(_app, "Grep", _home));         // nothing is written over it
        Assert.False(WorkBuddyAlways.ForgetFromSettings(WorkBuddyAlways.Key(_app, "Read"), _home)); // Forget says so
        Assert.Null(WorkBuddyAlways.ForSettings(_home)); // and so does the list: an error, never an empty list
        Assert.True(Directory.Exists(FileOf(_home)));
        Directory.Delete(FileOf(_home));
    }

    [Fact]
    public void AnEntryEditedInByHandCountsOnlyWhenTheAgentWouldHaveWrittenIt()
    {
        var key = WorkBuddyAlways.Key(_app, "Read")!;
        var other = WorkBuddyAlways.Key(Path.Combine(_home, "Work", "other"), "Read")!;
        File.WriteAllText(FileOf(_home), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            // a high-risk tool is never auto-allowed, whatever the file says
            [WorkBuddyAlways.Key(_app, "Bash")!] = new { allowedAt = 1, tool = "Bash", path = _app },
            // a key that does not belong to its own path
            [other] = new { allowedAt = 2, tool = "Read", path = _app },
            // a relative workspace
            [".|Grep"] = new { allowedAt = 3, tool = "Grep", path = "." },
        }));
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Bash", _home));
        Assert.False(WorkBuddyAlways.IsAlways(Path.Combine(_home, "Work", "other"), "Read", _home));
        Assert.False(WorkBuddyAlways.IsAlways(".", "Grep", _home));
        Assert.Empty(WorkBuddyAlways.All(_home));
        Assert.DoesNotContain(key, WorkBuddyAlways.All(_home).Select(e => e.Key));
    }

    [Theory]
    [InlineData("", "Read")]
    [InlineData("app", "Read")]       // relative
    [InlineData(null, "")]            // no tool
    [InlineData(null, "Write")]       // high risk
    [InlineData(null, "Bash")]
    [InlineData(null, "PowerShell")]
    [InlineData(null, "mcp__x__y")]
    [InlineData(null, "AskUserQuestion")] // a question is answered, never allowed
    [InlineData(null, "WebFetch")]    // read-only on the card, but reaches the network: any later URL would pass
    [InlineData(null, "WebSearch")]
    [InlineData(null, "read")]        // the name as sent, not a look-alike
    public void WhatMayNotBeRememberedIsNot(string? cwd, string tool)
    {
        Assert.False(WorkBuddyAlways.Remember(cwd ?? _app, tool, _home));
        Assert.False(WorkBuddyAlways.IsAlways(cwd ?? _app, tool, _home));
        Assert.Empty(WorkBuddyAlways.All(_home));
        Assert.False(File.Exists(FileOf(_home)));
    }

    [Fact]
    public void TheOldestEntryIsDroppedPastTheCap()
    {
        for (var i = 0; i < 300; i++) WorkBuddyAlways.Remember(Path.Combine(_home, "work", $"p{i}"), "Read", _home);
        Assert.True(WorkBuddyAlways.IsAlways(Path.Combine(_home, "work", "p299"), "Read", _home));
        // the first workspace written has been dropped: the cap held
        Assert.False(WorkBuddyAlways.IsAlways(Path.Combine(_home, "work", "p0"), "Read", _home));
        Assert.Equal(WorkBuddyAlways.MaxEntries, WorkBuddyAlways.All(_home).Count);
    }

    [Fact]
    public void AFileWithMoreThanTheCapKeepsTheNewest()
    {
        var entries = new Dictionary<string, object>();
        for (var i = 0; i < 300; i++)
        {
            var path = Path.Combine(_home, "work", $"p{i}");
            entries[WorkBuddyAlways.Key(path, "Read")!] = new { allowedAt = 1000 + i, tool = "Read", path };
        }
        File.WriteAllText(FileOf(_home), JsonSerializer.Serialize(entries));
        Assert.Equal(WorkBuddyAlways.MaxEntries, WorkBuddyAlways.All(_home).Count);
        Assert.True(WorkBuddyAlways.IsAlways(Path.Combine(_home, "work", "p299"), "Read", _home));
        Assert.False(WorkBuddyAlways.IsAlways(Path.Combine(_home, "work", "p0"), "Read", _home));
    }

    // ---------------------------------------------------------------- the settings page's list and Forget

    [Fact]
    public void TheSettingsListNamesTheFolderAndForgetRemovesOneOrAll()
    {
        var other = Path.Combine(_home, "Work", "other");
        WorkBuddyAlways.Remember(_app, "Read", _home);
        WorkBuddyAlways.Remember(other, "Grep", _home);
        var list = JsonSerializer.SerializeToElement(WorkBuddyAlways.ForSettings(_home)).GetProperty("entries");
        Assert.Equal(2, list.GetArrayLength());
        var app = list.EnumerateArray().Single(e => e.GetProperty("tool").GetString() == "Read");
        Assert.Equal("app", app.GetProperty("name").GetString()); // the folder name, as the card shows it
        Assert.Equal(_app, app.GetProperty("path").GetString());

        // Forget: one row, by its key
        Assert.True(WorkBuddyAlways.ForgetFromSettings(app.GetProperty("key").GetString(), _home));
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Read", _home));
        Assert.True(WorkBuddyAlways.IsAlways(other, "Grep", _home));
        Assert.DoesNotContain("Read", File.ReadAllText(FileOf(_home)));
        Assert.True(WorkBuddyAlways.ForgetFromSettings("no such key", _home)); // already gone is fine

        // Forget all: no key, and the file is deleted
        WorkBuddyAlways.Remember(_app, "Read", _home);
        Assert.True(WorkBuddyAlways.ForgetFromSettings(null, _home));
        Assert.False(File.Exists(FileOf(_home)));
        Assert.Empty(WorkBuddyAlways.All(_home));
        Assert.False(WorkBuddyAlways.IsAlways(other, "Grep", _home));
    }

    [Fact]
    public void TheWorkspaceNameIsWorkBuddysOwnWhenItHasOne()
    {
        File.WriteAllText(Path.Combine(_home, ".workbuddy", "workspace-display-names.json"), JsonSerializer.Serialize(new
        {
            workspaces = new Dictionary<string, object> { [_app] = new { displayName = "Quarterly report", path = _app } },
        }));
        WorkBuddyAlways.Remember(_app, "Read", _home);
        var row = JsonSerializer.SerializeToElement(WorkBuddyAlways.ForSettings(_home)).GetProperty("entries")[0];
        Assert.Equal("Quarterly report", row.GetProperty("name").GetString());
    }

    /// <summary>The list carries workspace paths and Forget changes what is auto-allowed: the settings page's own, never
    /// reachable with the phone's key over Wi-Fi or over USB.</summary>
    [Theory]
    [InlineData("GET")]
    [InlineData("DELETE")]
    public void TheListAndForgetAreSettingsPageOnly(string method)
    {
        Assert.False(Lan.AllowedOverLan("/api/workbuddy/always"));
        var lan = new LanConfig { Enabled = true, Port = 8766, Token = "phone-tok", WebhookToken = "hook-tok" };
        Assert.Equal(Lan.LanAccess.Denied, Lan.AuthorizeRequest(lan, method, "/api/workbuddy/always", "", "Bearer phone-tok", null));
        Assert.Equal(Lan.LanAccess.Denied, Lan.AuthorizeRequest(lan, method, "/api/workbuddy/always", "?key=x", "Bearer phone-tok", null));
        Assert.Equal(Lan.LanAccess.Denied, Lan.AuthorizeRequest(lan, method, "/api/workbuddy/always", "", "Bearer hook-tok", null));
        Assert.False(UsbLink.Allowed(method, "/api/workbuddy/always"));
    }

    // ---------------------------------------------------------------- the agent-side gate

    [Fact]
    public void OffersAlwaysOnlyForNonHighRiskPermissionCards()
    {
        Assert.True(ClaudeHook.OffersAlways("permission", highRisk: false));
        Assert.False(ClaudeHook.OffersAlways("permission", highRisk: true)); // a write always asks again
        Assert.False(ClaudeHook.OffersAlways("question", highRisk: false));  // a question is answered, not allowed
    }

    [Fact]
    public void HighRiskToolsAreJudgedOnTheAgent()
    {
        // "Write" is high risk (outside the read-only whitelist); "Read" is not
        Assert.True(ClaudeHook.IsHighRisk("Write"));
        Assert.False(ClaudeHook.IsHighRisk("Read"));
    }

    [Fact]
    public void AllowAlwaysIsOffByDefault()
    {
        Assert.False(new WorkBuddyConfig().AlwaysAllow);
        var path = Path.Combine(_dir, "empty.json");
        File.WriteAllText(path, "{}");
        Assert.False(new ConfigStore(path).Get().WorkBuddy.AlwaysAllow);
    }

    // ---------------------------------------------------------------- the switch off

    [Fact]
    public async Task WithTheSwitchOffTheCardHasNoAlwaysButtonAndAlwaysIsRefused()
    {
        var store = Store();
        var asking = WorkBuddyAsync(Request("Read"), WidgetConfig(alwaysAllow: false, countdown: 0), store);
        var card = await CardAsync(store);
        Assert.False(card.Always);               // no flag for the phone's third button
        Assert.Equal(0, card.AlwaysNotBefore);
        Assert.False(store.Decide(card.Id, "always")); // refused on the agent, whatever the phone sends
        Assert.True(store.Decide(card.Id, "allow"));
        Assert.Equal("allow", Decision(await asking).GetProperty("behavior").GetString());
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Read", _home)); // nothing new is remembered
        Assert.False(File.Exists(FileOf(_home)));
    }

    [Fact]
    public async Task WithTheSwitchOffARememberedRequestStillShowsACard()
    {
        WorkBuddyAlways.Remember(_app, "Read", _home);
        var store = Store();
        var asking = WorkBuddyAsync(Request("Read"), WidgetConfig(alwaysAllow: false), store);
        var card = await CardAsync(store); // the remembered entry is not applied
        Assert.False(card.Always);
        Assert.True(store.Decide(card.Id, "deny"));
        Assert.Equal("deny", Decision(await asking).GetProperty("behavior").GetString());
        Assert.True(WorkBuddyAlways.IsAlways(_app, "Read", _home)); // kept, for the settings page to list and forget
    }

    [Fact]
    public async Task ASwitchTurnedOffWhileTheCardWaitsRemembersNothing()
    {
        var store = Store();
        var asking = WorkBuddyAsync(Request("Read"), WidgetConfig(alwaysAllow: true, countdown: 0), store);
        var card = await CardAsync(store);
        Assert.True(card.Always);
        WidgetConfig(alwaysAllow: false, countdown: 0); // the same file, which the store reads again
        Assert.True(store.Decide(card.Id, "always")); // the card offered it, so the store takes it...
        Assert.Null(await asking);                     // ...but the hook gives no decision: WorkBuddy asks on its own
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Read", _home));
        Assert.False(File.Exists(FileOf(_home)));
    }

    // ---------------------------------------------------------------- the switch on, end to end through the hook

    /// <summary>WebFetch and WebSearch are read-only on the card (no second tap), but they reach the network: their
    /// cards never offer Always, the agent refuses it, and an entry for them in the file is never applied.</summary>
    [Theory]
    [InlineData("WebFetch")]
    [InlineData("WebSearch")]
    public async Task ANetworkToolIsNeverAllowedAlways(string tool)
    {
        var key = WorkBuddyAlways.WorkspaceKey(_app) + "|" + tool;
        File.WriteAllText(FileOf(_home), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            [key] = new { allowedAt = 1, tool, path = _app },
        }));
        var store = Store();
        var asking = WorkBuddyAsync(Request(tool), WidgetConfig(countdown: 0), store);
        var card = await CardAsync(store); // the entry in the file is not applied: a card goes up
        Assert.False(card.HighRisk);       // still read-only for the card itself
        Assert.False(card.Always);         // but no third button
        Assert.False(store.Decide(card.Id, "always")); // and the agent refuses it
        Assert.True(store.Decide(card.Id, "allow"));
        Assert.Equal("allow", Decision(await asking).GetProperty("behavior").GetString());
        Assert.False(WorkBuddyAlways.IsAlways(_app, tool, _home));
        Assert.Empty(WorkBuddyAlways.All(_home));
    }

    [Fact]
    public async Task ARememberedRequestIsAllowedWithoutACard()
    {
        WorkBuddyAlways.Remember(_app, "Read", _home);
        var store = Store();
        var decision = Decision(await WorkBuddyAsync(Request("Read"), WidgetConfig(), store));
        Assert.Equal("allow", decision.GetProperty("behavior").GetString());
        Assert.Empty(store.Snapshot()); // no card ever went up
    }

    [Fact]
    public async Task AnAlwaysBeforeTheCountdownIsRefusedAndTheCardStays()
    {
        var store = Store();
        var asking = WorkBuddyAsync(Request("Read"), WidgetConfig(countdown: 10), store);
        var card = await CardAsync(store);
        Assert.True(card.Always);              // the third button is on the card
        Assert.True(card.AlwaysNotBefore > card.CreatedAt); // behind its countdown
        Assert.Null(card.AlwaysPattern);       // WorkBuddy has no pattern to show
        Assert.False(card.HighRisk);
        // the countdown is a guard rail on the phone; the agent keeps the time too and refuses an early Always
        Assert.False(store.Decide(card.Id, "always"));
        Assert.Single(store.Snapshot()); // the card is still waiting
        Assert.True(store.Decide(card.Id, "allow"));
        Assert.Equal("allow", Decision(await asking).GetProperty("behavior").GetString());
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Read", _home)); // nothing remembered
    }

    [Fact]
    public async Task AnAlwaysPastTheCountdownIsRememberedAndAllowed()
    {
        var log = new ListLogger();
        var store = Store(log);
        var asking = WorkBuddyAsync(Request("Read"), WidgetConfig(countdown: 1), store);
        var card = await CardAsync(store);
        await Task.Delay(TimeSpan.FromSeconds(1.2)); // the phone waits out the countdown too
        Assert.True(store.Decide(card.Id, "always"));
        Assert.Equal("allow", Decision(await asking).GetProperty("behavior").GetString());
        Assert.True(WorkBuddyAlways.IsAlways(_app, "Read", _home)); // remembered
        Assert.Contains(log.Lines, l => l.Contains("Allow always remembered: Read in app"));
    }

    [Fact]
    public async Task ACountdownAsLongAsTheTimeToAnswerOffersNoButton()
    {
        var store = Store();
        var asking = WorkBuddyAsync(Request("Read"), WidgetConfig(countdown: 10, timeout: 10), store);
        var card = await CardAsync(store);
        Assert.False(card.Always); // it could never be taken before the card expires
        Assert.True(store.Decide(card.Id, "allow"));
        await asking;
    }

    [Fact]
    public async Task AHighRiskCardTakesNoAlwaysButton()
    {
        var store = Store();
        var asking = WorkBuddyAsync(Request("Write"), WidgetConfig(countdown: 0), store);
        var card = await CardAsync(store);
        Assert.True(card.HighRisk);
        Assert.False(card.Always);
        Assert.False(store.Decide(card.Id, "always"));
        Assert.True(store.Decide(card.Id, "allow"));
        Assert.Equal("allow", Decision(await asking).GetProperty("behavior").GetString());
        Assert.False(WorkBuddyAlways.IsAlways(_app, "Write", _home)); // never remembered
    }

    [Fact]
    public async Task ARelativeWorkspaceTakesNoAlwaysButton()
    {
        var store = Store();
        var asking = WorkBuddyAsync(Request("Read", cwd: "."), WidgetConfig(countdown: 0), store);
        var card = await CardAsync(store);
        Assert.False(card.Always);
        Assert.True(store.Decide(card.Id, "deny"));
        await asking;
    }

    [Fact]
    public async Task AQuestionCardTakesNoAlwaysButton()
    {
        var store = Store();
        var asking = WorkBuddyAsync(
            Json(JsonSerializer.Serialize(new { tool_name = "AskUserQuestion", session_id = "s", cwd = _app, tool_input = new { question = "Q?" } })),
            WidgetConfig(countdown: 0), store);
        var card = await CardAsync(store);
        Assert.Equal("question", card.Kind);
        Assert.False(card.Always);
        Assert.False(store.Decide(card.Id, "always"));
        Assert.True(store.Decide(card.Id, "skip"));
        Assert.Null(await asking); // a question has no hook equivalent
        Assert.False(File.Exists(FileOf(_home)));
    }

    [Fact]
    public async Task ClaudeItselfKeepsTwoButtons()
    {
        var store = Store();
        // WorkBuddy's switch on, and a remembered pair for the same workspace and tool: Claude Code uses neither
        var cfg = WidgetConfig(countdown: 0, claude: true);
        WorkBuddyAlways.Remember(_app, "Read", _home);
        var asking = ClaudeHook.HandleAsync(Request("Read"), cfg, store, Sessions(), CancellationToken.None);
        var card = await CardAsync(store);
        Assert.Equal("Claude Code", card.Source);
        Assert.False(card.Always); // unchanged: only WorkBuddy offers it
        Assert.False(store.Decide(card.Id, "always")); // a card whose Always is false refuses it
        Assert.True(store.Decide(card.Id, "allow"));
        Assert.Equal("allow", Decision(await asking).GetProperty("behavior").GetString());
        Assert.Empty(store.Snapshot());
    }

    [Fact]
    public async Task TheAutoAllowLogLineNamesTheToolAndFolderOnly()
    {
        WorkBuddyAlways.Remember(_app, "Read", _home);
        var log = new ListLogger();
        var store = Store(log);
        await WorkBuddyAsync(Request("Read", file: "secret-plan.txt"), WidgetConfig(), store);
        var line = Assert.Single(log.Lines, l => l.Contains("allowed without a card"));
        Assert.Contains("Read in app", line);
        Assert.DoesNotContain("secret-plan", line); // never the request's own detail
        Assert.DoesNotContain(_home, line);          // nor the full path
    }

    private sealed class ListLogger : ILogger<ApprovalStore>
    {
        public readonly List<string> Lines = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines) Lines.Add(formatter(state, exception));
        }
    }
}
