using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <param name="Status">busy | waiting | shell | idle</param>
/// <param name="Title">The chat's title: carried only while the user shares session titles — Claude Code's own setting, "Show OpenCode session titles" for OpenCode, or "Show Antigravity chat titles on the phone" for Antigravity.</param>
/// <param name="Heartbeat">The timestamp the tool's own freshness is judged on (WorkBuddy's lastHeartbeat).
/// Distinct from <see cref="AgentSession.Since"/>: a status-change time is not a heartbeat. Null for
/// tools that report no heartbeat, so a stale badge keyed on this never fires for them.</param>
/// <param name="Recent">Whether the tool's own feed (WorkBuddy's heartbeat) is fresh, judged on this
/// computer's clock — not the phone's. Null for tools that report no feed freshness.</param>
/// <param name="CodexCompletedAt">When Codex last completed a turn successfully, even if another turn
/// is already running. Zero before the first completion and null for other tools.</param>
public sealed record AgentSession(string Id, string Tool, string Name, string Project, string Status,
    string? WaitingFor, long Since, long StartedAt, int? Pid = null,
    string? Model = null, string? Effort = null, long? TotalTokens = null, long? InputTokens = null,
    long? OutputTokens = null, long? CachedInputTokens = null, long? ReasoningTokens = null,
    long? LastInputTokens = null, long? ContextWindow = null, long? TurnStartedAt = null,
    string? Outcome = null, string? LastTool = null, string? Title = null,
    long? Heartbeat = null, bool? Recent = null, long? CodexCompletedAt = null);

/// <summary>
/// Watches running AI coding sessions (local and read-only):
///  - Claude Code: ~/.claude/sessions/{pid}.json (status files written by Claude Code itself)
///  - Codex: the latest events in recent rollout files under ~/.codex/sessions
///  - Grok: recent session metadata under ~/.grok/sessions (or GROK_HOME)
///  - Cursor (opt-in): recent agent transcripts under ~/.cursor/projects/*/agent-transcripts
///  - Antigravity (opt-in): recent user transcripts under ~/.gemini/antigravity/brain and ~/.gemini/antigravity-cli/brain
///  - OpenCode: recent sessions from the local HTTP API of its background service (native and in WSL)
///  - Pi (opt-in): recent sessions from the JSONL files under ~/.pi/agent/sessions
///  - Gentle Shell (opt-in): recent sessions from the JSONL files under ~/.gentle-shell/agent/sessions (Gentle Shell
///    is Pi with its own agent folder, so it is read by the same reader and shown as its own tool)
///  - Vibe (opt-in): recent sessions from Mistral Vibe's unified session store ($VIBE_HOME/logs/session/unified/ or ~/.vibe/logs/session/unified/)
/// </summary>
public sealed partial class SessionMonitor(ILogger<SessionMonitor> log, ConfigStore? config = null) : BackgroundService
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private readonly ConcurrentDictionary<string, (DateTime LastWrite, long Length, string Cwd, bool AutoReview)> _codexMetadata = new();
    private readonly ConcurrentDictionary<string, (DateTime LastWrite, long Length, CodexDetails Details)> _codexDetails = new();
    // the rows and the extra Claude Code folder each was read from (session id -> folder), published together so a
    // conversation is read from the folder that produced its row
    private sealed record Published(IReadOnlyList<AgentSession> Sessions, IReadOnlyDictionary<string, string> ExtraDirs);
    private volatile Published _pub = new([], new Dictionary<string, string>());
    private string? _discoveryRoot;
    private long _nextDiscovery;
    private string[] _candidateFiles = [];
    // per projects root: the Windows one and, with WSL watching on, each running distro's
    private readonly ConcurrentDictionary<string, (long Next, string[] Files)> _cursorDiscovery = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (DateTime LastWrite, long Length, string? Role)> _cursorRoles = new();
    private Dictionary<string, string>? _cursorProjectNames;
    private long _nextCursorProjectMap;

    /// <summary>
    /// The sessions, for everything that sends them anywhere (the live stream, /api/work, the rules). This is the one
    /// place they leave this class, so the title settings are applied here: Claude Code's chats carry a title only
    /// while Settings › Claude Code › "Show session titles on the phone" is on, OpenCode's only while
    /// Settings › General › "Show OpenCode session titles" is on, Antigravity's only while
    /// Settings › General › "Show Antigravity chat titles on the phone" is on, and Pi's only while
    /// Settings › General › "Show Pi session titles" is on. An OpenCode row whose sharing was just turned off
    /// also loses the title from its Name — the reader puts the short session id there when titles are off, and the
    /// next monitor refresh (about two seconds) does the same; until then this keeps the title off the phone.
    /// </summary>
    public IReadOnlyList<AgentSession> Snapshot() => Shown(_pub.Sessions);

    /// <summary>The sessions (as <see cref="Snapshot"/>) and the extra Claude Code config folder <paramref name="sessionId"/>
    /// runs from (null for ~/.claude and WSL), both from one published read.</summary>
    public (IReadOnlyList<AgentSession> Sessions, string? ClaudeDir) ConversationSource(string sessionId)
    {
        var p = _pub;
        return (Shown(p.Sessions), p.ExtraDirs.GetValueOrDefault(sessionId));
    }

    private IReadOnlyList<AgentSession> Shown(IReadOnlyList<AgentSession> all)
    {
        if (all.Any(s => s.Tool == "workbuddy") && config?.Get().WorkBuddy.Sessions != true)
            all = all.Where(s => s.Tool != "workbuddy").ToList();
        if (!all.Any(s => s.Title is not null)) return all;
        var claude = ShareTitles;
        var opencode = config?.Get().OpenCode.ShareSessionTitles ?? false;
        var antigravity = config?.Get().Antigravity.ShareSessionTitles ?? false;
        var pi = config?.Get().Pi.ShareSessionTitles ?? false;
        var gentleShell = config?.Get().GentleShell.ShareSessionTitles ?? false;
        var vibe = config?.Get().Vibe.ShareSessionTitles ?? false;
        if (claude && opencode && antigravity && pi && gentleShell && vibe) return all;
        return all.Select(s => s.Tool switch
        {
            "claude" when !claude => s with { Title = null },
            "opencode" when !opencode => s with { Title = null, Name = OpenCodeSessions.ShortId(s.Id["opencode:".Length..]) },
            "antigravity" when !antigravity => s with { Title = null },
            "pi" when !pi => s with { Title = null },
            "gentle-shell" when !gentleShell => s with { Title = null },
            "vibe" when !vibe => s with { Title = null },
            _ => s,
        }).ToList();
    }

    private bool ShareTitles => config?.Get().Claude.ShareSessionTitles ?? false;

    /// <summary>For tests: what the monitor has read, without running its loop.</summary>
    internal IReadOnlyList<AgentSession> Sessions { set => _pub = _pub with { Sessions = value }; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var list = new List<AgentSession>();
            try { list.AddRange(ReadClaude(titles: ShareTitles)); } catch (Exception ex) { log.LogDebug("claude sessions: {Msg}", ex.Message); }
            var (extraRows, extraDirs) = ReadExtraClaude(config?.Get().Claude.ExtraCredentialDirs ?? [], taken: list.Select(s => s.Id).ToList());
            list.AddRange(extraRows);
            try { list.AddRange(ReadCodex()); } catch (Exception ex) { log.LogDebug("codex sessions: {Msg}", ex.Message); }
            try { list.AddRange(ReadGrok()); } catch (Exception ex) { log.LogDebug("grok sessions: {Msg}", ex.Message); }
            if (config?.Get().WorkBuddy.Sessions == true)
            {
                try { list.AddRange(ReadWorkBuddy()); }
                catch (Exception ex) { log.LogDebug("workbuddy sessions: {Kind}", ex.GetType().Name); }
            }
            // OpenCode sessions are off until Settings › General › "Show OpenCode sessions" is enabled; while off,
            // the service is not read at all — not even the every-2-seconds GET.
            if (config?.Get().OpenCode.Sessions == true)
            {
                try
                {
                    var opencode = config!.Get().OpenCode;
                    list.AddRange(await OpenCodeSessions.ReadAsync(log, ct, wslEnabled: opencode.WatchWsl, titles: opencode.ShareSessionTitles));
                }
                catch (Exception ex) { log.LogDebug("opencode sessions: {Msg}", ex.Message); }
            }
            // Cursor sessions are off until Settings › General › Cursor sessions is enabled.
            if (config?.Get().Cursor.Sessions == true)
            {
                try { list.AddRange(ReadCursor()); } catch (Exception ex) { log.LogDebug("cursor sessions: {Msg}", ex.Message); }
            }
            // Pi and Gentle Shell sessions are each off until their switch in Settings › General is enabled. They share
            // one session format and one reader; only the agent folder and the tool id differ, so a machine with both
            // shows two entries.
            var piSources = PiSources(config?.Get().Pi, config?.Get().GentleShell);
            var piTitles = config?.Get().Pi.ShareSessionTitles == true;
            var shellTitles = config?.Get().GentleShell.ShareSessionTitles == true;
            foreach (var source in piSources)
            {
                try { list.AddRange(ReadPi(source.SessionsRoot, titles: source.Tool == PiTool ? piTitles : shellTitles, tool: source.Tool)); }
                catch (Exception ex) { log.LogDebug("{Tool} sessions: {Msg}", source.Tool, ex.Message); }
            }
            // A switch that is now off forgets its own folder, so the privacy page's "turning the setting off forgets
            // what was read" holds for each agent while the other keeps running.
            TrimPiCache(piSources.Select(source => source.SessionsRoot));
            // Antigravity sessions are off until Settings › General › Antigravity sessions is enabled.
            if (config?.Get().Antigravity.Sessions == true)
            {
                try { list.AddRange(ReadAntigravity(titles: config!.Get().Antigravity.ShareSessionTitles)); }
                catch (Exception ex) { log.LogDebug("antigravity sessions: {Msg}", ex.Message); }
            }
            else
            {
                ClearAntigravityCache();
            }
            // Vibe sessions are off until Settings › General › Vibe sessions is enabled.
            if (config?.Get().Vibe.Sessions == true)
            {
                try { list.AddRange(ReadVibe(titles: config!.Get().Vibe.ShareSessionTitles)); }
                catch (Exception ex) { log.LogDebug("vibe sessions: {Msg}", ex.Message); }
                TrimVibeCache([VibeSessionRoot()]);
            }
            else
            {
                ClearVibeCache();
            }
            // Claude Code and Cursor inside WSL (Windows only; each off until its "Also watch … in WSL" is on)
            var cfg = config?.Get();
            try { list.AddRange(ReadWsl(cfg?.Claude.WatchWsl == true, cfg?.Cursor.Sessions == true && cfg.Cursor.WatchWsl)); }
            catch (Exception ex) { log.LogDebug("wsl sessions: {Msg}", ex.Message); }
            _pub = new(list, extraDirs);
            ClaudeTranscript.Trim(list.Where(s => s.Tool == "claude").Select(s => s.Id["claude:".Length..]), config?.Get().Claude.ShareConversation ?? false);
            await Task.Delay(2000, ct);
        }
    }

    // WSL is read less often than the native folders: a share read is a round trip into the VM, and each round
    // starts with a `wsl.exe --list --running` query.
    private const int WslRefreshMs = 5000;
    private IReadOnlyList<AgentSession> _wslSessions = [];
    private long _nextWsl;
    private (bool Claude, bool Cursor) _wslSources;
    // the distro and home each WSL Claude Code session was read from, for its conversation (session id -> where)
    private volatile IReadOnlyDictionary<string, (string Distro, string Home)> _wslHomes = new Dictionary<string, (string, string)>();

    /// <summary>The distro and home a Claude Code session's files are under when it runs inside WSL (null for a native
    /// one), so its conversation is read from the distro.</summary>
    public (string Distro, string Home)? WslOf(string sessionId) => _wslHomes.TryGetValue(sessionId, out var where) ? where : null;

    /// <summary>The home to read a session's conversation from: null for a native session, and for a WSL session only
    /// while its distro still runs (asked right before the read, so a distro that stopped since is not started by it).</summary>
    /// <param name="usable">False for a WSL session whose distro has stopped: nothing may be read for it.</param>
    /// <summary>Claude Code sessions of the extra config folders (Settings › Claude Code › other accounts). An id in
    /// <paramref name="taken"/> (already read from ~/.claude) is left out, so its row and its conversation come from one folder. Also returns the folder each row was read from (session id -> folder).</summary>
    internal (List<AgentSession> Rows, Dictionary<string, string> Dirs) ReadExtraClaude(IReadOnlyList<ClaudeCredentialDir> extra, Func<int, bool>? isAlive = null, IEnumerable<string>? taken = null)
    {
        var list = new List<AgentSession>();
        var dirs = new Dictionary<string, string>();
        var seen = new HashSet<string>(taken ?? []);
        foreach (var d in extra)
        {
            var dir = d.FullPath();
            try
            {
                foreach (var s in ReadClaude(isAlive: isAlive, titles: ShareTitles, configDir: dir))
                {
                    // one source per id: a folder listed twice, or a session copied from another account, shows once
                    if (!seen.Add(s.Id)) continue;
                    list.Add(s);
                    dirs[s.Id] = dir;
                }
            }
            catch (Exception ex) { log.LogDebug("claude sessions ({Label}): {Msg}", d.Label, ex.Message); }
        }
        return (list, dirs);
    }

    public string? ConversationHome(string sessionId, out bool usable, Func<string, bool>? isRunning = null)
    {
        usable = true;
        if (WslOf(sessionId) is not { } where) return null;
        usable = (isRunning ?? WslHomes.IsRunning)(where.Distro);
        return usable ? where.Home : null;
    }

    /// <summary>
    /// Claude Code sessions and Cursor chats of the running WSL distros' default users, refreshed every
    /// <see cref="WslRefreshMs"/>. The running-distro query comes right before the reads under its shares, so a
    /// distro that has stopped is not on the list and is not started by a read.
    /// </summary>
    /// <param name="running">The running distros; tests give their own, production asks wsl.exe.</param>
    internal IReadOnlyList<AgentSession> ReadWsl(bool claude, bool cursor, Func<IReadOnlyList<WslHomes.Entry>>? running = null)
    {
        if (!claude && !cursor) { _wslSessions = []; _wslHomes = new Dictionary<string, (string, string)>(); _nextWsl = 0; _wslSources = default; return []; }
        // a source turned on or off: the rows read with the other setting must not be shown until the next refresh
        if ((claude, cursor) != _wslSources) { _nextWsl = 0; _wslSources = (claude, cursor); }
        if (Environment.TickCount64 < _nextWsl) return _wslSessions;
        _nextWsl = Environment.TickCount64 + WslRefreshMs;
        var list = new List<AgentSession>();
        var homes = new Dictionary<string, (string Distro, string Home)>();
        foreach (var wsl in (running ?? (() => WslHomes.Running()))())
        {
            if (claude)
            {
                try
                {
                    foreach (var s in ReadClaude(wsl.Home, titles: ShareTitles, linuxAlive: (pid, start) => WslHomes.Alive(wsl.Root, pid, start)))
                    {
                        list.Add(s);
                        homes[s.Id] = (wsl.Distro, wsl.Home);
                    }
                }
                catch (Exception ex) { log.LogDebug("claude sessions in {Distro}: {Msg}", wsl.Distro, ex.Message); }
            }
            if (cursor)
            {
                try { list.AddRange(ReadCursor(Path.Combine(wsl.Home, ".cursor", "projects"))); }
                catch (Exception ex) { log.LogDebug("cursor sessions in {Distro}: {Msg}", wsl.Distro, ex.Message); }
            }
        }
        _wslHomes = homes;
        return _wslSessions = list;
    }

    /// <summary>
    /// Reads WorkBuddy's live chats, from its status files and, when none of those answer for a chat, from the
    /// transcript the chat keeps writing. Neither a database nor the chat's own text is opened.
    /// The status files (as of WorkBuddy 2.176) carry: pid, lastHeartbeat, sessionId, cwd,
    /// startedAt, kind, processIdentity, updatedAt — and nothing about what the chat
    /// is doing: no waitingFor, no outcome, no approval flag (checked against real
    /// files). So a file whose heartbeat is under 90 s old reads busy; one over 90 s
    /// whose process still runs reads "unknown" — fail-loud, a lost feed never shows
    /// as a healthy one. A dead process's file is dropped, as before. When a future
    /// WorkBuddy writes a "status" (or "outcome") string there, a known state
    /// (working/completed/stopped/failed) is used as it is and any other word is
    /// judged by the heartbeat — nothing is taken at its word.
    /// </summary>
    internal static IEnumerable<AgentSession> ReadWorkBuddy(string? homeDir = null, Func<int, bool>? isAlive = null, long? nowMs = null)
    {
        var home = homeDir ?? Home;
        var now = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var alive = isAlive ?? Alive;
        // Both sources answer for the same chat — the status file's sessionId is the transcript's own name — so
        // a machine that has both (a CLI run on 5.11, the app on 5.12) gets one row and not two. The status file
        // is read first and wins: it carries a pid this computer can check, which the transcript cannot.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var session in ReadWorkBuddyStatusFiles(home, alive, now))
        {
            seen.Add(session.Id[WorkFeed.WorkBuddySessionPrefix.Length..]);
            yield return session;
        }
        foreach (var session in ReadWorkBuddyTranscripts(home, now, seen))
            yield return session;
    }

    /// <summary>
    /// WorkBuddy 5.12 starts its daemon inside the Electron main process
    /// (<c>app.asar/main/daemon-app-server-entry.js --stdio</c>) rather than spawning the CLI sidecar, and the
    /// registry in <c>~/.workbuddy/sessions</c> is written by the CLI alone: on this machine that folder's newest
    /// file was a day older than the chats being answered, and the phone saw no WorkBuddy row at all while
    /// <c>~/.workbuddy/tasks</c> had been written a minute before. The transcript is the source that does keep
    /// moving, and its file name is the session id the task list and the change record are already filed under,
    /// so a row found there gets its steps and its change summary with nothing else changed.
    /// A folder that exists but cannot be listed (a locked or inaccessible directory) is an
    /// empty answer, not a failure: the transcript fallback below must keep running, and an
    /// exception out of here would be swallowed by the caller's catch and cost the chats their rows.
    /// </summary>
    private static IEnumerable<AgentSession> ReadWorkBuddyStatusFiles(string home, Func<int, bool> alive, long now)
    {
        var folder = Path.Combine(home, ".workbuddy", "sessions");
        if (!Directory.Exists(folder)) yield break;
        string[] files;
        try { files = Directory.EnumerateFiles(folder, "*.json").ToArray(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the status directory cannot be listed: the status source answers nothing and
            // lets the transcript fallback answer for the chats instead
            yield break;
        }
        foreach (var file in files)
        {
            AgentSession? session = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                if (!root.TryGetProperty("pid", out var id) || !id.TryGetInt32(out var pid) || pid <= 0)
                    continue;
                if (Str(root, "kind") == "prewarm") continue;
                var sessionId = Str(root, "sessionId");
                var cwd = Str(root, "cwd") ?? "";
                var project = WorkBuddyNames.For(cwd, home) ?? Path.GetFileName(cwd.TrimEnd('\\', '/'));
                var started = Long(root, "startedAt") ?? 0;
                var heartbeat = Long(root, "lastHeartbeat") ?? Long(root, "updatedAt") ?? started;
                var recent = heartbeat > 0 && now >= heartbeat && now - heartbeat < 90_000;
                // No live file today carries a status/outcome field (checked against real
                // files, WorkBuddy 2.176): when a future version writes one there, a known
                // state (working/completed/stopped/failed) becomes the row's state as it
                // is — "working" means a turn still runs, and any word outside the known
                // set is judged by the heartbeat's freshness, never taken at its word.
                // Nothing is invented while no field is there: a heartbeat over 90 s with
                // no outcome reads "unknown".
                var outcome = Str(root, "status") ?? Str(root, "outcome");
                // a future version may name states we have never seen ("waiting"…): a word
                // outside the known set says nothing on its own, so it is judged by the
                // heartbeat's freshness instead of being taken at its word
                outcome = outcome switch
                {
                    "completed" or "stopped" or "failed" => outcome,
                    _ => null,
                };
                var status = outcome ?? (recent ? "busy" : "unknown");
                if (!alive(pid)) continue; // a dead process's file is dropped, as before
                session = new AgentSession(
                    Id: "workbuddy:" + (string.IsNullOrWhiteSpace(sessionId) ? pid.ToString() : sessionId),
                    Tool: "workbuddy", Name: project, Project: project, Status: status,
                    WaitingFor: null, Since: Long(root, "updatedAt") ?? heartbeat, StartedAt: started, Pid: pid,
                    Model: Str(root, "model"), Outcome: outcome,
                    // the heartbeat the row's own freshness is judged on, not the status-change time
                    Heartbeat: heartbeat,
                    // the feed's freshness as this computer judges it, so the phone never compares
                    // its own clock against the computer's timestamps
                    Recent: recent);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            { /* The status file can be replaced between poll ticks. */ }
            if (session is not null) yield return session;
        }
    }

    // A chat that keeps writing a transcript is a chat someone is in: three hours is far longer than a turn and far
    // shorter than the history ~/.workbuddy/projects holds (this machine had 340 workspace folders). The same window
    // Cursor's and Pi's readers use.
    private static readonly TimeSpan WorkBuddyTranscriptWindow = TimeSpan.FromHours(3);
    // A turn's last record is what says whether the chat is still working, and that is the end of the file: read a
    // tail, not the file. WorkBuddy writes one record per line and a long turn's line can be a whole tool result, so
    // the tail is generous — and the scan stops as soon as it finds a record it understands. The largest single
    // record measured in real transcripts was 1.32 MB, so the growth sequence stops at the tail cap below.
    private const int WorkBuddyTranscriptTailBytes = 64 * 1024;
    // How much of a transcript's end is ever decoded to find its last whole record: the read starts
    // at 64 KiB and grows by fours (64 KiB → 256 KiB → 1 MiB → 8 MiB) while its window holds no
    // complete record. This cap is the tail read's own: a record that outruns it is not chased
    // further — it is some blob, and the chat is named by its workspace folder instead of its cwd.
    // 8 MB covers the largest record measured with room, and a read this size on the two-second
    // frame stays a bounded cost even when it repeats. The file's own size is never a gate:
    // a transcript is one chat's whole history and grows without bound, and a resumed chat
    // whose history passed any fixed cap would be dropped though only this window is decoded.
    internal const long MaxWorkBuddyTailBytes = 8L * 1024 * 1024;
    // Walking every workspace folder costs about 40 ms on a machine with 340 of them (measured), and WorkFeed.Build
    // runs every two seconds: the walk is done once and its answer reused, the way Cursor's and Pi's discovery already
    // are. A chat started in the meantime shows up within the half minute, which is what those two readers accept too.
    private const int WorkBuddyDiscoveryMs = 30_000;
    // keyed by the projects root: two homes in one process (a test, or a WSL home) never share a listing
    private static readonly ConcurrentDictionary<string, (long Next, string[] Files)> WorkBuddyDiscovery = new(StringComparer.Ordinal);
    // A quiet transcript answers the same tail every frame it is asked about, so the tail's product — the cwd and
    // whether the last record outran the budget — is cached by the file's own stamp (its length and write time, both
    // in hand from the stat the row build already does): a quiet chat costs a stat a frame instead of a read, decode
    // and parse. Only the answer is cached, never the record itself, and a row's busy/idle are still judged on the
    // file's write time every frame. 512 is far more chats than one machine keeps inside the three-hour window; past
    // that the cache is cleared whole, which re-parses at most the fresh chats once — cheaper than evicting entries.
    private static readonly ConcurrentDictionary<string, ((long Length, long Ticks) Stamp, string? Cwd, bool Oversized)> WorkBuddyTailCache = new(StringComparer.Ordinal);
    private const int MaxWorkBuddyTailCacheEntries = 512;

    /// <summary>
    /// The chats WorkBuddy is in, read from the transcripts under <c>~/.workbuddy/projects/&lt;workspace&gt;/&lt;sessionId&gt;.jsonl</c>.
    /// A row is built only for a chat whose transcript moved inside <see cref="WorkBuddyTranscriptWindow"/>, and only
    /// when no status file already answered for it (<paramref name="skip"/> holds those session ids).
    /// <para>
    /// The id the row is given is the transcript's own file name, which is the session id WorkBuddy files the chat's
    /// task list and change record under — so <see cref="Progress"/> and <see cref="Changes"/> pick both up with no
    /// second lookup. The cwd comes from a record in the window decoded at the transcript's end (every record
    /// carries it) and is used only to name the chat: the folders themselves already say which workspace it belongs
    /// to, and a chat whose last record outruns the tail cap is still named by its workspace folder.
    /// </para>
    /// A transcript says nothing about the process, so the row carries no <see cref="AgentSession.Pid"/>: a chat whose
    /// transcript still sits inside the window reads busy, and a quiet one stays busy too — silence is
    /// not a finish (the panel reads busy → idle as a finished turn, and a long tool call also stops
    /// the writes for a while), and no record here says a turn ended. Nothing in the file is sent
    /// except what a row already carries.
    /// </summary>
    private static IEnumerable<AgentSession> ReadWorkBuddyTranscripts(string home, long now, HashSet<string> skip)
    {
        var root = Path.Combine(home, ".workbuddy", "projects");
        if (!Directory.Exists(root)) yield break;
        // nowMs is injected by the tests and is the clock the rows are judged on, so the cutoff on the file times is
        // derived from it too: two clocks in one predicate would judge the same file twice and differently
        var windowMs = (long)WorkBuddyTranscriptWindow.TotalMilliseconds;
        var cutoff = DateTimeOffset.FromUnixTimeMilliseconds(now - windowMs).UtcDateTime;

        foreach (var path in DiscoverWorkBuddyTranscripts(root, cutoff))
        {
            AgentSession? session = null;
            try
            {
                var file = new FileInfo(path);
                var id = Path.GetFileNameWithoutExtension(file.Name);
                // the id becomes the key the phone already holds this chat under and a path segment under tasks/:
                // an id this agent would refuse there is refused here too, rather than shown as a chat with no steps
                if (!WorkBuddyIds.Usable(id) || skip.Contains(id)) continue;
                // a path from the cached listing can be gone between the listing and the read
                if (!file.Exists) continue;
                var written = new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeMilliseconds();
                if (now - written >= windowMs || written > now) continue;

                // A quiet transcript answers the same tail until it is written to again, so the stamp
                // decides whether the file is read at all this frame; only the answer is cached (see
                // WorkBuddyTailCache), and busy/idle below are still judged on this frame's write time.
                var stamp = (file.Length, file.LastWriteTimeUtc.Ticks);
                string? cwd;
                var oversized = false;
                if (WorkBuddyTailCache.TryGetValue(file.FullName, out var cached) && cached.Stamp == stamp)
                {
                    cwd = cached.Cwd;
                    oversized = cached.Oversized;
                }
                else
                {
                    // the tail is read only for the name, and a false answer with the tail cap not
                    // exceeded is a file with no record in it at all — that chat is skipped as
                    // before; a record that outran the cap still makes a row, named by the
                    // workspace folder, so only the first kind of false is dropped here.
                    // The reader owns its document and disposes it before returning: the caller
                    // never sees it, so no return path can leak one.
                    if (!ReadWorkBuddyTranscriptTail(file.FullName, file.Length, out cwd, out oversized)) continue;
                    WorkBuddyTailCache[file.FullName] = (stamp, cwd, oversized);
                    if (WorkBuddyTailCache.Count > MaxWorkBuddyTailCacheEntries) WorkBuddyTailCache.Clear();
                }
                // A record that outran the tail cap is never decoded, so there is no cwd for it: the
                // row is named by the workspace folder instead — the chat is not lost over its name
                var project = oversized
                    ? WorkBuddyTranscriptProject(file, null)
                    : WorkBuddyNames.For(cwd, home) ?? WorkBuddyTranscriptProject(file, cwd);
                if (string.IsNullOrWhiteSpace(project)) continue;
                // A transcript that wrote anything in the last 90 s is a chat mid-answer: the records it appends are
                // the turn's own (a tool call, a tool result, a thought). But quiet is not the end
                // of the turn: a long tool call also stops the writes for a while, and the panel
                // rings its finish chime on busy → idle. No record here says a turn ended, so the
                // row stays busy until the transcript itself ages out of the window — the one
                // state silence can honestly keep.
                session = new AgentSession(
                    Id: WorkFeed.WorkBuddySessionPrefix + id,
                    Tool: "workbuddy", Name: project, Project: project,
                    Status: "busy",
                    // StartedAt is 0: the transcript holds no turn or session start, and the last
                    // write is not one — the phone hides an unknown start instead of showing the
                    // last write as one. Since and Heartbeat stay the last write, the only time
                    // the file speaks of.
                    WaitingFor: null, Since: written, StartedAt: 0,
                    // no pid: this reader never saw the process, and a made-up one would be checked against a
                    // stranger's process (see ProcessMonitor, which names a process by the rows' pids).
                    // The row also carries no Recent flag: the status files' flag means "the feed
                    // stopped", and a transcript row's own write time is what the phone judges —
                    // a quiet transcript must not paint the STALE badge of a dead feed.
                    Heartbeat: written, Recent: null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            { /* the file can be appended to between the listing and the read */ }
            if (session is not null) yield return session;
        }
    }

    /// <summary>
    /// The transcript files that could belong to a live chat: every workspace folder one level deep, each
    /// folder's own *.jsonl files, kept only when the file was written inside <paramref name="cutoff"/>. No
    /// folder is sorted or capped away: a folder's own write time says nothing about the chats inside it
    /// (writing a record updates the file, not the folder — this machine had a folder 73 h old holding a
    /// transcript written an hour ago), so an old folder can hold the live chat and a cap ordered by folder
    /// time would hide it for good. The walk is cached for <see cref="WorkBuddyDiscoveryMs"/> — see the
    /// constant — because walking all of a machine's 340 workspace folders and 489 transcripts costs about
    /// 40-50 ms (measured), and this runs on a two-second frame. Each file's own freshness is judged
    /// again on the read, so a listed path answers for itself rather than for the listing.
    /// </summary>
    private static string[] DiscoverWorkBuddyTranscripts(string root, DateTime cutoff)
    {
        if (WorkBuddyDiscovery.TryGetValue(root, out var known) && Environment.TickCount64 < known.Next)
            return known.Files;
        var files = new List<string>();
        DirectoryInfo[] folders;
        try { folders = new DirectoryInfo(root).GetDirectories(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // an unlistable projects folder is not "no chats": nothing is cached, so the next frame asks again
            return [];
        }
        foreach (var folder in folders)
        {
            try
            {
                // every folder is listed and the files themselves decide which are fresh enough to open
                foreach (var file in folder.GetFiles("*.jsonl"))
                    if (file.LastWriteTimeUtc > cutoff) files.Add(file.FullName);
            }
            // one unreadable folder must not cost the other folders' chats their row
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        var listed = files.ToArray();
        WorkBuddyDiscovery[root] = (Environment.TickCount64 + WorkBuddyDiscoveryMs, listed);
        return listed;
    }

    /// <summary>Forgets the cached transcript listing and the cached transcript tails, so a test that writes a
    /// transcript after a read sees it at once. The half minute it otherwise waits is what a real run accepts.</summary>
    internal static void ForgetWorkBuddyDiscovery()
    {
        WorkBuddyDiscovery.Clear();
        WorkBuddyTailCache.Clear();
    }

    /// <summary>
    /// Whether the transcript's end carries a whole record, plus the cwd that window holds. Read
    /// from the end of the file in <see cref="WorkBuddyTranscriptTailBytes"/> blocks until a
    /// record parses, so a transcript of a long chat costs one read of its tail rather than a walk through
    /// everything ever said in it — and the window may hold several records, of which only the fields a row
    /// needs are kept. A half-written last line is skipped rather than guessed at — it is the append that is
    /// happening right now, and the record before it is the one that describes the turn as it stands.
    /// Every document parsed here is disposed here, on every return path: nothing survives the call.
    /// </summary>
    /// <param name="cwd">The first usable cwd in the window — the most recent record that carries
    /// one — or null when the window carries none.</param>
    /// <param name="exceeded">True when the last complete record is larger than <see cref="MaxWorkBuddyTailBytes"/>,
    /// so its content is never decoded: the caller names the chat by its workspace folder instead, and the chat is
    /// not lost.</param>
    /// <returns>True when a whole record was found (whether or not it was decoded); false when the
    /// file held none, or the file could not be read.</returns>
    private static bool ReadWorkBuddyTranscriptTail(string path, long length, out string? cwd, out bool exceeded)
    {
        cwd = null;
        exceeded = false;
        var found = false;
        var take = (int)Math.Min(length, WorkBuddyTranscriptTailBytes);
        while (true)
        {
            byte[] bytes;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                stream.Seek(length - take, SeekOrigin.Begin);
                bytes = new byte[take];
                var read = 0;
                while (read < take)
                {
                    var n = stream.Read(bytes, read, take - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read < take) Array.Resize(ref bytes, read);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }

            var text = Encoding.UTF8.GetString(bytes);
            var lines = text.Split('\n');
            // the first line of a tail taken from the middle of the file is a fragment: never parse it
            var start = take < length ? 1 : 0;
            for (var i = lines.Length - 1; i >= start; i--)
            {
                var line = lines[i].Trim();
                if (line.Length == 0) continue;
                JsonDocument? doc = null;
                try { doc = JsonDocument.Parse(line); }
                catch (JsonException) { continue; }
                try
                {
                    var recordCwd = Str(doc.RootElement, "cwd");
                    if (!string.IsNullOrWhiteSpace(recordCwd)) cwd ??= recordCwd;
                    // a record with a type is a whole record of the transcript; anything else is a shape this
                    // does not know and is walked past like a fragment. It is recognised, not returned on:
                    // a record without a cwd (WorkBuddy writes some without) must not cost the window the
                    // earlier records that do carry one — the walk keeps going, bounded by the window,
                    // until a cwd is in hand or the window is spent.
                    if (Str(doc.RootElement, "type") is { Length: > 0 }) found = true;
                    if (found && cwd is not null) return true;
                }
                finally { doc.Dispose(); }
            }
            // the window held a whole record: whether or not it also held a cwd (records
            // without one happen), the read stops here — the window is all this row looks at
            if (found) return true;
            // the whole file held no record: nothing more to read, and the rows above are dropped as before
            if (take >= length) return false;
            // a record bigger than the tail cap is some blob, not a turn's line: stop before it is
            // decoded whole and let the caller fall back to the workspace folder's name
            if (take >= MaxWorkBuddyTailBytes) { exceeded = true; return true; }
            // clamped to the tail cap and what the file can carry: a transcript near the cap must not
            // overflow the next read into a negative length
            take = (int)Math.Min(Math.Min(length, MaxWorkBuddyTailBytes), (long)take * 4);
        }
    }

    /// <summary>
    /// The workspace name for a chat whose transcript carries no usable cwd: the folder WorkBuddy filed it under is
    /// the workspace's path with its separators turned into dashes (<c>d-WorkBuddy Space-2026-12-04-22-14-07</c>),
    /// which is the best name available and still says which workspace the chat belongs to. The display name is
    /// preferred by the caller; this is what is left when the workspace has none, when its cwd names nothing
    /// (a workspace at the drive root trims down to an empty name) or when the last record outran the tail cap —
    /// a chat is never lost over its name.
    /// </summary>
    private static string? WorkBuddyTranscriptProject(FileInfo file, string? cwd)
    {
        if (!string.IsNullOrWhiteSpace(cwd))
        {
            var name = Path.GetFileName(cwd.TrimEnd('\\', '/'));
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }
        var slug = file.Directory?.Name;
        return string.IsNullOrWhiteSpace(slug) ? null : slug;
    }

    // CodexBar runs `claude` in <Application Support or temp>/CodexBar/ClaudeProbe to read usage.
    // Match only that exact directory so real projects that merely contain "CodexBar" stay visible.
    internal static bool IsCodexBarProbe(string cwd) =>
        cwd.Replace('\\', '/').TrimEnd('/').EndsWith("/CodexBar/ClaudeProbe", StringComparison.OrdinalIgnoreCase);

    // claude-mem starts short background Claude Code sessions in ~/.claude-mem/observer-sessions/<n> to write its memory notes.
    // They are not the user's work, and each one that finished showed a "finished" toast on the phone (#275).
    internal static bool IsClaudeMemObserver(string cwd) =>
        (cwd.Replace('\\', '/').TrimEnd('/') + "/").Contains("/.claude-mem/observer-sessions/", StringComparison.OrdinalIgnoreCase);

    /// <param name="linuxAlive">For sessions running inside WSL (<paramref name="homeDir"/> is then the distro user's
    /// home on the \\wsl.localhost share): whether the Linux process with this PID and start time (the status file's
    /// procStart, in clock ticks) still runs. Its PIDs mean nothing to Windows, so they are neither checked against
    /// Windows processes nor handed on (<see cref="AgentSession.Pid"/> stays null).</param>
    /// <param name="configDir">A Claude Code config folder (CLAUDE_CONFIG_DIR) to read instead of &lt;home&gt;/.claude.</param>
    internal static IEnumerable<AgentSession> ReadClaude(string? homeDir = null, Func<int, bool>? isAlive = null, bool titles = false,
        Func<int, long?, bool>? linuxAlive = null, string? configDir = null)
    {
        var claudeDir = configDir ?? Path.Combine(homeDir ?? Home, ".claude");
        var aliveCheck = isAlive ?? Alive;
        var dir = Path.Combine(claudeDir, "sessions");
        if (!Directory.Exists(dir)) yield break;
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            AgentSession? s = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var r = doc.RootElement;
                var pid = r.TryGetProperty("pid", out var p) && p.TryGetInt32(out var pi) ? pi : 0;
                if (pid == 0) continue;
                var hasStart = long.TryParse(Str(r, "procStart"), out var procStart);
                if (linuxAlive is not null)
                {
                    if (!linuxAlive(pid, hasStart ? procStart : null)) continue;
                }
                else
                {
                    if (!aliveCheck(pid)) continue;
                    // a session that was killed leaves its file behind; Windows may give its PID to another program later
                    if (OperatingSystem.IsWindows() && hasStart && !SameStart(pid, procStart)) continue;
                }
                var cwd = Str(r, "cwd") ?? "";
                var name = Str(r, "name") ?? Path.GetFileName(cwd.TrimEnd('\\', '/'));
                var project = Path.GetFileName(cwd.TrimEnd('\\', '/'));

                if (IsCodexBarProbe(cwd) || IsClaudeMemObserver(cwd)) continue;

                s = new AgentSession(
                    Id: "claude:" + (Str(r, "sessionId") ?? pid.ToString()),
                    Tool: "claude",
                    Name: name,
                    Project: project,
                    Status: Str(r, "status") ?? "idle",
                    WaitingFor: Str(r, "waitingFor"),
                    Since: Long(r, "statusUpdatedAt") ?? Long(r, "updatedAt") ?? 0,
                    StartedAt: Long(r, "startedAt") ?? 0,
                    Pid: linuxAlive is null ? pid : null,
                    Title: titles ? ClaudeTitle(claudeDir, r, cwd, name, project) : null);
            }
            catch { /* file was being written: retry on the next pass */ }
            if (s is not null) yield return s;
        }
    }

    private sealed record TitleCacheEntry(long Length, DateTime Written, string? Custom, string? Ai);
    private static readonly ConcurrentDictionary<string, TitleCacheEntry> TitleCache = new();
    // the title is written again and again as the chat goes on, so the end of the file is enough
    private const int TitleTailBytes = 512 * 1024;

    /// <summary>
    /// The title Claude Code shows for a chat (a name you gave it, else the one it wrote itself), from the
    /// transcript at ~/.claude/projects/&lt;folder&gt;/&lt;sessionId&gt;.jsonl. Only the two title records are read: no
    /// prompts, replies or tool arguments. Null while the chat has no title yet.
    /// </summary>
    internal static string? ReadClaudeTitle(string claudeDir, string cwd, string sessionId)
    {
        try
        {
            // Claude Code names the folder after the working directory with every other character turned into "-"
            var folder = System.Text.RegularExpressions.Regex.Replace(cwd, "[^A-Za-z0-9]", "-");
            var path = Path.Combine(claudeDir, "projects", folder, sessionId + ".jsonl");
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            TitleCache.TryGetValue(path, out var cached);
            if (cached is not null && cached.Length == info.Length && cached.Written == info.LastWriteTimeUtc)
                return cached.Custom ?? cached.Ai;

            // A title that has scrolled out of the tail we read is carried over, but only while the file only grew; a
            // shorter or replaced file starts again, and a file read whole has nothing to carry over.
            var carry = cached is not null && info.Length >= cached.Length && info.Length > TitleTailBytes;
            string? custom = carry ? cached!.Custom : null, ai = carry ? cached!.Ai : null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = fs.Length;
            var start = Math.Max(0, length - TitleTailBytes);
            fs.Seek(start, SeekOrigin.Begin);
            var buf = new byte[length - start];
            var read = 0;
            while (read < buf.Length) { var n = fs.Read(buf, read, buf.Length - read); if (n <= 0) break; read += n; }
            var lines = Encoding.UTF8.GetString(buf, 0, read).Split('\n');
            for (var i = start > 0 ? 1 : 0; i < lines.Length; i++) // after a seek the first line is cut off
            {
                var line = lines[i];
                var isCustom = line.Contains("\"custom-title\"", StringComparison.Ordinal);
                if (!isCustom && !line.Contains("\"ai-title\"", StringComparison.Ordinal)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var rec = doc.RootElement;
                    var type = Str(rec, "type");
                    if (type == "custom-title") custom = CleanTitle(Str(rec, "customTitle")) ?? custom;
                    else if (type == "ai-title") ai = CleanTitle(Str(rec, "aiTitle")) ?? ai;
                }
                catch (JsonException) { /* a line still being written */ }
            }
            TitleCache[path] = new TitleCacheEntry(length, info.LastWriteTimeUtc, custom, ai);
            return custom ?? ai;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal const int MaxTitleChars = 200;

    /// <summary>A title as the phone gets it, whichever file it came from: trimmed and no longer than <see cref="MaxTitleChars"/>.</summary>
    internal static string? CleanTitle(string? title) =>
        string.IsNullOrWhiteSpace(title) ? null : title.Trim() is { Length: > MaxTitleChars } t ? t[..MaxTitleChars] : title.Trim();

    /// <summary>
    /// The chat's title: what the user named it, else the title Claude Code wrote (a derived name in the status file is
    /// only a placeholder such as "develop-int-61"). Null when there is none yet, or it is just the folder name.
    /// </summary>
    private static string? ClaudeTitle(string claudeDir, JsonElement status, string cwd, string name, string project)
    {
        var fromName = Str(status, "nameSource") != "derived" && Str(status, "name") is not null;
        var title = CleanTitle(fromName ? name : Str(status, "sessionId") is { Length: > 0 } id ? ReadClaudeTitle(claudeDir, cwd, id) : null);
        return title is null || title == project ? null : title;
    }

    internal IEnumerable<AgentSession> ReadCodex(string? sessionsRoot = null)
    {
        var root = sessionsRoot ?? Path.Combine(Home, ".codex", "sessions");
        if (!Directory.Exists(root)) yield break;
        var cutoff = DateTime.UtcNow.AddHours(-3);
        // A resumed session appends to its original directory, even months later.
        if (_discoveryRoot != root || Environment.TickCount64 >= _nextDiscovery)
        {
            _candidateFiles = new DirectoryInfo(root).EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTimeUtc > cutoff).Select(f => f.FullName).ToArray();
            _discoveryRoot = root;
            _nextDiscovery = Environment.TickCount64 + 30_000;
        }
        var files = _candidateFiles.Select(path => new FileInfo(path)).Where(f => f.Exists && f.LastWriteTimeUtc > cutoff).ToArray();
        var active = files.Select(f => f.FullName).ToHashSet();
        foreach (var old in _codexDetails.Keys.Where(p => !active.Contains(p))) _codexDetails.TryRemove(old, out _);
        foreach (var old in _codexMetadata.Keys.Where(p => !active.Contains(p))) _codexMetadata.TryRemove(old, out _);

        foreach (var f in files)
        {
            AgentSession? s = null;
            try
            {
                var hasCached = _codexDetails.TryGetValue(f.FullName, out var cached);
                var unchanged = hasCached && cached.LastWrite == f.LastWriteTimeUtc && cached.Length == f.Length;
                var appended = hasCached && f.Length > cached.Length;
                var hasMetadata = _codexMetadata.TryGetValue(f.FullName, out var metadata);
                var metadataStampChanged = f.Length != metadata.Length || f.LastWriteTimeUtc != metadata.LastWrite;
                // A replaced review can grow too. Recheck its first record before continuing to hide it.
                if (!hasMetadata || (metadataStampChanged && (metadata.AutoReview || f.Length <= metadata.Length)))
                {
                    var (cwd, autoReview) = ReadCodexMetadata(f.FullName);
                    metadata = (f.LastWriteTimeUtc, f.Length, cwd, autoReview);
                    if (!autoReview && cwd.Length == 0) _codexMetadata.TryRemove(f.FullName, out _);
                }
                if (metadata.AutoReview || metadata.Cwd.Length > 0)
                    _codexMetadata[f.FullName] = (f.LastWriteTimeUtc, f.Length, metadata.Cwd, metadata.AutoReview);
                // Internal approval reviews have their own lifecycle events.
                if (metadata.AutoReview) continue;
                var details = unchanged
                    ? cached.Details : ReadCodexDetails(f.FullName,
                        appended ? cached.Details : null,
                        appended ? cached.Details.ReadOffset : 0);
                _codexDetails[f.FullName] = (f.LastWriteTimeUtc, f.Length, details);
                var age = DateTime.UtcNow - f.LastWriteTimeUtc;
                var status = details.Lifecycle == "task_started" && age < TimeSpan.FromMinutes(3) ? "busy" : "idle";
                var project = Path.GetFileName(metadata.Cwd.TrimEnd('\\', '/'));
                var id = f.Name.Length > 8 ? f.Name[^14..^6] : f.Name;
                s = new AgentSession("codex:" + f.Name, "codex", $"{project.ToLowerInvariant()}-{id[..4]}", project,
                    status, null, details.LastActivityAt ?? new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds(),
                    new DateTimeOffset(f.CreationTimeUtc).ToUnixTimeMilliseconds(),
                    Model: details.Model, Effort: details.Effort, TotalTokens: details.TotalTokens,
                    InputTokens: details.InputTokens, OutputTokens: details.OutputTokens,
                    CachedInputTokens: details.CachedInputTokens, ReasoningTokens: details.ReasoningTokens,
                    LastInputTokens: details.LastInputTokens, ContextWindow: details.ContextWindow,
                    TurnStartedAt: details.TurnStartedAt, Outcome: details.Lifecycle switch
                    { "task_complete" => "completed", "task_failed" => "failed", "turn_aborted" => "aborted", _ => null },
                    LastTool: details.LastTool, CodexCompletedAt: details.CompletedAt);
            }
            catch { }
            if (s is not null) yield return s;
        }
    }

    // the first record carries the base instructions and tool definitions, so it can be far longer than one read
    private const int MaxCodexMetaBytes = 4 * 1024 * 1024;

    /// <summary>The project folder and review marker from a rollout's first record; "" while that record is still being written.</summary>
    private static (string Cwd, bool AutoReview) ReadCodexMetadata(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buf = new byte[64 * 1024];
        int len = 0, nl = -1;
        while (nl < 0)
        {
            if (len == buf.Length)
            {
                if (buf.Length >= MaxCodexMetaBytes) return ("", false);
                Array.Resize(ref buf, Math.Min(buf.Length * 2, MaxCodexMetaBytes));
            }
            var n = fs.Read(buf, len, buf.Length - len);
            if (n <= 0) return ("", false); // no complete record yet: the next poll reads it again
            nl = Array.IndexOf(buf, (byte)'\n', len, n);
            len += n;
        }
        var record = buf.AsMemory(0, nl);
        // JsonDocument.Parse on bytes refuses a UTF-8 BOM (a StreamReader used to drop it)
        if (record.Span.StartsWith("﻿"u8)) record = record[3..];
        if (record.IsEmpty) return ("", false);
        try
        {
            using var doc = JsonDocument.Parse(record);
            if (!doc.RootElement.TryGetProperty("payload", out var p) || p.ValueKind != JsonValueKind.Object)
                return ("", false);
            var autoReview = Str(p, "thread_source") == "guardian_review"
                || (p.TryGetProperty("source", out var source) && source.ValueKind == JsonValueKind.Object
                    && source.TryGetProperty("subagent", out var subagent)
                    && Str(subagent, "other") == "guardian");
            return (Str(p, "cwd") ?? "", autoReview);
        }
        catch (JsonException) { return ("", false); }
    }

    private sealed record CodexDetails(string? Model, string? Effort, long? TotalTokens, long? InputTokens,
        long? OutputTokens, long? CachedInputTokens, long? ReasoningTokens, long? LastInputTokens,
        long? ContextWindow, long? LastActivityAt, long? TurnStartedAt, string? Lifecycle, string? LastTool,
        string? ActiveTurn, long CompletedAt, IReadOnlyList<string>? CompletedTurns, long ReadOffset);

    private const int MaxRecentCodexCompletions = 16;

    /// <summary>
    /// A line longer than this is skipped unread when following a rollout. The lines read (token counts, turn context,
    /// tool calls) are small; the long ones are base instructions and tool output (#1048).
    /// </summary>
    internal const int MaxCodexLineBytes = 4 * 1024 * 1024;

    /// <summary>
    /// Scans metadata and counters once, then follows appended lines; no prompts or tool arguments leave the Mac.
    /// The file is read a block at a time and only the lines that can carry a counter are parsed, so a rollout of
    /// hundreds of megabytes costs a bounded buffer, not several times its size (#1048).
    /// </summary>
    private static CodexDetails ReadCodexDetails(string path, CodexDetails? previous, long previousLength)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var start = previous is null ? 0 : previousLength;
        fs.Seek(start, SeekOrigin.Begin);
        var model = previous?.Model;
        var effort = previous?.Effort;
        var lifecycle = previous?.Lifecycle;
        var lastTool = previous?.LastTool;
        var lastActivityAt = previous?.LastActivityAt;
        var turnStartedAt = previous?.TurnStartedAt;
        var totalTokens = previous?.TotalTokens;
        var inputTokens = previous?.InputTokens;
        var outputTokens = previous?.OutputTokens;
        var cachedInputTokens = previous?.CachedInputTokens;
        var reasoningTokens = previous?.ReasoningTokens;
        var lastInputTokens = previous?.LastInputTokens;
        var contextWindow = previous?.ContextWindow;
        var activeTurn = previous?.ActiveTurn;
        var completedAt = previous?.CompletedAt ?? 0;
        List<string>? completedTurns = null;
        var complete = ForEachLine(fs, MaxCodexLineBytes, line =>
        {
            var span = line.Span;
            if (span.IndexOf("\"event_msg\""u8) < 0 && span.IndexOf("\"turn_context\""u8) < 0
                && span.IndexOf("\"custom_tool_call\""u8) < 0 && span.IndexOf("\"function_call\""u8) < 0) return;
            if (span.StartsWith("\uFEFF"u8)) line = line[3..];
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (!root.TryGetProperty("payload", out var payload)) return;
                var type = Str(root, "type");
                var eventType = Str(payload, "type");
                var ts = DateTimeOffset.TryParse(Str(root, "timestamp"), out var dt) ? dt.ToUnixTimeMilliseconds() : (long?)null;
                if (type == "event_msg")
                {
                    if (eventType != "token_count") lastActivityAt = ts;
                    if (eventType == "token_count"
                        && payload.TryGetProperty("info", out var tokenInfo) && tokenInfo.ValueKind == JsonValueKind.Object)
                    {
                        var total = tokenInfo.TryGetProperty("total_token_usage", out var t) ? t : default;
                        var last = tokenInfo.TryGetProperty("last_token_usage", out var u) ? u : default;
                        totalTokens = Long(total, "total_tokens") ?? totalTokens;
                        inputTokens = Long(total, "input_tokens") ?? inputTokens;
                        outputTokens = Long(total, "output_tokens") ?? outputTokens;
                        cachedInputTokens = Long(total, "cached_input_tokens") ?? cachedInputTokens;
                        reasoningTokens = Long(total, "reasoning_output_tokens") ?? reasoningTokens;
                        lastInputTokens = Long(last, "input_tokens") ?? lastInputTokens;
                        contextWindow = Long(tokenInfo, "model_context_window") ?? contextWindow;
                    }
                    if (eventType is "task_started" or "task_complete" or "turn_aborted")
                    {
                        var turn = Str(payload, "turn_id");
                        if (eventType == "task_started")
                        {
                            lifecycle = eventType;
                            activeTurn = turn;
                            turnStartedAt = ts;
                            return;
                        }
                        var failed = eventType == "task_complete" && payload.TryGetProperty("error", out var error)
                            && error.ValueKind != JsonValueKind.Null;
                        // Stop hooks can complete an earlier turn after the next one has started.
                        // Record its completion without changing which turn the session row describes.
                        var currentTurn = turn is null || activeTurn is null || turn == activeTurn;
                        if (eventType == "task_complete" && !failed && ts is long at && at > completedAt)
                        {
                            if (turn is null ? lifecycle != "task_complete"
                                : (completedTurns ?? previous?.CompletedTurns)?.Contains(turn) != true)
                            {
                                completedAt = at;
                                if (turn is not null)
                                {
                                    completedTurns ??= previous?.CompletedTurns?.ToList() ?? [];
                                    if (completedTurns.Count == MaxRecentCodexCompletions) completedTurns.RemoveAt(0);
                                    completedTurns.Add(turn);
                                }
                            }
                        }
                        if (currentTurn) lifecycle = failed ? "task_failed" : eventType;
                    }
                }
                else if (type == "turn_context")
                {
                    model = Str(payload, "model") ?? model;
                    effort = Str(payload, "effort") ?? effort;
                }
                else if (type == "response_item" && eventType is "function_call" or "custom_tool_call")
                    lastTool = Str(payload, "name") ?? lastTool;
            }
            catch (JsonException) { }
        });
        return new CodexDetails(model, effort, totalTokens, inputTokens, outputTokens, cachedInputTokens,
            reasoningTokens, lastInputTokens, contextWindow, lastActivityAt, turnStartedAt, lifecycle, lastTool,
            activeTurn, completedAt, completedTurns ?? previous?.CompletedTurns, start + complete);
    }

    /// <summary>
    /// Calls <paramref name="onLine"/> for each complete line from the stream's position (without its newline), reading
    /// a block at a time into one buffer. A line longer than <paramref name="maxLine"/> bytes is skipped without being
    /// held. Returns how many bytes the complete lines took, so a line still being written is read again next time.
    /// </summary>
    internal static long ForEachLine(Stream stream, int maxLine, Action<ReadOnlyMemory<byte>> onLine)
    {
        var most = maxLine + 1;   // a line of maxLine bytes and its newline
        var buf = new byte[Math.Min(64 * 1024, most)];
        int len = 0;              // bytes held in buf
        long bufAt = 0;           // where buf[0] is, counted from the stream's position
        long complete = 0;        // the end of the last complete line, counted the same way
        var skipping = false;     // the current line passed maxLine: its bytes are dropped until its newline
        while (true)
        {
            if (len == buf.Length)
            {
                if (buf.Length >= most) { skipping = true; bufAt += len; len = 0; }
                else Array.Resize(ref buf, (int)Math.Min((long)buf.Length * 2, most));
            }
            var n = stream.Read(buf, len, buf.Length - len);
            if (n <= 0) return complete;
            var from = len;
            len += n;
            var lineStart = 0;
            int nl;
            while ((nl = Array.IndexOf(buf, (byte)'\n', from, len - from)) >= 0)
            {
                if (!skipping) onLine(buf.AsMemory(lineStart, nl - lineStart));
                skipping = false;
                lineStart = from = nl + 1;
                complete = bufAt + lineStart;
            }
            if (skipping) { bufAt += len; len = 0; continue; }
            if (lineStart > 0)
            {
                Buffer.BlockCopy(buf, lineStart, buf, 0, len - lineStart);
                len -= lineStart;
                bufAt += lineStart;
            }
        }
    }

    /// <summary>
    /// Recent Cursor agent chats from ~/.cursor/projects/*/agent-transcripts.
    /// File times and the last JSONL record's role are used for status; message text is not returned.
    /// Project names come from Cursor workspaceStorage folder URIs (basename only) when available.
    /// </summary>
    internal IEnumerable<AgentSession> ReadCursor(string? projectsRoot = null, string? workspaceStorageRoot = null)
    {
        var root = projectsRoot ?? Path.Combine(Home, ".cursor", "projects");
        if (!Directory.Exists(root)) yield break;
        var cutoff = DateTime.UtcNow.AddHours(-3);
        if (!_cursorDiscovery.TryGetValue(root, out var discovered) || Environment.TickCount64 >= discovered.Next)
        {
            var files = new DirectoryInfo(root).EnumerateFiles("*.jsonl", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTimeUtc > cutoff
                    && f.Directory?.Parent?.Name.Equals("agent-transcripts", StringComparison.OrdinalIgnoreCase) == true
                    && !f.FullName.Replace('\\', '/').Contains("/.agent-data-cleanup-", StringComparison.OrdinalIgnoreCase))
                .Select(f => f.FullName).ToArray();
            discovered = (Environment.TickCount64 + 30_000, files);
            _cursorDiscovery[root] = discovered;
        }

        var names = CursorProjectNames(workspaceStorageRoot);
        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in discovered.Files)
        {
            AgentSession? s = null;
            try
            {
                var f = new FileInfo(path);
                if (!f.Exists || f.LastWriteTimeUtc <= cutoff) continue;
                active.Add(f.FullName);
                var id = f.Directory?.Name ?? Path.GetFileNameWithoutExtension(f.Name);
                if (string.IsNullOrWhiteSpace(id)) continue;
                var projectSlug = f.Directory?.Parent?.Parent?.Name ?? "";
                var project = names.TryGetValue(projectSlug, out var mapped) && !string.IsNullOrEmpty(mapped)
                    ? mapped
                    : CursorProjectFallback(projectSlug);
                var age = DateTime.UtcNow - f.LastWriteTimeUtc;
                var lastRole = CursorLastRoleCached(f);
                // A recent assistant message means the turn finished (idle). A recent user message means the
                // agent is still working on a reply (busy). "waiting" is reserved for user attention (Claude).
                var status = age < TimeSpan.FromMinutes(3)
                    ? lastRole is "assistant" ? "idle" : "busy"
                    : "idle";
                var shortId = id.Length >= 4 ? id[..4] : id;
                s = new AgentSession(
                    Id: "cursor:" + id,
                    Tool: "cursor",
                    Name: $"{project.ToLowerInvariant()}-{shortId}",
                    Project: project,
                    Status: status,
                    WaitingFor: null,
                    Since: new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds(),
                    StartedAt: new DateTimeOffset(f.CreationTimeUtc).ToUnixTimeMilliseconds());
            }
            catch { }
            if (s is not null) yield return s;
        }
        // only this root's entries: the other roots' transcripts are read (and kept) by their own calls
        var prefix = root.TrimEnd('/', '\\');
        foreach (var old in _cursorRoles.Keys.Where(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !active.Contains(p)))
            _cursorRoles.TryRemove(old, out _);
    }

    /// <summary>Reuse the last-role parse while the transcript file is unchanged (same write time and length).</summary>
    private string? CursorLastRoleCached(FileInfo f)
    {
        if (_cursorRoles.TryGetValue(f.FullName, out var cached)
            && cached.LastWrite == f.LastWriteTimeUtc && cached.Length == f.Length)
            return cached.Role;
        var role = ReadCursorLastRole(f.FullName);
        _cursorRoles[f.FullName] = (f.LastWriteTimeUtc, f.Length, role);
        return role;
    }

    /// <summary>True when the role cache holds this path at the given write time and length (for tests).</summary>
    internal bool HasCachedCursorRole(string path, DateTime lastWriteUtc, long length) =>
        _cursorRoles.TryGetValue(path, out var cached) && cached.LastWrite == lastWriteUtc && cached.Length == length;

    /// <summary>Maps Cursor project-directory slugs to workspace folder names via workspaceStorage.</summary>
    private Dictionary<string, string> CursorProjectNames(string? workspaceStorageRoot)
    {
        if (_cursorProjectNames is not null && Environment.TickCount64 < _nextCursorProjectMap)
            return _cursorProjectNames;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var root = workspaceStorageRoot ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Cursor", "User", "workspaceStorage");
            // On macOS Application Support is SpecialFolder.UserProfile/Library/Application Support, not ApplicationData.
            if (!Directory.Exists(root) && OperatingSystem.IsMacOS())
                root = Path.Combine(Home, "Library", "Application Support", "Cursor", "User", "workspaceStorage");
            if (Directory.Exists(root))
            {
                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    var file = Path.Combine(dir, "workspace.json");
                    if (!File.Exists(file)) continue;
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(file));
                        if (!doc.RootElement.TryGetProperty("folder", out var folderEl)
                            || folderEl.ValueKind != JsonValueKind.String
                            || folderEl.GetString() is not { Length: > 0 } folder)
                            continue;
                        // a folder opened over Remote - WSL (vscode-remote://wsl%2B<distro>/home/...) keeps its
                        // transcripts inside the distro, under the slug of its Linux path. .NET refuses that
                        // authority as a host, so the path is cut out by hand.
                        string local;
                        if (RemotePath(folder) is { } remote) local = remote;
                        else if (!Uri.TryCreate(folder, UriKind.Absolute, out var uri)) continue;
                        else local = uri.IsFile ? uri.LocalPath : folder;
                        if (string.IsNullOrEmpty(local)) continue;
                        var trimmed = local.Replace('\\', '/').TrimEnd('/');
                        var slug = CursorProjectSlug(trimmed);
                        if (slug.Length == 0) continue;
                        map[slug] = Path.GetFileName(trimmed.TrimEnd('/'));
                    }
                    catch { }
                }
            }
        }
        catch { }
        _cursorProjectNames = map;
        _nextCursorProjectMap = Environment.TickCount64 + 60_000;
        return map;
    }

    /// <summary>The path of a vscode-remote:// folder URI (unescaped), or null for any other kind of folder.</summary>
    internal static string? RemotePath(string folder)
    {
        const string scheme = "vscode-remote://";
        if (!folder.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) return null;
        var slash = folder.IndexOf('/', scheme.Length);
        return slash < 0 ? null : Uri.UnescapeDataString(folder[slash..]);
    }

    /// <summary>Slug for a workspace folder path; matches Cursor's projects directory name (no drive colon).</summary>
    internal static string CursorProjectSlug(string localPath)
    {
        var trimmed = localPath.Replace('\\', '/').TrimEnd('/');
        // Windows: "C:/Users/…" → "C-Users-…" so the key matches the projects folder name (':' is illegal in dir names).
        return trimmed.TrimStart('/').Replace('/', '-').Replace(":", "", StringComparison.Ordinal);
    }

    internal static string CursorProjectFallback(string projectSlug)
    {
        if (string.IsNullOrWhiteSpace(projectSlug)) return "Cursor";
        if (projectSlug.All(char.IsDigit)) return "Cursor";
        var parts = projectSlug.Split('-', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "Cursor" : parts[^1];
    }

    // Grow the tail until the final JSONL record fits; stay well below loading whole transcripts.
    private const int CursorRoleInitialBytes = 8192;
    private const int CursorRoleMaxBytes = 1024 * 1024;

    /// <summary>
    /// Parses the last JSONL record in a bounded tail window and returns its <c>role</c> only.
    /// The record may contain message text in memory for parsing; that text is not returned, stored, or sent.
    /// </summary>
    internal static string? ReadCursorLastRole(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var len = fs.Length;
        if (len == 0) return null;

        var take = (int)Math.Min(len, CursorRoleInitialBytes);
        while (true)
        {
            fs.Seek(len - take, SeekOrigin.Begin);
            var buf = new byte[take];
            var read = fs.Read(buf, 0, buf.Length);
            if (read <= 0) return null;

            var start = 0;
            var coversFileStart = take >= len;
            if (!coversFileStart)
            {
                // Window begins mid-record: drop the incomplete first line (or grow if there is no newline).
                var firstNl = Array.IndexOf(buf, (byte)'\n', 0, read);
                if (firstNl < 0)
                {
                    if (take >= len || take >= CursorRoleMaxBytes) return null;
                    take = (int)Math.Min(len, Math.Min(CursorRoleMaxBytes, (long)take * 2));
                    continue;
                }
                start = firstNl + 1;
            }

            string? lastRole = null;
            for (var i = start; i < read;)
            {
                var nl = Array.IndexOf(buf, (byte)'\n', i, read - i);
                var end = nl < 0 ? read : nl;
                if (end > i)
                {
                    try
                    {
                        var line = Encoding.UTF8.GetString(buf, i, end - i).Trim();
                        if (line.Length > 0)
                        {
                            using var doc = JsonDocument.Parse(line);
                            lastRole = Str(doc.RootElement, "role") ?? lastRole;
                        }
                    }
                    catch (JsonException) { }
                }
                if (nl < 0) break;
                i = nl + 1;
            }

            if (lastRole is not null) return lastRole;
            if (take >= len || take >= CursorRoleMaxBytes) return null;
            take = (int)Math.Min(len, Math.Min(CursorRoleMaxBytes, (long)take * 2));
        }
    }

    /// <summary>Claude Code writes its process' start time (a FILETIME) into the session file; another process with the same PID started later.</summary>
    private static bool SameStart(int pid, long fileTimeUtc)
    {
        try { using var p = Process.GetProcessById(pid); return Math.Abs(p.StartTime.ToFileTimeUtc() - fileTimeUtc) < 10_000_000; } // 1 s
        catch { return true; }
    }

    private static bool Alive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }

    private static string? Str(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static long? Long(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l) ? l : null;
}

/// <summary>The "work" data the phone gets, on the live stream and on the polling path alike: sessions and GitHub.</summary>
public static class WorkFeed
{
    // The WorkBuddy facts the phone's self-check card shows: whether the hook is installed in
    // ~/.workbuddy/settings.json (a plain flag — the path itself stays on this computer, it names
    // the user's home folder), and the approval and session switches from the config (booleans
    // again; the config file itself never leaves this computer). WorkBuddy rows are only sent
    // while sessions are shared, so the switches ride along every "work" frame for the card to read.
    public static object Build(SessionMonitor sessions, GitHubMonitor gh, WorkBuddyConfig? workbuddy = null,
        bool hookInstalled = false, string? homeDir = null)
    {
        // one published read for both the rows and the progress keyed by them: two Snapshot() calls could answer
        // across a refresh, and a progress entry would then name a row this frame does not carry
        var rows = sessions.Snapshot();
        return new
        {
            sessions = rows,
            github = gh.Snapshot(),
            workbuddy = workbuddy is null ? null : new { installed = hookInstalled, approvals = workbuddy.PhoneApprovals, sessions = workbuddy.Sessions,
                // how far the session row itself draws a chat's steps; the panel reads it from this frame
                progressDetail = workbuddy.ProgressDetail.ToString().ToLowerInvariant(),
                // WorkBuddy's own token and credit totals, read only while showUsage is on: with it off
                // ~/.workbuddy/model-usage-transcripts.json is not read at all, and the
                // block is null rather than an empty object — an empty object would read
                // as "you used nothing today", which is a claim, not an absence. The card lives in a
                // WorkBuddy row's details panel, so with the sessions switch off there is nowhere to
                // draw it and the file is not read either; nor while this frame carries no WorkBuddy row,
                // since then no panel is open on one.
                usage = workbuddy is { Sessions: true, ShowUsage: true } && rows.Any(r => r.Tool == "workbuddy") ? Usage(homeDir) : null },
            progress = Progress(rows, workbuddy?.ShowProgress == true, workbuddy?.ShareSessionTitles == true, homeDir,
                steps: workbuddy is { ProgressDetail: not WorkBuddyProgressDetail.Off }),
            changes = Changes(rows, workbuddy?.ShowProgress == true, workbuddy?.ShareSessionTitles == true, homeDir),
        };
    }

    /// <summary>WorkBuddy's usage totals for the frame, or null. A reader that throws here would take down
    /// /api/work and every live stream for this phone, as a bad row would in <see cref="Changes"/>, so
    /// anything the reader did not anticipate reads as "nothing to show".</summary>
    private static WorkBuddyUsageSummary? Usage(string? homeDir)
    {
        try { return WorkBuddyUsage.Latest(homeDir); }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// What each chat's last turn changed, keyed like <see cref="Progress"/>. A finished turn can then say "changed 3
    /// files · +127 −40" instead of only that it finished. Read under the same switch: a chat whose steps are not
    /// shared has no reason to share what it touched either. <paramref name="titles"/> is the second switch and only
    /// drops the file names: the counts above are numbers and stay.
    /// </summary>
    internal static Dictionary<string, WorkChangeSummary> Changes(IReadOnlyList<AgentSession> rows, bool show, bool titles, string? homeDir)
    {
        var changes = new Dictionary<string, WorkChangeSummary>(StringComparer.Ordinal);
        if (!show) return changes;
        foreach (var row in rows)
        {
            if (row.Tool != "workbuddy") continue;
            if (!row.Id.StartsWith(WorkBuddySessionPrefix, StringComparison.Ordinal)) continue;
            // one bad row must not fail the frame: a status file can carry an id that becomes an unusable path,
            // and a reader that throws here would take down /api/work and every live stream for this phone.
            try
            {
                if (WorkBuddyChanges.Latest(row.Id[WorkBuddySessionPrefix.Length..], homeDir, titles) is { } change)
                    changes[row.Id] = change;
            }
            catch (Exception) { /* skip this row; every other chat still gets its summary */ }
        }
        return changes;
    }

    /// <summary>
    /// Each chat's step count, keyed by the id the phone already holds that chat under, so drawing a row needs no
    /// second lookup. Kept beside the rows rather than inside AgentSession: that record is shared by every tool, and
    /// a field only WorkBuddy ever fills would show up as a gap in seven others. <paramref name="titles"/> is the
    /// second switch: with it off the files are still read — "3/7" needs them — and only the step's subject is
    /// dropped, because that is the part that was written in the chat.
    /// </summary>
    internal static Dictionary<string, WorkBuddyProgress> Progress(IReadOnlyList<AgentSession> rows, bool show, bool titles, string? homeDir, bool steps = false)
    {
        var progress = new Dictionary<string, WorkBuddyProgress>(StringComparer.Ordinal);
        if (!show) return progress;
        foreach (var row in rows)
        {
            if (row.Tool != "workbuddy") continue;
            // the row's id is the prefix the agent itself put there: stripping it is how the folder is named
            if (!row.Id.StartsWith(WorkBuddySessionPrefix, StringComparison.Ordinal)) continue;
            // one bad row must not fail the frame: see Changes above
            try
            {
                if (WorkBuddyTasks.For(row.Id[WorkBuddySessionPrefix.Length..], homeDir, titles, steps) is { } p)
                    progress[row.Id] = p;
            }
            catch (Exception) { /* skip this row; every other chat still gets its progress */ }
        }
        return progress;
    }

    /// <summary>The prefix every WorkBuddy row's id carries (see ReadWorkBuddy).</summary>
    internal const string WorkBuddySessionPrefix = "workbuddy:";
}
