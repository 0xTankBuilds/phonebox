using System.Text.Json.Nodes;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// Claude Code inside WSL reads its hooks from the distro's ~/.claude/settings.json: with WSL watching on, Install
/// writes them there too (with curl, not curl.exe), and Remove finds them again through the record.
/// </summary>
public sealed class ClaudeHookWslTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("phonebox-claude-wsl-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private sealed class FakeWsl
    {
        public int Calls;
        public bool Running = true;
        public List<WslHomes.Entry> Distros { get; } = [];
        public IReadOnlyList<WslHomes.Entry> List() { Calls++; return Running ? Distros : []; }
    }

    // a distro share under the test folder, with a ~/.claude folder like one where Claude Code has been used
    private (FakeWsl Wsl, string Native, string InDistro, string State) Setup(bool claudeUsed = true)
    {
        var root = Path.Combine(_dir, "share", "Ubuntu");
        var home = Path.Combine(root, "home", "dev");
        Directory.CreateDirectory(claudeUsed ? Path.Combine(home, ".claude") : home);
        var wsl = new FakeWsl();
        wsl.Distros.Add(new WslHomes.Entry("Ubuntu", root, home));
        return (wsl, Path.Combine(_dir, "native", "settings.json"), Path.Combine(home, ".claude", "settings.json"),
            Path.Combine(_dir, "claude-hook-wsl.json"));
    }

    // what the chmod step was asked to restrict, per call (the real one runs wsl.exe, and only on Windows)
    private readonly List<IReadOnlyList<string>> _restricted = [];
    private string? _restrictError;

    private string? Install(bool install, bool wsl, (FakeWsl Wsl, string Native, string InDistro, string State) s) =>
        ClaudeHook.ConfigureAll(install, 18765, 30, null, wsl, s.Native, s.Wsl.List, s.State,
            restrict: paths => { _restricted.Add(paths); return _restrictError; });

    private static List<string> Commands(string path) =>
        JsonNode.Parse(File.ReadAllText(path))!["hooks"]!.AsObject()
            .SelectMany(ev => ev.Value!.AsArray().SelectMany(g => g!["hooks"]!.AsArray()))
            .Select(h => (string)h!["command"]!).ToList();

    [Fact]
    public void WithWslWatchingOnInstallWritesTheDistrosSettingsWithCurl()
    {
        var s = Setup();
        Assert.Null(Install(true, true, s));

        Assert.True(ClaudeHook.Installed(s.Native));
        Assert.True(ClaudeHook.Installed(s.InDistro)); // permission, the withdrawal hooks and the reply hook
        Assert.All(Commands(s.InDistro), c => Assert.StartsWith("curl -s ", c));
        Assert.Equal([s.InDistro], WslHookInstalls.Remembered(s.State));
    }

    [Fact]
    public void WithWslWatchingOffAndNoHookThereWslIsNeverAsked()
    {
        var s = Setup();
        Assert.Equal([s.Native], ClaudeHook.AllTargets(null, false, s.Native, s.Wsl.List, s.State).Select(t => t.Path));
        Assert.Null(Install(true, false, s));
        Assert.Null(Install(false, false, s));

        Assert.Equal(0, s.Wsl.Calls); // no wsl.exe, no \\wsl.localhost read
        Assert.False(File.Exists(s.InDistro));
        Assert.False(File.Exists(s.State));
    }

    [Fact]
    public void ADistroWhereClaudeCodeWasNeverUsedGetsNoHook()
    {
        var s = Setup(claudeUsed: false);
        Assert.Null(Install(true, true, s));
        Assert.False(File.Exists(s.InDistro));
        Assert.False(Directory.Exists(Path.GetDirectoryName(s.InDistro))); // ~/.claude is not created either
    }

    [Fact]
    public void TheSettingsListTheDistrosFileBeforeInstallAndMarkItWsl()
    {
        var s = Setup();
        var before = ClaudeHook.AllTargets(null, true, s.Native, s.Wsl.List, s.State);
        Assert.Equal([s.Native, s.InDistro], before.Select(t => t.Path));
        Assert.True(before[1].Wsl);
        Assert.False(before[1].Installed);

        Assert.Null(Install(true, true, s));
        Assert.True(ClaudeHook.AllTargets(null, true, s.Native, s.Wsl.List, s.State)[1].Installed);
    }

    [Fact]
    public void AHookInstalledInWslIsShownAndRemovedAfterWslWatchingIsTurnedOff()
    {
        var s = Setup();
        Assert.Null(Install(true, true, s));

        // WSL watching turned off: the settings still list the distro's file, and Remove takes the hooks off there
        Assert.Equal([s.Native, s.InDistro], ClaudeHook.AllTargets(null, false, s.Native, s.Wsl.List, s.State).Select(t => t.Path));
        Assert.Null(Install(false, false, s));
        Assert.Null(JsonNode.Parse(File.ReadAllText(s.InDistro))!["hooks"]);
        Assert.False(File.Exists(s.State)); // nothing left to remember

        var calls = s.Wsl.Calls;
        Assert.Equal([s.Native], ClaudeHook.AllTargets(null, false, s.Native, s.Wsl.List, s.State).Select(t => t.Path));
        Assert.Equal(calls, s.Wsl.Calls);
    }

    [Fact]
    public void AStoppedDistroIsNotStartedToRemoveTheHooksAndStaysListed()
    {
        var s = Setup();
        Assert.Null(Install(true, true, s));

        s.Wsl.Running = false;
        Assert.Contains("not running", Install(false, false, s));
        Assert.False(ClaudeHook.Installed(s.Native)); // the rest is still removed
        Assert.True(ClaudeHook.Installed(s.InDistro));
        var stopped = ClaudeHook.AllTargets(null, false, s.Native, s.Wsl.List, s.State).Single(t => t.Path == s.InDistro);
        Assert.True(stopped.Installed);
        Assert.False(stopped.Running);

        s.Wsl.Running = true;
        Assert.Null(Install(false, false, s));
        Assert.False(ClaudeHook.Installed(s.InDistro));
        Assert.Empty(WslHookInstalls.Remembered(s.State));
    }

    [Fact]
    public void InstallDoesNotMakeAClaudeFolderThatWasDeletedAgain()
    {
        var s = Setup();
        Assert.Null(Install(true, true, s));
        Directory.Delete(Path.GetDirectoryName(s.InDistro)!, recursive: true); // Claude Code removed from the distro

        Assert.Null(Install(true, true, s));
        Assert.False(Directory.Exists(Path.GetDirectoryName(s.InDistro)));
        Assert.Equal([s.InDistro], WslHookInstalls.Remembered(s.State)); // still looked at by Remove

        Assert.Null(Install(false, false, s));
        Assert.Empty(WslHookInstalls.Remembered(s.State));
    }

    // a second running distro where Claude Code has been used, next to the first one
    private string AddDistro(FakeWsl wsl, string name)
    {
        var root = Path.Combine(_dir, "share", name);
        var home = Path.Combine(root, "home", "dev");
        Directory.CreateDirectory(Path.Combine(home, ".claude"));
        wsl.Distros.Add(new WslHomes.Entry(name, root, home));
        return Path.Combine(home, ".claude", "settings.json");
    }

    [Fact]
    public void AnExistingRecordIsReplacedWithTheNewDistroAddedAndNoTemporaryFileStays()
    {
        var s = Setup();
        Assert.Null(Install(true, true, s));
        var second = AddDistro(s.Wsl, "Debian");

        Assert.Null(Install(true, true, s));
        Assert.Equal(new[] { s.InDistro, second }.Order(StringComparer.Ordinal), WslHookInstalls.Remembered(s.State).Order(StringComparer.Ordinal));
        Assert.True(ClaudeHook.Installed(second));
        Assert.False(File.Exists(s.State + ".tmp"));
    }

    [Fact]
    public void AFailedRecordWriteKeepsThePreviousRecordAndWritesNoNewHook()
    {
        var s = Setup();
        Assert.Null(Install(true, true, s));
        var before = File.ReadAllText(s.State);
        var second = AddDistro(s.Wsl, "Debian");
        Directory.CreateDirectory(s.State + ".tmp"); // the temporary file cannot be written

        Assert.Contains(s.State, Install(true, true, s));
        Assert.Equal(before, File.ReadAllText(s.State)); // the previous record is whole and still readable
        Assert.Equal([s.InDistro], WslHookInstalls.Remembered(s.State));
        Assert.False(File.Exists(second)); // not recorded, so not written either
        Assert.True(ClaudeHook.Installed(s.Native)); // the Windows hooks are still installed
    }

    [Fact]
    public void ALinkWindowsCannotFollowIsNotReplaced()
    {
        var s = Setup();
        // a link whose target cannot be read: through \\wsl.localhost a Linux symlink looks like this to Windows
        File.CreateSymbolicLink(s.InDistro, Path.Combine(_dir, "dotfiles", "claude", "settings.json"));

        Assert.Contains("link Windows cannot follow", Install(true, true, s));
        Assert.NotNull(new FileInfo(s.InDistro).LinkTarget); // still the link
        Assert.False(File.Exists(s.InDistro + ".phonebox.bak"));
        Assert.True(ClaudeHook.Installed(s.Native)); // the Windows hooks are still installed

        // nothing was written there: it is neither recorded nor counted as installed
        Assert.Empty(WslHookInstalls.Remembered(s.State));
        Assert.False(ClaudeHook.AllTargets(null, true, s.Native, s.Wsl.List, s.State).Single(t => t.Path == s.InDistro).Installed);

        Assert.Contains("link Windows cannot follow", Install(false, true, s));
        Assert.NotNull(new FileInfo(s.InDistro).LinkTarget);
        Assert.Empty(_restricted);
        // with WSL watching off, the link is no longer looked at
        Assert.Null(Install(false, false, s));
        Assert.DoesNotContain(ClaudeHook.AllTargets(null, false, s.Native, s.Wsl.List, s.State), t => t.Path == s.InDistro); // a recorded link is not made owner-only either: chmod would reach the file it points to
    }

    [Fact]
    public void ARecordedFileThatBecameALinkIsNotMadeOwnerOnlyThroughIt()
    {
        var s = Setup();
        Assert.Null(Install(true, true, s));
        _restricted.Clear();
        // replaced by a link to a dotfiles copy since: chmod would reach that copy
        File.Delete(s.InDistro);
        File.Delete(s.InDistro + ".phonebox.bak");
        File.CreateSymbolicLink(s.InDistro, Path.Combine(_dir, "dotfiles", "claude", "settings.json"));

        Assert.Contains("link Windows cannot follow", Install(false, true, s));
        Assert.Empty(_restricted);
        Assert.NotNull(new FileInfo(s.InDistro).LinkTarget);
        Assert.Equal([s.InDistro], WslHookInstalls.Remembered(s.State)); // still recorded: Remove reports it until it is fixed
    }

    [Fact]
    public void AFileWrittenInADistroIsMadeOwnerOnlyAgainWithItsBackup()
    {
        var s = Setup();
        File.WriteAllText(s.InDistro, """{"env":{"API_KEY":"x"}}""");

        Assert.Null(Install(true, true, s));
        Assert.Equal([[s.InDistro, s.InDistro + ".phonebox.bak"]], _restricted);

        // a failed chmod is reported, the hooks stay written
        _restrictError = "its mode could not be set to 600 (test)";
        Assert.Contains("could not be set to 600", Install(true, true, s));
        Assert.True(ClaudeHook.Installed(s.InDistro));
    }

    [Fact]
    public void ABackupWrittenBeforeAFailedConfigurationIsMadeOwnerOnlyToo()
    {
        var s = Setup();
        // the backup is written, then the hooks section of another shape stops the install
        File.WriteAllText(s.InDistro, """{"env":{"API_KEY":"x"},"hooks":["not","an","object"]}""");

        Assert.Contains("not a JSON object", Install(true, true, s));
        Assert.Equal([[s.InDistro + ".phonebox.bak"]], _restricted); // the user's file itself was not written
        Assert.False(File.Exists(s.InDistro + ".tmp"));
    }

    [Fact]
    public void AFailedRestrictionOnRemoveKeepsTheFileRecordedAndIsTriedAgain()
    {
        var s = Setup();
        Assert.Null(Install(true, true, s));
        _restricted.Clear();

        _restrictError = "its mode could not be set to 600 (test)";
        Assert.Contains("could not be set to 600", Install(false, true, s));
        Assert.False(ClaudeHook.Installed(s.InDistro)); // the hooks are gone
        Assert.Equal([s.InDistro], WslHookInstalls.Remembered(s.State)); // but the file is still to be made owner-only
        // so the page counts it as installed and offers Remove, also with WSL watching off
        Assert.True(ClaudeHook.AllTargets(null, false, s.Native, s.Wsl.List, s.State).Single(t => t.Path == s.InDistro).Installed);

        // the next Remove has no hooks to take out, and still makes the file owner-only; then it leaves the record
        _restrictError = null;
        _restricted.Clear();
        Assert.Null(Install(false, false, s));
        Assert.Equal([[s.InDistro, s.InDistro + ".phonebox.bak"]], _restricted);
        Assert.Empty(WslHookInstalls.Remembered(s.State));
        Assert.DoesNotContain(ClaudeHook.AllTargets(null, false, s.Native, s.Wsl.List, s.State), t => t.Installed);
    }

    [Fact]
    public void RemoveLeavesADistroFileWithoutPhoneBoxsHooksAsItIs()
    {
        var s = Setup();
        const string mine = "{\n  // my own settings\n  \"model\": \"opus\",\n}\n";
        File.WriteAllText(s.InDistro, mine);
        var written = File.GetLastWriteTimeUtc(s.InDistro);

        Assert.Null(Install(false, true, s));
        Assert.Equal(mine, File.ReadAllText(s.InDistro)); // comments and trailing comma kept
        Assert.Equal(written, File.GetLastWriteTimeUtc(s.InDistro));
        Assert.False(File.Exists(s.InDistro + ".phonebox.bak"));
        Assert.Empty(_restricted);
    }

    [Theory]
    [InlineData(@"\\wsl.localhost\Ubuntu-22.04\home\dev\.claude\settings.json", "Ubuntu-22.04", "/home/dev/.claude/settings.json")]
    [InlineData(@"\\wsl$\Debian\root\.claude\settings.json", "Debian", "/root/.claude/settings.json")]
    public void ADistroPathGivesTheDistroAndTheLinuxPath(string path, string distro, string linux)
    {
        Assert.Equal((distro, linux), WslHookInstalls.DistroPath(path));
    }

    [Fact]
    public void APathOutsideADistroHasNoDistroPath()
    {
        Assert.Null(WslHookInstalls.DistroPath(@"C:\Users\me\.claude\settings.json"));
        Assert.Null(WslHookInstalls.DistroPath(@"\\wsl.localhost\Ubuntu"));
    }

    [Fact]
    public void RemovingFromADistroWithoutTheFileDoesNotCreateIt()
    {
        var s = Setup();
        Assert.Null(Install(true, true, s));
        File.Delete(s.InDistro); // deleted by hand

        Assert.Null(Install(false, true, s));
        Assert.False(File.Exists(s.InDistro));
        Assert.Empty(WslHookInstalls.Remembered(s.State));
    }

    [Fact]
    public void TheDistrosOtherSettingsAreKept()
    {
        var s = Setup();
        File.WriteAllText(s.InDistro, """{"model":"opus","hooks":{"Stop":[{"hooks":[{"type":"command","command":"notify-send done"}]}]}}""");

        Assert.Null(Install(true, true, s));
        Assert.Null(Install(false, true, s));

        var root = JsonNode.Parse(File.ReadAllText(s.InDistro))!;
        Assert.Equal("opus", (string?)root["model"]);
        Assert.Equal(["notify-send done"], Commands(s.InDistro));
        Assert.True(File.Exists(s.InDistro + ".phonebox.bak"));
    }
}
