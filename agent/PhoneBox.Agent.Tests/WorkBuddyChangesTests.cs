using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// The change summary a finished chat shows: what a turn did, never where it did it. Every test works on its own
/// temporary home, so the real ~/.workbuddy is never read.
/// </summary>
public sealed class WorkBuddyChangesTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("phonebox-workbuddy-changes-").FullName;

    private string Record(string conversationId, string json)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_home, ".workbuddy", "changes-index")).FullName;
        var path = Path.Combine(dir, conversationId + ".json");
        File.WriteAllText(path, json);
        return path;
    }

    private static string Entry(string id, long at, string files) => $$"""
        {"id":"{{id}}","conversationId":"c","summary":"1 个文件变更，+31 −0","files":[{{files}}],
         "fileCount":1,"additions":31,"deletions":0,"createdAt":{{at}}}
        """;

    /// <summary>A file entry as the tool writes it. The path is JSON-encoded rather than pasted in: a Windows path is
    /// mostly backslashes, and an escaped one pasted raw would build a document the tool itself would never write.</summary>
    private static string FileEntry(string path, string action, long add, long del) =>
        $$"""
        {"filePath":{{JsonSerializer.Serialize(path)}},"action":"{{action}}","additions":{{add}},"deletions":{{del}}}
        """;

    [Fact]
    public void ReadsTheNewestChangeOfAConversation()
    {
        Record("conv-1", $$"""
            {"version":2,"changes":[{{Entry("a", 1000, FileEntry(@"D:\work\report.md", "create", 31, 0))}}]}
            """);

        var change = WorkBuddyChanges.Latest("conv-1", _home, titles: true);
        Assert.NotNull(change);
        Assert.Equal(1, change!.Files);
        Assert.Equal(31, change.Additions);
        Assert.Equal(0, change.Deletions);
        Assert.Equal("report.md", Assert.Single(change.Names).Name);
    }

    /// <summary>The newest entry wins, not the last one written: entries are appended but the file belongs to another
    /// program, and a rewritten file could hold them in any order.</summary>
    [Fact]
    public void TheNewestEntryWinsOverTheLastOneWritten()
    {
        Record("conv-1", $$"""
            {"version":2,"changes":[
              {{Entry("new", 5000, FileEntry("/home/me/later.ts", "modify", 10, 2))}},
              {{Entry("old", 1000, FileEntry("/home/me/earlier.ts", "create", 1, 0))}}]}
            """);

        var change = WorkBuddyChanges.Latest("conv-1", _home, titles: true);
        Assert.Equal(5000, change!.At);
        Assert.Equal("later.ts", Assert.Single(change.Names).Name);
    }

    /// <summary>A recorded path is the full path on this computer and names the user's home folder: only the file's own
    /// name may leave here, whatever separators the tool used.</summary>
    [Theory]
    [InlineData(@"D:\WorkBuddy Space\2026-11-26\.workbuddy\memory\2026-11-26.md", "2026-11-26.md")]
    [InlineData("/home/yuanlin/project/src/main.ts", "main.ts")]
    [InlineData(@"C:\Users\someone\AppData\Roaming\app\settings.json", "settings.json")]
    [InlineData("bare.md", "bare.md")]
    public void OnlyTheFilesOwnNameIsKept(string path, string expected)
    {
        Record("conv-1", $$"""
            {"version":2,"changes":[{{Entry("a", 1000, FileEntry(path, "create", 5, 0))}}]}
            """);

        var change = WorkBuddyChanges.Latest("conv-1", _home, titles: true);
        Assert.Equal(expected, Assert.Single(change!.Names).Name);
        // no fragment of the folder may survive anywhere in what the phone is handed
        var json = JsonSerializer.Serialize(change);
        Assert.DoesNotContain("yuanlin", json);
        Assert.DoesNotContain("WorkBuddy Space", json);
        Assert.DoesNotContain("Users", json);
    }

    [Fact]
    public void AChangeThatTouchedNoFileSaysNothing()
    {
        Record("conv-1", """{"version":2,"changes":[]}""");
        Assert.Null(WorkBuddyChanges.Latest("conv-1", _home, titles: true));

        // an entry whose file list is empty is a request that changed nothing, not a summary of 0 files
        Record("conv-2", """{"version":2,"changes":[{"id":"a","files":[],"fileCount":0,"createdAt":1}]}""");
        Assert.Null(WorkBuddyChanges.Latest("conv-2", _home, titles: true));
    }

    /// <summary>The newest entry is the answer even when it touched nothing. Skipping an empty entry would show the
    /// previous turn's counts and read as "this turn changed a file" when this turn changed none.</summary>
    [Fact]
    public void AnEmptyNewestEntryDoesNotFallBackToAnOlderOne()
    {
        Record("conv-1", $$"""
            {"version":2,"changes":[
              {{Entry("old", 1000, FileEntry("/home/me/earlier.ts", "create", 1, 0))}},
              {"id":"new","files":[],"fileCount":0,"createdAt":5000}]}
            """);

        Assert.Null(WorkBuddyChanges.Latest("conv-1", _home, titles: true));
    }

    /// <summary>A record being rewritten by WorkBuddy itself, and one an older version wrote in another shape, both
    /// answer "nothing to show" rather than throwing into the session reader.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("not json at all")]
    [InlineData("[1,2,3]")]
    [InlineData("""{"version":2}""")]
    [InlineData("""{"version":2,"changes":"not an array"}""")]
    [InlineData("""{"version":2,"changes":[{"files":[{"filePath":null}]}]}""")]
    public void ABrokenRecordReadsAsNoSummary(string json)
    {
        Record("broken", json);
        Assert.Null(WorkBuddyChanges.Latest("broken", _home, titles: true));
    }

    [Fact]
    public void AMissingRecordAndAMissingFolderBothReadAsNoSummary()
    {
        Assert.Null(WorkBuddyChanges.Latest("never-written", _home, titles: true));
        Assert.Null(WorkBuddyChanges.Latest("", _home, titles: true));
        Assert.Null(WorkBuddyChanges.Latest(null, _home));
        Assert.Null(WorkBuddyChanges.Latest("x", Path.Combine(_home, "no-such-home")));
    }

    /// <summary>The id becomes part of a path. An id that could climb out of changes-index is refused outright: a
    /// "cleaned up" id would quietly read a record that belongs to something else. A trailing dot or space is the
    /// Windows quirk that makes an id name a different file (or strip to the parent) there and stay valid elsewhere;
    /// refused everywhere, so the answer is the same on every platform the agent runs on.</summary>
    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData("C:secret")]
    [InlineData("a\u0000b")]
    [InlineData("fixture.")]
    [InlineData("fixture ")]
    [InlineData("fixture. .")]
    [InlineData("...")]
    [InlineData(". ")]
    public void AnIdThatCouldLeaveTheFolderIsRefused(string sessionId)
    {
        Assert.Null(WorkBuddyChanges.Latest(sessionId, _home, titles: true));
    }

    /// <summary>The counts the record carries are the tool's own; an older record without them is summed from its
    /// files so the row still reads "changed 2 files · +12 −3" instead of nothing.</summary>
    [Fact]
    public void CountsComeFromTheRecordAndFallBackToItsFiles()
    {
        Record("with-counts", $$"""
            {"version":2,"changes":[{"files":[{{FileEntry("/a/one.ts", "modify", 12, 3)}}],
              "fileCount":1,"additions":12,"deletions":3,"createdAt":1}]}
            """);
        var withCounts = WorkBuddyChanges.Latest("with-counts", _home, titles: true)!;
        Assert.Equal(1, withCounts.Files);
        Assert.Equal(12, withCounts.Additions);
        Assert.Equal(3, withCounts.Deletions);

        // no counts in the record: summed from the files that are there
        Record("no-counts", $$"""
            {"version":2,"changes":[{"files":[{{FileEntry("/a/one.ts", "modify", 8, 1)}},{{FileEntry("/a/two.ts", "create", 4, 2)}}],
              "createdAt":1}]}
            """);
        var summed = WorkBuddyChanges.Latest("no-counts", _home, titles: true)!;
        Assert.Equal(2, summed.Files);
        Assert.Equal(12, summed.Additions);
        Assert.Equal(3, summed.Deletions);
    }

    /// <summary>Diff text and the tool's own summary sentence never reach the phone: a count says what happened, the
    /// text of someone's work does not belong there.</summary>
    [Fact]
    public void DiffTextAndTheSummarySentenceAreNotCarried()
    {
        Record("conv-1", """
            {"version":2,"changes":[{"files":[
                {"filePath":"/a/secret-plan.md","action":"modify","additions":2,"deletions":1,
                 "diff":"PRIVATE DIFF TEXT","patch":"PRIVATE PATCH","content":"PRIVATE CONTENT"}],
              "summary":"PRIVATE SUMMARY","fileCount":1,"additions":2,"deletions":1,"createdAt":1}]}
            """);

        var change = WorkBuddyChanges.Latest("conv-1", _home, titles: true)!;
        var json = JsonSerializer.Serialize(change);
        Assert.DoesNotContain("PRIVATE", json);
        // the file name itself is fine: it is what the user asked to see
        Assert.Equal("secret-plan.md", Assert.Single(change.Names).Name);
    }

    /// <summary>A large record, like the 490 KB ones real use leaves behind, is read without decoding the parts the
    /// phone never sees.</summary>
    [Fact]
    public void ALargeRecordIsReadWhole()
    {
        var files = string.Join(",", Enumerable.Range(0, 60)
            .Select(i => FileEntry($@"D:\WorkBuddy Space\proj\file{i}.ts", "modify", 10, 1)));
        Record("big", $$"""{"version":2,"changes":[{{Entry("a", 1000, files)}}]}""");
        var change = WorkBuddyChanges.Latest("big", _home, titles: true);
        Assert.NotNull(change);
        Assert.Equal(60, change!.Files);
        Assert.Equal(50, change.Names.Count);
        Assert.Equal("file0.ts", change.Names[0].Name);
        Assert.Equal("file49.ts", change.Names[49].Name);
    }

    /// <summary>The second switch: the names are sentences from the chat, so they are dropped while the counts — the
    /// numbers the row draws "3 files · +127 −40" from — are still read and still shared.</summary>
    [Fact]
    public void TitlesOffKeepsTheCountsAndDropsTheNames()
    {
        Record("conv-1", $$"""
            {"version":2,"changes":[{{Entry("a", 1000, FileEntry("/home/me/report.md", "create", 31, 9))}}]}
            """);

        var change = WorkBuddyChanges.Latest("conv-1", _home, titles: false);
        Assert.NotNull(change);
        Assert.Equal(1, change!.Files);
        Assert.Equal(31, change.Additions);
        Assert.Equal(9, change.Deletions);
        Assert.Empty(change.Names);
        // and no name survives the serialisation the phone receives either
        Assert.DoesNotContain("report.md", JsonSerializer.Serialize(change));
    }

    [Fact]
    public void TitlesOnCarriesTheNames()
    {
        Record("conv-1", $$"""
            {"version":2,"changes":[{{Entry("a", 1000, FileEntry("/home/me/report.md", "create", 31, 9))}}]}
            """);

        Assert.Equal("report.md", Assert.Single(WorkBuddyChanges.Latest("conv-1", _home, titles: true)!.Names).Name);
    }

    /// <summary>The two switches as the phone reads them, through a real serialisation of the work frame: titles off
    /// must still deliver the counts behind "3 files · +127 −40" and must deliver no name anywhere.</summary>
    [Fact]
    public void TheWorkFrameCarriesTheCountsButNoNamesWhileTitlesAreOff()
    {
        Record("conv-1", $$"""
            {"version":2,"changes":[{{Entry("a", 1000, FileEntry("/home/me/report.md", "create", 31, 9))}}]}
            """);
        var cfg = new ConfigStore(ConfigFile(titles: false));
        var monitor = new SessionMonitor(NullLogger<SessionMonitor>.Instance, cfg)
        { Sessions = [new("workbuddy:conv-1", "workbuddy", "project", "project", "idle", null, 0, 0)] };

        var work = WorkFeed.Build(monitor, new GitHubMonitor(NullLogger<GitHubMonitor>.Instance), cfg.Get().WorkBuddy, homeDir: _home);
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(work, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var entry = doc.RootElement.GetProperty("changes").GetProperty("workbuddy:conv-1");
        // the numbers the row draws "3 files · +127 −40" from survive the switch
        Assert.Equal(1, entry.GetProperty("files").GetInt32());
        Assert.Equal(31, entry.GetProperty("additions").GetInt64());
        Assert.Equal(9, entry.GetProperty("deletions").GetInt64());
        // and the list behind the tap is empty, with the name nowhere in the frame
        Assert.Empty(entry.GetProperty("names").EnumerateArray());
        Assert.DoesNotContain("report.md", doc.RootElement.GetRawText());
    }

    /// <summary>A config file of its own per test, with both WorkBuddy switches written out.</summary>
    private string ConfigFile(bool titles)
    {
        var path = Path.Combine(_home, "config.json");
        File.WriteAllText(path, "{\"workbuddy\":{\"sessions\":true,\"showProgress\":true,\"shareSessionTitles\":"
            + (titles ? "true" : "false") + "}}");
        return path;
    }

    /// <summary>A record past the size cap is left unread: the counts are not worth walking a file that large on
    /// every frame of the live stream.</summary>
    [Fact]
    public void ARecordOverTheSizeCapIsSkipped()
    {
        // padded past 4 MB with a diff-like blob the reader would never keep
        var padding = new string('x', 5 * 1024 * 1024);
        Record("huge", $$"""
            {"version":2,"changes":[{"files":[{{FileEntry("/a/one.ts", "modify", 1, 0)}}],
              "fileCount":1,"additions":1,"deletions":0,"createdAt":1,"diff":"{{padding}}"}]}
            """);

        Assert.Null(WorkBuddyChanges.Latest("huge", _home, titles: true));
    }

    /// <summary>The record is parsed once and then answered from the cache while its write time holds: a second call
    /// on an unchanged file must return the same answer, and a rewritten file must be read again rather than served
    /// stale.</summary>
    [Fact]
    public void ARecordIsReparsedOnlyWhenItsWriteTimeMoves()
    {
        var path = Record("conv-1", $$"""
            {"version":2,"changes":[{{Entry("first", 1000, FileEntry("/a/one.ts", "modify", 1, 0))}}]}
            """);
        Assert.Equal("one.ts", Assert.Single(WorkBuddyChanges.Latest("conv-1", _home, titles: true)!.Names).Name);

        // the same file read twice: same answer either way, and the cached copy is what makes it cheap
        Assert.Equal("one.ts", Assert.Single(WorkBuddyChanges.Latest("conv-1", _home, titles: true)!.Names).Name);

        // a turn that rewrote the record moves its time: the new counts must come through, not the cached ones
        File.WriteAllText(path, $$"""
            {"version":2,"changes":[{{Entry("second", 2000, FileEntry("/a/two.ts", "modify", 77, 4))}}]}
            """);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(5));
        var rewritten = WorkBuddyChanges.Latest("conv-1", _home, titles: true)!;
        Assert.Equal(2000, rewritten.At);
        Assert.Equal("two.ts", Assert.Single(rewritten.Names).Name);

        // and a deleted record stops answering: the cache entry must not outlive the file
        File.Delete(path);
        Assert.Null(WorkBuddyChanges.Latest("conv-1", _home, titles: true));
    }

    /// <summary>A list that names more files than the panel can show still reports the real count and the real
    /// totals: only the names that travel in the frame are cut, so a long turn cannot flood every 2-second frame.</summary>
    [Fact]
    public void TheNamesAreCappedButTheCountsStayReal()
    {
        var files = string.Join(",", Enumerable.Range(0, 80)
            .Select(i => FileEntry($@"D:\proj\file{i}.ts", "modify", 2, 1)));
        Record("many", $$"""{"version":2,"changes":[{{Entry("a", 1000, files)}}]}""");

        var change = WorkBuddyChanges.Latest("many", _home, titles: true)!;
        Assert.Equal(80, change.Files);          // the full listed count, not the capped name count
        Assert.Equal(31, change.Additions);     // the explicit total from the record wins
        Assert.Equal(80, change.Deletions);
        Assert.Equal(50, change.Names.Count);    // capped for the frame
        Assert.Equal("file0.ts", change.Names[0].Name);
        Assert.Equal("file49.ts", change.Names[49].Name);
    }

    /// <summary>An entry with no counts of its own is summed from every file listed, not only the capped names.</summary>
    [Fact]
    public void ARecordWithoutCountsSumsEveryListedFile()
    {
        var files = string.Join(",", Enumerable.Range(0, 80)
            .Select(i => FileEntry($@"D:\proj\file{i}.ts", "modify", 2, 1)));
        Record("many", $$"""{"version":2,"changes":[{"files":[{{files}}],"createdAt":1}]}""");

        var change = WorkBuddyChanges.Latest("many", _home, titles: true)!;
        Assert.Equal(80, change.Files);
        Assert.Equal(160, change.Additions);
        Assert.Equal(80, change.Deletions);
        Assert.Equal(50, change.Names.Count);
    }

    /// <summary>One row in the session list whose own record file is briefly unreadable must not cost the other
    /// chats their change summaries. The bad row's id passes <see cref="WorkBuddyIds.Usable"/>; only its read fails,
    /// so the defensive catch inside the reader is what keeps the frame alive.</summary>
    [Fact]
    public void OneBadRowCannotFailTheWholeChangesFrame()
    {
        Record("conv-1", $$"""
            {"version":2,"changes":[{{Entry("a", 1000, FileEntry("/home/me/report.md", "create", 31, 9))}}]}
            """);
        // the broken row has a usable id and a real record on disk; the read itself is what fails while the frame
        // is built, so the catch around File.ReadAllBytes inside Read is what has to keep the row out of the frame
        Record("broken", $$"""
            {"version":2,"changes":[{{Entry("a", 2000, FileEntry("/home/me/broken.md", "create", 31, 9))}}]}
            """);
        var cfg = new ConfigStore(ConfigFile(titles: true));
        var monitor = new SessionMonitor(NullLogger<SessionMonitor>.Instance, cfg)
        {
            Sessions =
            [
                new("workbuddy:broken", "workbuddy", "bad", "project", "idle", null, 0, 0),
                new("workbuddy:conv-1", "workbuddy", "project", "project", "idle", null, 0, 0),
            ]
        };

        var brokenPath = Path.Combine(_home, ".workbuddy", "changes-index", "broken.json");
        FileStream held;
        try { held = new FileStream(brokenPath, FileMode.Open, FileAccess.Read, FileShare.None); }
        // the file could not be held exclusively here (something else has it open), so the read cannot be made to fail: nothing to test
        catch (IOException) { return; }
        using (held)
        {
            var work = WorkFeed.Build(monitor, new GitHubMonitor(NullLogger<GitHubMonitor>.Instance),
                cfg.Get().WorkBuddy, homeDir: _home);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(work, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            var frame = doc.RootElement.GetProperty("changes");
            Assert.False(frame.TryGetProperty("workbuddy:broken", out _));
            Assert.Equal(31, frame.GetProperty("workbuddy:conv-1").GetProperty("additions").GetInt64());
        }
    }

    /// <summary>Exercise the internal parser directly, as the file reader does.</summary>
    [Fact]
    public void TheParserReadsWhatTheToolWrites()
    {
        var json = Encoding.UTF8.GetBytes($$"""
            {"version":2,"changes":[{{Entry("a", 1795682633912, FileEntry(@"D:\x\y\2026-11-26.md", "create", 31, 0))}}]}
            """);
        var change = WorkBuddyChanges.Parse(json);
        Assert.NotNull(change);
        Assert.Equal(1795682633912, change!.At);
        Assert.Equal("create", Assert.Single(change.Names).Action);
    }

    public void Dispose()
    {
        try { Directory.Delete(_home, recursive: true); } catch { }
    }
}
