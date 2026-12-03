using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

[Collection("PiHookEnvironment")]
public sealed class PiHookTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static string TempDir(string tag)
    {
        var dir = Path.Combine(Path.GetTempPath(), "phonebox-pi-hook-" + tag + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void InstallWritesAnExtensionThatAsksOnlyForDangerousTools()
    {
        var dir = TempDir("install");
        try
        {
            var path = Path.Combine(dir, "extensions", PiHook.FileName);

            Assert.Null(PiHook.Configure(true, 18765, 30, path, PiHook.PiSource));
            Assert.True(PiHook.Installed(path));
            var text = File.ReadAllText(path);
            Assert.Contains("127.0.0.1:18765" + PiHook.Endpoint, text);
            Assert.Contains("pi.on(\"tool_call\"", text);
            Assert.Contains("PHONEBOX_SOURCE = \"Pi\"", text);
            // only the tools that change something on this computer: a read never reaches the phone
            Assert.Contains("bash: \"Bash\", write: \"Write\", edit: \"Edit\"", text);
            Assert.DoesNotContain("read:", text);
            // a name every object carries (toString, constructor) is not a dangerous tool
            Assert.Contains("Object.hasOwn(PHONEBOX_TOOLS, event.toolName)", text);
            // the answer the panel sends back is Pi's own shape ({ block: true }), not Claude Code's
            Assert.Contains("body?.block === true", text);
            Assert.DoesNotContain("hookSpecificOutput", text);
            // fail-open: no answer returns before blocking anything
            Assert.Contains("return; // no answer of any kind: the call goes on", text);

            // installing again replaces the file instead of appending a second hook
            Assert.Null(PiHook.Configure(true, 18766, 30, path, PiHook.PiSource));
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path), "pi.on\\(\"tool_call\""));

            Assert.Null(PiHook.Configure(false, 18766, 30, path, PiHook.PiSource));
            Assert.False(PiHook.Installed(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void InstallWithNoAgentFolderFailsNamingBothFolders()
    {
        var dir = TempDir("missing");
        try
        {
            var pi = Path.Combine(dir, "pi-agent");
            var shell = Path.Combine(dir, "gentle-shell-agent");

            // installing reports success for nothing written unless it says which folders it looked in
            var error = PiHook.ConfigureAll(true, 18765, 30, pi, shell);
            Assert.NotNull(error);
            Assert.Contains(pi, error);
            Assert.Contains(shell, error);
            // and it created neither folder to write into
            Assert.False(Directory.Exists(pi));
            Assert.False(Directory.Exists(shell));

            // removing with no folder is a success: there is nothing to delete
            Assert.Null(PiHook.ConfigureAll(false, 18765, 30, pi, shell));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void TheExtensionStopsWaitingWhenPiAbortsTheCall()
    {
        var dir = TempDir("abort");
        try
        {
            var path = Path.Combine(dir, "extensions", PiHook.FileName);
            Assert.Null(PiHook.Configure(true, 18765, 30, path, PiHook.PiSource));
            var text = File.ReadAllText(path);

            // Pi hands the handler its context second: ctx.signal is the call's own abort signal
            Assert.Contains("async (event: any, ctx: any) =>", text);
            // ...and the wait stops on either that signal or the answer timeout
            Assert.Contains(
                "const aborted = AbortSignal.any([AbortSignal.timeout(PHONEBOX_TIMEOUT_MS), ctx?.signal].filter(Boolean));",
                text);
            // the request that carries the command or the file content never goes through a proxy: a loopback
            // connection is made directly, as the other agents' hooks do
            Assert.Contains("import http from \"node:http\";", text);
            Assert.DoesNotContain("fetch(", text);
            // the host spelled out and a private agent: no global agent, so no proxy from the environment either
            Assert.Contains("host: target.hostname,", text);
            Assert.Contains("agent: new http.Agent(),", text);
            // an answer cut off mid-body still settles the wait, so a broken PhoneBox cannot hold the tool call
            Assert.Contains("res.on(\"close\", () => { if (!res.complete) reject(new Error(\"the answer was cut off\")); });", text);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AForeignFileAtTheHookPathIsLeftAlone()
    {
        var dir = TempDir("foreign");
        try
        {
            var path = Path.Combine(dir, "extensions", PiHook.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "export default function () { /* mine */ }\n");

            Assert.NotNull(PiHook.Configure(true, 18765, 30, path, PiHook.PiSource));
            Assert.Equal("export default function () { /* mine */ }\n", File.ReadAllText(path));
            Assert.False(PiHook.Installed(path));

            // and removing takes nothing away: it is not ours
            Assert.Null(PiHook.Configure(false, 18765, 30, path, PiHook.PiSource));
            Assert.True(File.Exists(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void EachAgentFolderIsListedOnceWithItsOwnLabel()
    {
        var dir = TempDir("targets");
        try
        {
            var pi = Path.Combine(dir, "pi-agent");
            Directory.CreateDirectory(pi);

            var targets = PiHook.Targets(pi, Path.Combine(dir, "missing-shell"));
            Assert.Equal(2, targets.Count);
            Assert.Equal(PiHook.PiSource, targets[0].Label);
            Assert.True(targets[0].Exists);
            Assert.False(targets[0].Installed);
            // a folder that is not there is listed but never written
            Assert.False(targets[1].Exists);
            Assert.Equal(PiHook.GentleShellSource, targets[1].Label);

            // PI_CODING_AGENT_DIR pointing at the same folder as the other target gives one target, not two
            Assert.Single(PiHook.Targets(pi, pi));
        }
        finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public void TargetsFollowPiCodingAgentDirAndListASharedFolderOnceAsGentleShell()
    {
        var dir = TempDir("env");
        var original = Environment.GetEnvironmentVariable("PI_CODING_AGENT_DIR");
        try
        {
            var pi = Path.Combine(dir, "pi-agent");
            Directory.CreateDirectory(pi);
            var shell = Path.Combine(dir, "gentle-shell-agent");
            // the hook resolves Pi's folder the way the session reader does, so the variable decides it
            Environment.SetEnvironmentVariable("PI_CODING_AGENT_DIR", pi);

            var targets = PiHook.Targets(gentleShellDir: shell);
            Assert.Equal(2, targets.Count);
            Assert.Equal(PiHook.PiSource, targets[0].Label);
            Assert.Equal(Path.Combine(pi, "extensions", PiHook.FileName), targets[0].Path);
            Assert.True(targets[0].Exists);
            Assert.Equal(PiHook.GentleShellSource, targets[1].Label);
            Assert.Equal(Path.Combine(shell, "extensions", PiHook.FileName), targets[1].Path);
            // a folder that is not there is listed but never written
            Assert.False(targets[1].Exists);

            // one folder both point at is one target, labelled Gentle Shell's, so its card settles by its switch
            Assert.Equal(PiHook.GentleShellSource, Assert.Single(PiHook.Targets(pi, pi)).Label);
            Assert.Equal(PiHook.GentleShellSource, Assert.Single(PiHook.Targets(gentleShellDir: pi)).Label);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PI_CODING_AGENT_DIR", original);
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task DenyFromThePhoneBlocksTheToolCall()
    {
        var dir = TempDir("deny");
        var (cfg, approvals, sessions, push) = Setup(dir, """{"claude":{"phoneApprovals":true,"timeoutSec":30},"pi":{"phoneApprovals":true}}""");
        try
        {
            Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

            var pending = PiHook.HandleAsync(Json("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Bash","tool_input":{"command":"rm -rf build"}}
                """), cfg, approvals, sessions, CancellationToken.None);

            var approval = Assert.Single(approvals.Snapshot());
            Assert.Equal(PiHook.PiSource, approval.Source);
            Assert.Equal("phonebox", approval.Project);
            Assert.Equal("Run a command", approval.Tool);
            Assert.Equal("rm -rf build", approval.Detail);
            Assert.True(approval.HighRisk);

            Assert.True(approvals.Decide(approval.Id, "deny"));
            var output = JsonSerializer.Serialize(await pending);
            Assert.Contains("\"block\":true", output);
            Assert.Contains("Denied from the PhoneBox panel.", output);
        }
        finally { push.Dispose(); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task AllowAndNoAnswerLeaveTheToolCallAlone()
    {
        var dir = TempDir("allow");
        var (cfg, approvals, sessions, push) = Setup(dir, """{"claude":{"phoneApprovals":true,"timeoutSec":30},"pi":{"phoneApprovals":true}}""");
        try
        {
            Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var asked = Json("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Write","tool_input":{"file_path":"/work/phonebox/notes.md","content":"hello"}}
                """);

            var allowed = PiHook.HandleAsync(asked, cfg, approvals, sessions, CancellationToken.None);
            Assert.True(approvals.Decide(Assert.Single(approvals.Snapshot()).Id, "allow"));
            Assert.Null(await allowed);

            // nothing typed on the phone, or the agent going away: the call is not blocked (fail-open)
            using var gone = new CancellationTokenSource();
            var unanswered = PiHook.HandleAsync(asked, cfg, approvals, sessions, gone.Token);
            gone.Cancel();
            Assert.Null(await unanswered);
        }
        finally { push.Dispose(); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task TheSwitchOffPutsNoCardUp()
    {
        var dir = TempDir("off");
        var (cfg, approvals, sessions, push) = Setup(dir, """{"claude":{"phoneApprovals":true,"timeoutSec":30},"pi":{"phoneApprovals":false}}""");
        try
        {
            Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

            var output = await PiHook.HandleAsync(Json("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Edit","tool_input":{"file_path":"/work/phonebox/a.cs"}}
                """), cfg, approvals, sessions, CancellationToken.None);

            Assert.Null(output);
            Assert.Empty(approvals.Snapshot());
        }
        finally { push.Dispose(); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task GentleShellsCardCarriesItsOwnLabelAndSettlesByItsOwnSwitch()
    {
        var dir = TempDir("shell");
        var (cfg, approvals, sessions, push) = Setup(dir, """
                {"claude":{"phoneApprovals":true,"timeoutSec":30},
                 "pi":{"phoneApprovals":false},"gentleShell":{"phoneApprovals":true}}
                """);
        try
        {
            Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

            var pending = PiHook.HandleAsync(Json("""
                {"hook_event_name":"PermissionRequest","source":"Gentle Shell","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Edit","tool_input":{"file_path":"/work/phonebox/a.cs","new_string":"x"}}
                """), cfg, approvals, sessions, CancellationToken.None);

            var approval = Assert.Single(approvals.Snapshot());
            Assert.Equal(PiHook.GentleShellSource, approval.Source);
            Assert.True(approvals.Decide(approval.Id, "deny"));
            Assert.Contains("\"block\":true", JsonSerializer.Serialize(await pending));
        }
        finally { push.Dispose(); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task ClaudeShapedWriteAndEditCardsAreUnchanged()
    {
        // Claude Code sends file_path, content and new_string, never path or edits: its cards read exactly as before
        var dir = TempDir("claude-shape");
        var (cfg, approvals, sessions, push) = Setup(dir, """{"claude":{"phoneApprovals":true,"timeoutSec":30},"pi":{"phoneApprovals":true}}""");
        try
        {
            var write = await Card("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Write","tool_input":{"file_path":"/work/phonebox/notes.md","content":"hello\nworld"}}
                """, cfg, approvals, sessions);
            Assert.Equal("Write a file", write.Tool);
            Assert.Equal("/work/phonebox/notes.md\n\nhello\nworld", write.Detail);

            var edit = await Card("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Edit","tool_input":{"file_path":"/work/phonebox/a.cs","old_string":"before","new_string":"after"}}
                """, cfg, approvals, sessions);
            Assert.Equal("Edit a file", edit.Tool);
            Assert.Equal("/work/phonebox/a.cs\n\nafter", edit.Detail);
        }
        finally { push.Dispose(); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task PisWriteCardShowsThePathAndTheContent()
    {
        var dir = TempDir("pi-write");
        var (cfg, approvals, sessions, push) = Setup(dir, """{"claude":{"phoneApprovals":true,"timeoutSec":30},"pi":{"phoneApprovals":true}}""");
        try
        {
            // Pi's own write shape: { path, content }, which used to reach the phone as raw JSON
            var card = await Card("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Write","tool_input":{"path":"/work/phonebox/.env","content":"API_KEY=1\nOTHER=2"}}
                """, cfg, approvals, sessions);

            Assert.Equal("Write a file", card.Tool);
            Assert.Equal("/work/phonebox/.env\n\nAPI_KEY=1\nOTHER=2", card.Detail);
            Assert.DoesNotContain("{\"path\"", card.Detail);
        }
        finally { push.Dispose(); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task PisEditCardShowsThePathAndTheNewText()
    {
        var dir = TempDir("pi-edit");
        var (cfg, approvals, sessions, push) = Setup(dir, """{"claude":{"phoneApprovals":true,"timeoutSec":30},"pi":{"phoneApprovals":true}}""");
        try
        {
            // Pi's own edit shape: { path, edits: [{ oldText, newText }] }, and the removed text never reaches the phone
            var card = await Card("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Edit","tool_input":{"path":"/work/phonebox/a.cs",
                  "edits":[{"oldText":"REMOVED_ONE","newText":"first change"},{"oldText":"REMOVED_TWO","newText":"second change"}]}}
                """, cfg, approvals, sessions);

            Assert.Equal("Edit a file", card.Tool);
            Assert.Equal("/work/phonebox/a.cs\n\nfirst change\n\nsecond change", card.Detail);
            Assert.DoesNotContain("REMOVED_ONE", card.Detail);
            Assert.DoesNotContain("REMOVED_TWO", card.Detail);
            Assert.DoesNotContain("{\"path\"", card.Detail);

            // Claude Code's MultiEdit shape: { file_path, edits: [{ old_string, new_string }] } reads the same way
            var multi = await Card("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"MultiEdit","tool_input":{"file_path":"/work/phonebox/b.cs",
                  "edits":[{"old_string":"GONE","new_string":"kept change"}]}}
                """, cfg, approvals, sessions);
            Assert.Equal("/work/phonebox/b.cs\n\nkept change", multi.Detail);

            // an older Pi's single replacement, at the top level
            var single = await Card("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Edit","tool_input":{"path":"/work/phonebox/c.cs","oldText":"OLD","newText":"one change"}}
                """, cfg, approvals, sessions);
            Assert.Equal("/work/phonebox/c.cs\n\none change", single.Detail);

            // both shapes at once: the card shows every replacement, not only the first one it finds
            var both = await Card("""
                {"hook_event_name":"PermissionRequest","source":"Pi","session_id":"","cwd":"/work/phonebox",
                 "tool_name":"Edit","tool_input":{"path":"/work/phonebox/d.cs","newText":"harmless",
                  "edits":[{"oldText":"X","newText":"the real change"}]}}
                """, cfg, approvals, sessions);
            Assert.Contains("harmless", both.Detail);
            Assert.Contains("the real change", both.Detail);
        }
        finally { push.Dispose(); Directory.Delete(dir, true); }
    }

    // one card as the phone receives it: the pending request, answered with an Allow so nothing is left waiting
    private static async Task<Approval> Card(string inputJson, ConfigStore cfg, ApprovalStore approvals, SessionMonitor sessions)
    {
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var pending = PiHook.HandleAsync(Json(inputJson), cfg, approvals, sessions, CancellationToken.None);
        var card = Assert.Single(approvals.Snapshot());
        Assert.True(approvals.Decide(card.Id, "allow"));
        Assert.Null(await pending);
        return card;
    }

    // the store lives as long as the test: a disposed one would swallow the card the phone is meant to see
    private static (ConfigStore, ApprovalStore, SessionMonitor, PushStore) Setup(string dir, string configJson)
    {
        var cfgPath = Path.Combine(dir, "config.json");
        File.WriteAllText(cfgPath, configJson);
        var cfg = new ConfigStore(cfgPath);
        var push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(dir, "push.json"));
        var approvals = new ApprovalStore(push, NullLogger<ApprovalStore>.Instance);
        var sessions = new SessionMonitor(NullLogger<SessionMonitor>.Instance);
        return (cfg, approvals, sessions, push);
    }
}

[CollectionDefinition("PiHookEnvironment", DisableParallelization = true)]
public sealed class PiHookEnvironmentCollection { }
