using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public sealed class WorkBuddyTasksTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("phonebox-workbuddy-tasks-").FullName;

    [Fact]
    public void CountsCompletedAndNamesTheRunningStep()
    {
        var dir = TaskDir("fixture");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Sum the quarter","status":"in_progress","id":"2"}
            """);
        File.WriteAllText(Path.Combine(dir, "3.json"), """
            {"subject":"Write the summary","status":"pending","id":"3"}
            """);

        var progress = WorkBuddyTasks.For("fixture", _home, titles: true);
        Assert.NotNull(progress);
        Assert.Equal(1, progress!.Value.Done);
        Assert.Equal(3, progress.Value.Total);
        Assert.Equal("Sum the quarter", progress.Value.Current);
    }

    [Fact]
    public void NoFolderForTheChatReadsAsNoList()
    {
        // the usual path: a chat that never used the task list has no folder at all,
        // and that must stay a plain "nothing to show" rather than an exception or 0/0
        Assert.Null(WorkBuddyTasks.For("never-used", _home));
    }

    [Fact]
    public void AFolderWithNoTaskInItReadsAsNoList()
    {
        TaskDir("empty");
        // a list of nothing gives the phone no denominator to draw, so it says nothing
        // instead of posing as a finished "0 of 0"
        Assert.Null(WorkBuddyTasks.For("empty", _home));
    }

    [Fact]
    public void OneBrokenFileDoesNotCostTheRestOfTheList()
    {
        var dir = TaskDir("broken");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        // a file caught mid-write: the phone still gets the tasks that did parse
        File.WriteAllText(Path.Combine(dir, "2.json"), "{broken");
        File.WriteAllText(Path.Combine(dir, "3.json"), """
            {"subject":"Write the summary","status":"pending","id":"3"}
            """);

        var progress = WorkBuddyTasks.For("broken", _home, titles: true);
        Assert.NotNull(progress);
        Assert.Equal(1, progress!.Value.Done);
        Assert.Equal(2, progress.Value.Total);
        Assert.Null(progress.Value.Current);
    }

    [Fact]
    public void TheDescriptionNeverReachesTheProgress()
    {
        var dir = TaskDir("private");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Look something up","description":"SECRET-TOKEN-123","status":"in_progress","id":"1"}
            """);

        var progress = WorkBuddyTasks.For("private", _home, titles: true);
        Assert.NotNull(progress);
        // the description is where a chat puts its long, sometimes private text: only the
        // subject and the state may leave this computer
        Assert.Equal("Look something up", progress!.Value.Current);
        Assert.DoesNotContain("SECRET-TOKEN-123", progress.Value.Current);
        Assert.DoesNotContain("SECRET-TOKEN-123", progress.Value.ToString());
    }

    [Fact]
    public void ALongSubjectIsClippedForThePhone()
    {
        var dir = TaskDir("long");
        var subject = new string('任', 60);
        File.WriteAllText(Path.Combine(dir, "1.json"), $$"""
            {"subject":"{{subject}}","status":"in_progress","id":"1"}
            """);

        var progress = WorkBuddyTasks.For("long", _home, titles: true);
        Assert.NotNull(progress);
        // the card shows a line of text, not a paragraph: 40 characters, then the ellipsis
        Assert.Equal(new string('任', 40) + "…", progress!.Value.Current);
        Assert.EndsWith("…", progress.Value.Current);
    }

    [Fact]
    public void TheStepTouchedLastIsTheOneNamed()
    {
        // a list can hold more than one step in progress, and the file order says nothing about
        // which the chat is on: the one updated last is the only honest answer
        var dir = TaskDir("parallel");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Older step","status":"in_progress","id":"1","updatedAt":100}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Newer step","status":"in_progress","id":"2","updatedAt":200}
            """);

        var progress = WorkBuddyTasks.For("parallel", _home, titles: true);
        Assert.NotNull(progress);
        Assert.Equal(2, progress!.Value.Total);
        Assert.Equal("Newer step", progress.Value.Current);
    }

    [Fact]
    public void AStepWithoutAnUpdatedStampNeverBeatsAStampedOne()
    {
        // a list written before the field existed must not win on a missing stamp alone
        var dir = TaskDir("unstamped");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Unstamped step","status":"in_progress","id":"1"}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Stamped step","status":"in_progress","id":"2","updatedAt":1}
            """);

        Assert.Equal("Stamped step", WorkBuddyTasks.For("unstamped", _home, titles: true)?.Current);
    }

    [Fact]
    public void ATeamChatIsFoundByItsTeamsLeadSession()
    {
        // a chat run as a team writes its list under the team's name, so the session id alone
        // finds nothing; the team config is the only thing that ties the two together
        var dir = TaskDir("squad");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        Team("squad", "3f2b7a1c-team");

        var progress = WorkBuddyTasks.For("3f2b7a1c-team", _home);
        Assert.NotNull(progress);
        Assert.Equal(1, progress!.Value.Done);
        Assert.Equal(1, progress.Value.Total);
    }

    [Fact]
    public void NoChatFolderAndNoTeamFolderReadsAsNoList()
    {
        // a home that has never run a team has no teams folder at all: the lookup has to
        // come back empty instead of throwing on the walk
        Assert.Null(WorkBuddyTasks.For("3f2b7a1c-team", _home));
    }

    [Fact]
    public void ABrokenTeamConfigDoesNotHideTheOtherTeams()
    {
        var dir = TaskDir("good");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Sum the quarter","status":"in_progress","id":"1"}
            """);
        // a config caught mid-write sits beside a readable one: the chat still resolves
        var broken = Directory.CreateDirectory(Path.Combine(_home, ".workbuddy", "teams", "bad")).FullName;
        File.WriteAllText(Path.Combine(broken, "config.json"), "{broken");
        Team("good", "9c1d4e2f-team");

        var progress = WorkBuddyTasks.For("9c1d4e2f-team", _home, titles: true);
        Assert.NotNull(progress);
        Assert.Equal("Sum the quarter", progress!.Value.Current);
    }

    [Fact]
    public void ATeamAddedBesideABrokenOneStillAppears()
    {
        // the warm-cache path: a map is already cached from a settled read, then a second team is added next to a
        // config that is caught mid-write. The read cannot settle, so it is not cached — but the team it did read must
        // still answer, or adding a team while a neighbour is broken would hide it until that neighbour is fixed.
        var first = TaskDir("first");
        File.WriteAllText(Path.Combine(first, "1.json"), """
            {"subject":"Sum the quarter","status":"completed","id":"1"}
            """);
        Team("first", "1a1b1c1d-team");
        Assert.NotNull(WorkBuddyTasks.For("1a1b1c1d-team", _home)); // seeds the cache with "first"

        var second = TaskDir("second");
        File.WriteAllText(Path.Combine(second, "1.json"), """
            {"subject":"Draft the summary","status":"in_progress","id":"1"}
            """);
        Team("second", "2b2b2b2b-team");
        var broken = Directory.CreateDirectory(Path.Combine(_home, ".workbuddy", "teams", "broken")).FullName;
        File.WriteAllText(Path.Combine(broken, "config.json"), "{half");

        // the team added during an unsettled read answers for this call
        var progress = WorkBuddyTasks.For("2b2b2b2b-team", _home, titles: true);
        Assert.NotNull(progress);
        Assert.Equal("Draft the summary", progress!.Value.Current);
        // and the team the cache already knew about is still answered, not lost with the failed read
        Assert.NotNull(WorkBuddyTasks.For("1a1b1c1d-team", _home));
    }

    [Fact]
    public void ADeletedTeamIsNotBroughtBackByALockedNeighbour()
    {
        // the previous map fills in only the teams whose own config could not be read: a team whose folder is gone
        // must stay gone even while another team's config is locked, or its chat keeps the deleted team's progress
        var beta = TaskDir("beta");
        File.WriteAllText(Path.Combine(beta, "1.json"), """
            {"subject":"Draft the summary","status":"in_progress","id":"1"}
            """);
        Team("beta", "5e5e5e5e-team");
        Team("gamma", "6f6f6f6f-team");
        Assert.NotNull(WorkBuddyTasks.For("5e5e5e5e-team", _home)); // seeds the cache with beta and gamma

        Directory.Delete(Path.Combine(_home, ".workbuddy", "teams", "beta"), recursive: true);
        var gammaConfig = Path.Combine(_home, ".workbuddy", "teams", "gamma", "config.json");
        FileStream held;
        try { held = new FileStream(gammaConfig, FileMode.Open, FileAccess.Read, FileShare.None); }
        // the file could not be held exclusively here (something else has it open), so the read cannot be made to fail: nothing to test
        catch (IOException) { return; }
        using (held)
        {
            // beta's task folder is still on disk, but no team leads to it any more
            Assert.Null(WorkBuddyTasks.For("5e5e5e5e-team", _home));
        }
    }

    [Fact]
    public void TheChatsOwnFolderWinsOverATeamOfTheSameName()
    {
        // a team folder is shared by every chat that ran in that team, so the chat's own list
        // is the more specific answer whenever both exist
        var own = TaskDir("4a5b6c7d-session");
        File.WriteAllText(Path.Combine(own, "1.json"), """
            {"subject":"Own task","status":"completed","id":"1"}
            """);
        var team = TaskDir("squad");
        File.WriteAllText(Path.Combine(team, "1.json"), """
            {"subject":"Team task","status":"pending","id":"1"}
            """);
        File.WriteAllText(Path.Combine(team, "2.json"), """
            {"subject":"Team task two","status":"pending","id":"2"}
            """);
        Team("squad", "4a5b6c7d-session");

        var progress = WorkBuddyTasks.For("4a5b6c7d-session", _home);
        Assert.NotNull(progress);
        Assert.Equal(1, progress!.Value.Total);
        Assert.Equal(1, progress.Value.Done);
    }

    [Fact]
    public void TheLeadSessionMatchesWhateverItsCase()
    {
        var dir = TaskDir("squad");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        // the id is a UUID, so its case carries no meaning: a config that spelled it differently
        // must still find the chat
        Team("squad", "3F2B7A1C-TEAM");

        Assert.NotNull(WorkBuddyTasks.For("3f2b7a1c-team", _home));
        Assert.NotNull(WorkBuddyTasks.For("3F2B7A1C-TEAM", _home));
    }

    [Fact]
    public void ProgressIsOffUntilTheSettingTurnsItOn()
    {
        // a task list is the chat's own plan of what you are working on, so it stays on this
        // computer until asked for — like the sessions it belongs to
        Assert.False(new ConfigStore(Path.Combine(_home, "config.json")).Get().WorkBuddy.ShowProgress);
    }

    /// <summary>The second switch: the subject is a sentence the chat wrote, so it is dropped while the count — a
    /// number, naming nothing — is still shared. Both switches off is the separate case covered below.</summary>
    [Fact]
    public void TitlesOffKeepsTheCountAndDropsTheSubject()
    {
        var dir = TaskDir("fixture");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Sum the quarter","status":"in_progress","id":"2"}
            """);

        var progress = WorkBuddyTasks.For("fixture", _home, titles: false);
        Assert.NotNull(progress);
        // "3/7" is drawn from these two and they must survive: the row still has to show how far the chat got
        Assert.Equal(1, progress!.Value.Done);
        Assert.Equal(2, progress.Value.Total);
        Assert.Null(progress.Value.Current);
    }

    [Fact]
    public void TitlesOnCarriesTheSubject()
    {
        var dir = TaskDir("fixture");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Sum the quarter","status":"in_progress","id":"1"}
            """);

        var progress = WorkBuddyTasks.For("fixture", _home, titles: true);
        Assert.Equal("Sum the quarter", progress!.Value.Current);
    }

    /// <summary>A step file far larger than any real one is skipped unread rather than parsed on every frame.</summary>
    [Fact]
    public void AStepFileOverTheSizeCapIsSkipped()
    {
        var dir = TaskDir("huge");
        // a description padded past the cap: one task beside it still answers, so the skip is visible as a count
        var padding = new string('x', 300 * 1024);
        File.WriteAllText(Path.Combine(dir, "1.json"), $$"""
            {"subject":"Padded step","description":"{{padding}}","status":"in_progress","id":"1"}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Small step","status":"completed","id":"2"}
            """);

        var progress = WorkBuddyTasks.For("huge", _home);
        Assert.NotNull(progress);
        Assert.Equal(1, progress!.Value.Total);
        Assert.Equal(1, progress.Value.Done);
        // the oversized step is not counted, so its subject is not the one named either
        Assert.Null(progress.Value.Current);
    }

    [Fact]
    public void TheWorkDataCarriesNoProgressWhileTheSettingIsOff()
    {
        var dir = TaskDir("fixture");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        var cfg = new ConfigStore(ConfigFile(showProgress: false));
        var monitor = new SessionMonitor(NullLogger<SessionMonitor>.Instance, cfg) { Sessions = [WorkRow()] };

        // the tasks are there and readable: what keeps them off the phone is the switch alone
        Assert.Empty(ProgressOf(WorkFeed.Build(monitor, GitHub(), cfg.Get().WorkBuddy, homeDir: _home)).EnumerateObject());
    }

    [Fact]
    public void TheWorkDataCarriesProgressUnderTheRowId()
    {
        var dir = TaskDir("fixture");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Sum the quarter","status":"in_progress","id":"2"}
            """);
        var cfg = new ConfigStore(ConfigFile(showProgress: true, titles: true));
        var monitor = new SessionMonitor(NullLogger<SessionMonitor>.Instance, cfg) { Sessions = [WorkRow()] };

        // the key is the id the phone already has the chat under, so it needs no second lookup
        var entry = ProgressOf(WorkFeed.Build(monitor, GitHub(), cfg.Get().WorkBuddy, homeDir: _home)).GetProperty("workbuddy:fixture");
        Assert.Equal(1, entry.GetProperty("done").GetInt32());
        Assert.Equal(2, entry.GetProperty("total").GetInt32());
        Assert.Equal("Sum the quarter", entry.GetProperty("current").GetString());
        // the steps list is carried when titles are on
        Assert.True(entry.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array);
    }

    /// <summary>The row-detail switch travels to the phone as a lower-case string, and a hand-edited
    /// value that is not one of the three names reads as off rather than failing the whole file.</summary>
    [Theory]
    [InlineData("off", "off")]
    [InlineData("compact", "compact")]
    [InlineData("full", "full")]
    [InlineData("OFF", "off")]          // hand-edited case: read, not refused
    [InlineData("3", "off")]            // a number is not a name: off, not a failed parse
    [InlineData("\"", "off")]           // a string that is not a name: off, not a failed parse
    public void ThePublicConfigCarriesTheRowDetailSwitchAndUnknownValuesReadAsOff(string written, string expected)
    {
        var path = Path.Combine(_home, "config-detail.json");
        // built by concatenation: a raw interpolated literal cannot hold this many braces without escaping them
        File.WriteAllText(path, "{\"workbuddy\":{\"sessions\":true,\"showProgress\":true,\"shareSessionTitles\":true,\"progressDetail\":\"" + written.Replace("\"", "\\\"") + "\"}}");
        var cfg = new ConfigStore(path);
        // the phone reads the public projection, not the stored config: serialize what it receives,
        // so a projection that drops or rewrites progressDetail fails here instead of on the phone
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(cfg.Get().ToPublic(), new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var wb = doc.RootElement.GetProperty("workBuddy");
        Assert.Equal(expected, wb.GetProperty("progressDetail").GetString());
    }

    /// <summary>The two switches, end to end as the phone reads them: progress on and titles off must still deliver
    /// the numbers the row draws "3/7" from, and must deliver no subject.</summary>
    [Fact]
    public void TheWorkDataCarriesTheCountButNoSubjectWhileTitlesAreOff()
    {
        var dir = TaskDir("fixture");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Sum the quarter","status":"in_progress","id":"2"}
            """);
        var cfg = new ConfigStore(ConfigFile(showProgress: true, titles: false));
        var monitor = new SessionMonitor(NullLogger<SessionMonitor>.Instance, cfg) { Sessions = [WorkRow()] };

        var entry = ProgressOf(WorkFeed.Build(monitor, GitHub(), cfg.Get().WorkBuddy, homeDir: _home)).GetProperty("workbuddy:fixture");
        Assert.Equal(1, entry.GetProperty("done").GetInt32());
        Assert.Equal(2, entry.GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("current").ValueKind);
        // steps must be an empty array when titles are off
        Assert.True(entry.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array && steps.GetArrayLength() == 0);
        // the subject reached nothing else in the frame either
        Assert.DoesNotContain("Sum the quarter", JsonSerializer.Serialize(WorkFeed.Build(monitor, GitHub(), cfg.Get().WorkBuddy, homeDir: _home)));
    }

    /// <summary>The session id comes from a status file and becomes a folder name: an id that could climb out of
    /// ~/.workbuddy/tasks is refused, not cleaned up, because a "fixed up" id would list another folder's tasks as
    /// this chat's own. Windows strips trailing dots and spaces from a path before it is opened, so an id like
    /// "fixture." or "fixture " would name the fixture folder on Windows and be its own folder elsewhere; "..." or
    /// ". " would read ~/.workbuddy/tasks itself the way "." does. Refused everywhere, with a test, so the answer
    /// is the same on every platform the agent runs on.</summary>
    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("../tasks/fixture")]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData("C:secret")]
    [InlineData("a\u0000b")]
    [InlineData("fixture.")]
    [InlineData("fixture ")]
    [InlineData("fixture. .")]
    [InlineData("...")]
    [InlineData(". ")]
    public void ASessionIdThatCouldLeaveTheTasksFolderIsRefused(string sessionId)
    {
        var dir = TaskDir("fixture");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);

        // the folder is there and readable: what keeps it off this id is the shape of the id alone
        Assert.NotNull(WorkBuddyTasks.For("fixture", _home));
        Assert.Null(WorkBuddyTasks.For(sessionId, _home));
    }

    /// <summary>A status file may carry an id whose task file is briefly unreadable (a half-written or locked step).
    /// The frame must lose that row's progress, not every row's: /api/work and the live stream answer for the other
    /// chats even with one bad row. The bad row's id passes <see cref="WorkBuddyIds.Usable"/>; only its read fails,
    /// so the defensive catch inside the reader is what keeps the frame alive.</summary>
    [Fact]
    public void OneBadRowCannotFailTheWholeProgressFrame()
    {
        var dir = TaskDir("fixture");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        // the broken row has a usable id and a list on disk; the read itself is what fails while the frame is built
        var brokenDir = TaskDir("broken");
        var brokenFile = Path.Combine(brokenDir, "1.json");
        File.WriteAllText(brokenFile, """
            {"subject":"Sum the quarter","status":"in_progress","id":"1"}
            """);
        FileStream held;
        try { held = new FileStream(brokenFile, FileMode.Open, FileAccess.Read, FileShare.None); }
        // the file could not be held exclusively here (something else has it open), so the read cannot be made to fail: nothing to test
        catch (IOException) { return; }
        using (held)
        {
            var cfg = new ConfigStore(ConfigFile(showProgress: true));
            var monitor = new SessionMonitor(NullLogger<SessionMonitor>.Instance, cfg)
            {
                Sessions =
                [
                    new("workbuddy:broken", "workbuddy", "broken", "project", "busy", null, 0, 0),
                    WorkRow(),
                ]
            };

            var frame = WorkFeed.Build(monitor, GitHub(), cfg.Get().WorkBuddy, homeDir: _home);
            var progress = ProgressOf(frame);
            Assert.False(progress.TryGetProperty("workbuddy:broken", out _));
            Assert.Equal(1, progress.GetProperty("workbuddy:fixture").GetProperty("total").GetInt32());
        }
    }

    [Fact]
    public void AHandEditedZeroLeavesProgressOffAndTheRestOfTheFileIntact()
    {
        // a boolean a person typed by hand can be 0. Without the opt-in converter the whole document fails to
        // deserialise, so the neighbouring "sessions": true is lost along with it and the previous config stays
        // in force; with it the zero is simply off and the rest of the file reads as written.
        var path = Path.Combine(_home, "hand-edited.json");
        File.WriteAllText(path, """{"workbuddy":{"sessions":true,"showProgress":0}}""");

        var workBuddy = new ConfigStore(path).Get().WorkBuddy;
        Assert.False(workBuddy.ShowProgress);
        Assert.True(workBuddy.Sessions);
    }

    /// <summary>A folder holding more step files than a chat could ever write is walked to the cap only.</summary>
    [Fact]
    public void OnlyTheFirstTwoHundredStepFilesAreCounted()
    {
        var dir = TaskDir("many");
        // the first 200 (ordinal by name) are completed, the rest pending: a cap that kept them all would answer 250
        for (var i = 0; i < 250; i++)
            File.WriteAllText(Path.Combine(dir, $"{i:000}.json"),
                $$"""{"subject":"Step {{i}}","status":"{{(i < 200 ? "completed" : "pending")}}","id":"{{i}}"}""");

        var progress = WorkBuddyTasks.For("many", _home);
        Assert.NotNull(progress);
        Assert.Equal(200, progress!.Value.Total);
        Assert.Equal(200, progress.Value.Done);

        // the folder's time is moved without touching a step, so the next call has to list and cap again rather than
        // answer from the cache: a truncation taken before the sort would then hand over a different two hundred
        Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow.AddSeconds(30));
        var again = WorkBuddyTasks.For("many", _home);
        Assert.Equal(200, again!.Value.Total);
        Assert.Equal(200, again.Value.Done);
    }

    /// <summary>A teams folder with more folders than a person has teams is walked to the cap only, sorted first so
    /// the stamp and the map describe the same two hundred on every frame.</summary>
    [Fact]
    public void OnlyTheFirstTwoHundredTeamFoldersAreLookedAt()
    {
        var root = Path.Combine(_home, ".workbuddy", "teams");
        // named so that the wanted team sorts past the cap: "team249" is the 250th of these, and never looked at
        for (var i = 0; i < 250; i++) Team($"team{i:000}", $"{i:000}-lead");
        // both teams have a readable list; only the one whose config is inside the cap can be found
        foreach (var name in new[] { "team000", "team249" })
            File.WriteAllText(Path.Combine(TaskDir(name), "1.json"), """
                {"subject":"Sum the quarter","status":"in_progress","id":"1"}
                """);

        Assert.NotNull(WorkBuddyTasks.For("000-lead", _home));
        Assert.Null(WorkBuddyTasks.For("249-lead", _home));

        // moved without adding a team, so the walk happens again: a cap applied before the sort would pick a
        // different two hundred here and the row would flicker between teams
        Directory.SetLastWriteTimeUtc(root, DateTime.UtcNow.AddSeconds(30));
        Assert.NotNull(WorkBuddyTasks.For("000-lead", _home));
        Assert.Null(WorkBuddyTasks.For("249-lead", _home));
    }

    /// <summary>A config larger than any team's is skipped unread rather than parsed on every frame: it cannot name
    /// a team the phone should see, and a readable neighbour must still answer.</summary>
    [Fact]
    public void ATeamConfigOverTheSizeCapIsSkipped()
    {
        var dir = TaskDir("huge");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Sum the quarter","status":"completed","id":"1"}
            """);
        var team = Directory.CreateDirectory(Path.Combine(_home, ".workbuddy", "teams", "huge")).FullName;
        File.WriteAllText(Path.Combine(team, "config.json"),
            "{\"name\":\"huge\",\"leadSessionId\":\"huge-lead\",\"note\":\"" + new string('x', 70 * 1024) + "\"}");
        Team("good", "good-lead");
        var goodDir = TaskDir("good");
        File.WriteAllText(Path.Combine(goodDir, "1.json"), """
            {"subject":"Good step","status":"completed","id":"1"}
            """);

        Assert.Null(WorkBuddyTasks.For("huge-lead", _home));
        var progress = WorkBuddyTasks.For("good-lead", _home);
        Assert.NotNull(progress);
        Assert.Equal(1, progress!.Value.Total);
    }

    /// <summary>The subject is cached beside the counts, so the second switch costs a field rather than a re-parse of
    /// every step file on the frame that follows it.</summary>
    [Fact]
    public void TheSameProcessReadsTheSubjectOnceTheSwitchTurnsItOn()
    {
        var dir = TaskDir("toggle");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Sum the quarter","status":"in_progress","id":"2"}
            """);

        // titles off first: this is the read that fills the cache, and it must cache the subject it did not share
        var off = WorkBuddyTasks.For("toggle", _home, titles: false);
        Assert.Null(off!.Value.Current);
        Assert.Equal(1, off.Value.Done);

        // the switch turned on: the list on disk has not moved, so the answer has to come from what was kept
        var on = WorkBuddyTasks.For("toggle", _home, titles: true);
        Assert.Equal("Sum the quarter", on!.Value.Current);
        Assert.Equal(1, on.Value.Done);
        Assert.Equal(2, on.Value.Total);

        // and back off again, which must not leave the subject behind
        Assert.Null(WorkBuddyTasks.For("toggle", _home, titles: false)!.Value.Current);
    }

    /// <summary>A filesystem with a one-second clock can land a write and the frame that read it in the same tick, so
    /// the stamp's length is the only thing that tells the two apart. This is the CI failure this guards: a list
    /// read as "1 of 1" and never revisited because nothing about it appeared to have moved.</summary>
    [Fact]
    public void ARewriteInTheSameTickIsStillCounted()
    {
        var dir = TaskDir("same-tick");
        var path = Path.Combine(dir, "1.json");
        File.WriteAllText(path, """
            {"subject":"Sum the quarter","status":"completed","id":"1"}
            """);
        var fileStamp = File.GetLastWriteTimeUtc(path);
        var dirStamp = Directory.GetLastWriteTimeUtc(dir);
        Assert.Equal(1, WorkBuddyTasks.For("same-tick", _home)!.Value.Total);

        // rewritten within the same tick and with the folder's own time put back: the name and the time are unchanged,
        // and the longer body is all that is left to notice
        File.WriteAllText(path, """
            {"subject":"Sum the quarter","status":"in_progress","id":"1","updatedAt":5,"note":"a longer body"}
            """);
        File.SetLastWriteTimeUtc(path, fileStamp);
        Directory.SetLastWriteTimeUtc(dir, dirStamp);

        var progress = WorkBuddyTasks.For("same-tick", _home, titles: true);
        Assert.NotNull(progress);
        Assert.Equal(0, progress!.Value.Done);
        Assert.Equal("Sum the quarter", progress.Value.Current);
    }

    /// <summary>A config that stays broken used to leave every read unsettled, so the map was never cached and every
    /// other team's config was parsed again on every frame for as long as it stayed broken. That is invisible from
    /// the outside — the teams it did read answered either way — except in one place: an unsettled read never replaces
    /// what was cached, so a team deleted while its neighbour is broken kept answering from the old map forever.</summary>
    [Fact]
    public void ABrokenConfigIsSettledUntilItsOwnFileMoves()
    {
        // two good teams, read once so the map is cached
        foreach (var name in new[] { "alpha", "beta" })
        {
            File.WriteAllText(Path.Combine(TaskDir(name), "1.json"), """
                {"subject":"Sum the quarter","status":"in_progress","id":"1"}
                """);
            Team(name, $"{name}-lead");
        }
        Assert.NotNull(WorkBuddyTasks.For("beta-lead", _home));

        // beta is deleted and a permanently unreadable config appears beside it: both change the stamp, so the map is
        // read again — and this read has to be the final answer, or beta comes back from the cache it was deleted from
        Directory.Delete(Path.Combine(_home, ".workbuddy", "teams", "beta"), recursive: true);
        var broken = Directory.CreateDirectory(Path.Combine(_home, ".workbuddy", "teams", "zzz")).FullName;
        File.WriteAllText(Path.Combine(broken, "config.json"), "{broken");

        Assert.NotNull(WorkBuddyTasks.For("alpha-lead", _home));
        Assert.Null(WorkBuddyTasks.For("beta-lead", _home));

        // and the broken file is still retried when it is written: its time and length move, so the stamp does too
        File.WriteAllText(Path.Combine(TaskDir("zzz"), "1.json"), """
            {"subject":"Fixed config","status":"completed","id":"1"}
            """);
        File.WriteAllText(Path.Combine(broken, "config.json"), """
            {"name":"zzz","leadSessionId":"zzz-lead"}
            """);
        Assert.NotNull(WorkBuddyTasks.For("zzz-lead", _home));
    }

    [Fact]
    public void TheStepsListCarriesEveryStepsSubjectAndStatus()
    {
        var dir = TaskDir("steps");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Sum the quarter","status":"in_progress","id":"2"}
            """);
        File.WriteAllText(Path.Combine(dir, "3.json"), """
            {"subject":"Write the summary","status":"pending","id":"3"}
            """);

        var progress = WorkBuddyTasks.For("steps", _home, titles: true, steps: true);
        Assert.NotNull(progress);
        Assert.Equal(3, progress!.Value.Steps.Count);
        Assert.Equal("Read the spreadsheet", progress.Value.Steps[0].Subject);
        Assert.Equal("completed", progress.Value.Steps[0].Status);
        Assert.Equal("Sum the quarter", progress.Value.Steps[1].Subject);
        Assert.Equal("in_progress", progress.Value.Steps[1].Status);
        Assert.Equal("Write the summary", progress.Value.Steps[2].Subject);
        Assert.Equal("pending", progress.Value.Steps[2].Status);
    }

    [Fact]
    public void StepsListIsEmptyWhenTitlesAreOff()
    {
        var dir = TaskDir("steps-off");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);

        // the row draws no steps (progressDetail off): no list at all, whatever the names switch says
        Assert.Empty(WorkBuddyTasks.For("steps-off", _home, titles: true)!.Value.Steps);
        // the row draws them, names not shared: each step's state, never its subject
        var progress = WorkBuddyTasks.For("steps-off", _home, titles: false, steps: true);
        Assert.NotNull(progress);
        var step = Assert.Single(progress!.Value.Steps);
        Assert.Null(step.Subject);
        Assert.Equal("completed", step.Status);
    }

    [Theory]
    [InlineData("off", false)]
    [InlineData("compact", true)]
    [InlineData("full", true)]
    public void TheWorkDataCarriesTheStepListOnlyWhenTheRowDrawsIt(string detail, bool listed)
    {
        var dir = TaskDir("fixture");
        File.WriteAllText(Path.Combine(dir, "1.json"), """
            {"subject":"Read the spreadsheet","status":"completed","id":"1"}
            """);
        File.WriteAllText(Path.Combine(dir, "2.json"), """
            {"subject":"Sum the quarter","status":"in_progress","id":"2"}
            """);
        var path = Path.Combine(_home, "detail-" + detail + ".json");
        File.WriteAllText(path, "{\"workbuddy\":{\"sessions\":true,\"showProgress\":true,\"shareSessionTitles\":true,\"progressDetail\":\"" + detail + "\"}}");
        var cfg = new ConfigStore(path);
        var monitor = new SessionMonitor(NullLogger<SessionMonitor>.Instance, cfg) { Sessions = [WorkRow()] };

        var frame = WorkFeed.Build(monitor, GitHub(), cfg.Get().WorkBuddy, homeDir: _home);
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(frame, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        // the panel reads the setting from the frame itself
        Assert.Equal(detail, doc.RootElement.GetProperty("workbuddy").GetProperty("progressDetail").GetString());
        var entry = doc.RootElement.GetProperty("progress").GetProperty("workbuddy:fixture");
        Assert.Equal(listed ? 2 : 0, entry.GetProperty("steps").GetArrayLength());
        // off is what #853 sent: the count and the running step, and "Read the spreadsheet" nowhere
        Assert.Equal("Sum the quarter", entry.GetProperty("current").GetString());
        Assert.Equal(listed, doc.RootElement.GetRawText().Contains("Read the spreadsheet"));
    }

    /// <summary>Step files are numbered, so "10" must come after "2": compared as text a long
    /// list draws out of order, and past the file cap the wrong steps are the ones kept.</summary>
    [Fact]
    public void TheStepsListIsInNumericOrder()
    {
        var dir = TaskDir("numeric");
        for (var i = 1; i <= 12; i++)
            File.WriteAllText(Path.Combine(dir, $"{i}.json"),
                $$"""{"subject":"Step {{i}}","status":"{{(i <= 10 ? "completed" : "pending")}}","id":"{{i}}"}""");

        var progress = WorkBuddyTasks.For("numeric", _home, titles: true, steps: true);
        Assert.NotNull(progress);
        // text order would list 1, 10, 11, 12, 2, … and cap the list at the wrong tail
        Assert.Equal("Step 10", progress!.Value.Steps[9].Subject);
        Assert.Equal("Step 11", progress.Value.Steps[10].Subject);
        Assert.Equal("Step 12", progress.Value.Steps[11].Subject);
    }

    private string TaskDir(string sessionId) =>
        Directory.CreateDirectory(Path.Combine(_home, ".workbuddy", "tasks", sessionId)).FullName;

    private void Team(string name, string leadSessionId)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_home, ".workbuddy", "teams", name)).FullName;
        File.WriteAllText(Path.Combine(dir, "config.json"), $$"""
            {"name":"{{name}}","leadSessionId":"{{leadSessionId}}"}
            """);
    }

    /// <summary>A config file of its own per test: ConfigStore watches the path, so a shared one would leak settings.</summary>
    private string ConfigFile(bool showProgress, bool titles = true, string name = "config.json")
    {
        var path = Path.Combine(_home, name);
        // built by concatenation: a raw interpolated literal cannot hold this many braces without escaping them
        File.WriteAllText(path, "{\"workbuddy\":{\"sessions\":true,\"showProgress\":" + (showProgress ? "true" : "false")
            + ",\"shareSessionTitles\":" + (titles ? "true" : "false") + "}}");
        return path;
    }

    private static AgentSession WorkRow() =>
        new("workbuddy:fixture", "workbuddy", "fixture", "project", "idle", null, 0, 0);

    private static GitHubMonitor GitHub() => new(NullLogger<GitHubMonitor>.Instance);

    /// <summary>The progress block of the work payload as the phone reads it, after a real serialisation.</summary>
    private static JsonElement ProgressOf(object work)
    {
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(work, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        return doc.RootElement.GetProperty("progress").Clone();
    }

    public void Dispose() => Directory.Delete(_home, recursive: true);
}
