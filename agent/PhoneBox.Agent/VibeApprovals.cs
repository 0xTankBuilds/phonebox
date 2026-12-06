using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>One open callback of a Vibe app server, as a peer's pending_callbacks read lists it
/// (session/pendingCallbacks/read). The token and port are the registration the callback came from, so the
/// answer goes back to the process that asked.</summary>
internal sealed record VibeCallback(int ProcessId, int Port, string Token, string SessionId, string CallbackId,
    string Kind, string[] Choices, string? ToolName);

/// <summary>
/// Mistral Vibe permission prompts on the phone (approach B of #1314). Each running Vibe app-server process
/// registers in $VIBE_HOME/active/app-servers (&lt;id&gt;.json: processId, port, token, next to an &lt;id&gt;.lock held
/// while it lives); a peer of the same Vibe home sends one request line over loopback TCP to that port and reads
/// one reply line. Here the methods are "pending_callbacks" (the open approvals and questions, the same list as
/// session/pendingCallbacks/read) and "pending_callback_answer" (session/pendingCallback/answer). Every open
/// callback is offered through <see cref="ApprovalStore"/> — the card carries only the source, the tool name and
/// the callback's own choices, never values or context: title, cwd, project and tool input stay on this machine —
/// and the picked choice is posted back verbatim. A callback answered in Vibe's terminal first disappears from
/// the read: the offer is withdrawn and nothing is posted. No answer in time (or no phone) posts nothing either,
/// and Vibe's own terminal prompt stays as usual.
/// </summary>
public sealed class VibeApprovals : BackgroundService
{
    /// <summary>The transport seam: send one request line to a peer's loopback port, read one reply line;
    /// null = the peer did not answer. Tests inject a fake.</summary>
    internal delegate Task<string?> PeerRequest(int port, string line, CancellationToken ct);

    /// <summary>One app-server registration: $VIBE_HOME/active/app-servers/&lt;id&gt;.json.</summary>
    internal sealed record Registration(int ProcessId, int Port, string Token);

    private const int MaxOffered = 8;          // the phone shows one card with "1 of n"; more than 8 is a stuck batch
    private const int PollMs = 1000;           // how often the open callbacks are read
    private const int ScanMs = 5000;           // how often the app-server registry is re-read
    private static readonly TimeSpan PeerTimeout = TimeSpan.FromSeconds(4);
    private const int MaxLine = 16 * 1024 * 1024; // the protocol's own line limit

    private readonly ApprovalStore _approvals;
    private readonly ConfigStore? _config;
    private readonly ILogger<VibeApprovals> _log;
    private readonly TimeProvider _clock;
    private readonly PeerRequest _peer;
    private readonly string? _vibeHome;         // fixed by tests; null = $VIBE_HOME or ~/.vibe

    private readonly List<Registration> _peers = [];
    private long _nextScan;
    private string[] _owner = ["cli", "", "", ""];
    private bool _account;

    // the offers in flight: "processId:callbackId" → the AskAsync task, the cancel that withdraws the offer when
    // the callback vanishes from the read (answered in the terminal, session ended), and the moment the card's
    // own window ends
    private readonly ConcurrentDictionary<string, (Task Task, CancellationTokenSource Cancel, long ExpiresAt)> _offered = new();
    // callbacks whose window ran out with no answer: their slot is free, but they are not offered again while
    // they stay open (Vibe's own prompt is in the terminal); forgotten when they leave the read
    private readonly HashSet<string> _expired = new();
    private readonly object _peersLock = new();

    public VibeApprovals(ApprovalStore approvals, ILogger<VibeApprovals> log, ConfigStore? config = null) :
        this(approvals, log, config, null, null, null) { }

    internal VibeApprovals(ApprovalStore approvals, ILogger<VibeApprovals> log, ConfigStore? config,
        PeerRequest? peer, TimeProvider? clock, string? vibeHome)
    {
        _approvals = approvals;
        _config = config;
        _log = log;
        _clock = clock ?? TimeProvider.System;
        _peer = peer ?? TcpPeer;
        _vibeHome = vibeHome;
    }

    /// <summary>The switch and the per-widget gate compose as AND, exactly like WorkBuddy's
    /// (<see cref="WorkBuddyHook.Allowed"/>): removing or hiding the sessions widget turns the phone prompts off.</summary>
    internal static bool Allowed(AgentConfig cfg) =>
        cfg.Vibe.PhoneApprovals &&
        cfg.Widgets(enabledPagesOnly: true).Any(w => w.Type == "sessions" && w.Bool("vibeApprovals") == true);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await PollOnceAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { _log.LogDebug("vibe approvals: {Msg}", ex.Message); }
            try { await Task.Delay(PollMs, ct); } catch (OperationCanceledException) { break; }
        }
        WithdrawAll();
    }

    /// <summary>One pass over every registered app server: offer new callbacks, withdraw answered ones. Also the test entry point.</summary>
    internal async Task PollOnceAsync(CancellationToken ct)
    {
        var cfg = _config?.Get();
        if (cfg is null || !Allowed(cfg)) { WithdrawAll(); return; }

        // offers whose window ended free their slot again here; the callback is usually still open, but it is
        // not offered afresh while it stays (Vibe's own prompt is in the terminal)
        FreeEndedOffers();

        // the registry is only read while a phone is actually listening: without one there is nothing to offer
        if (!ApprovalStore.PhoneConnected) return;
        var peers = CurrentPeers();
        if (peers.Count == 0) { WithdrawAll(); return; }

        var live = new HashSet<string>();
        var queues = new Dictionary<string, VibeCallback>();
        // peers whose read failed this round (unreachable, timeout, bad body): an unread peer is not an empty
        // one, so its cards are neither withdrawn nor re-offered
        var unread = new List<int>();
        foreach (var peer in peers)
        {
            var reply = await _peer(peer.Port, ReadLine(peer.Token), ct);
            var callbacks = reply is null ? null : ParseCallbacks(reply, peer);
            if (callbacks is null) { unread.Add(peer.ProcessId); continue; }
            foreach (var cb in callbacks)
            {
                var id = peer.ProcessId + ":" + cb.CallbackId;
                live.Add(id);
                queues[id] = cb;
            }
        }

        // a callback no longer in any read queue was answered in Vibe's terminal (or its session ended)
        bool Unread(string id) => unread.Exists(u => id.StartsWith(u + ":", StringComparison.Ordinal));
        foreach (var id in _offered.Keys.Where(id => !live.Contains(id) && !Unread(id)).ToList()) Withdraw(id);
        foreach (var id in _expired.Where(id => !live.Contains(id) && !Unread(id)).ToList()) _expired.Remove(id);

        var expiresAt = _clock.GetUtcNow().ToUnixTimeMilliseconds() + Math.Clamp(cfg.Vibe.TimeoutSec, 10, 3600) * 1000L;
        foreach (var (id, cb) in queues)
        {
            if (_offered.Count >= MaxOffered) break;
            if (_offered.ContainsKey(id) || _expired.Contains(id)) continue;
            if (cb.Choices.Length == 0) continue; // nothing to pick on the phone: leave it to the terminal
            var cancel = new CancellationTokenSource();
            // called directly, not via Task.Run: AskAsync registers the offer synchronously up to its first await,
            // so the phone's very next list request already sees it
            _offered[id] = (OfferAsync(id, cb, expiresAt, cancel.Token), cancel, expiresAt);
        }
    }

    /// <summary>Drops the entries whose offer has ended and remembers the ones whose window ran out, so the same
    /// callback is not offered again on every poll while it stays open.</summary>
    private void FreeEndedOffers()
    {
        var now = _clock.GetUtcNow().ToUnixTimeMilliseconds();
        foreach (var id in _offered.Keys.ToList())
        {
            var (task, _, expiresAt) = _offered[id];
            if (expiresAt <= now) { Withdraw(id); _expired.Add(id); }
            else if (task.IsCompleted) _offered.TryRemove(id, out _);
        }
    }

    private async Task OfferAsync(string id, VibeCallback cb, long expiresAt, CancellationToken ct)
    {
        try
        {
            var approval = new Approval(
                Id: id, Source: "Mistral Vibe",
                // no values or context reach the phone (#1314): the title, cwd, project, tool input and session id
                // of the callback stay on this machine, so the card's fields for them are empty
                Session: "", Project: "", Cwd: "",
                Tool: cb.ToolName ?? (cb.Kind == "user_input" ? "Vibe has a question" : "Vibe wants to run a tool"),
                Detail: "", Description: null,
                CreatedAt: _clock.GetUtcNow().ToUnixTimeMilliseconds(), ExpiresAt: expiresAt,
                Kind: "question",
                // the callback's own choices, verbatim: approve / approve_for_session / approve_permanently /
                // deny / cancel_turn — the phone's pick is posted back as it is, not translated to allow/deny
                Options: cb.Choices.Select(c => new ApprovalOption(c, c, null)).ToArray(),
                Custom: false,
                // a question is not a permission and is never marked high-risk; an approval is judged on its tool name
                HighRisk: cb.Kind != "user_input" && IsHighRisk(cb.ToolName));
            // AskAsync emits the offer to the phone, waits for its decision, and returns null once the window is over
            var answer = await _approvals.AskAsync(approval, ct);
            if (answer is { Length: > 0 } choice && cb.Choices.Contains(choice))
                await AnswerAsync(cb, choice, CancellationToken.None); // deliver a taken decision even if withdrawn
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _log.LogDebug("vibe approval {Id}: {Msg}", id, ex.Message); }
    }

    /// <summary>Posts the phone's pick back to the app server that asked, as session/pendingCallback/answer would.
    /// A refusal (not_open: answered in the terminal first) is fine, logged at debug.</summary>
    internal async Task AnswerAsync(VibeCallback cb, string choice, CancellationToken ct)
    {
        var line = JsonSerializer.Serialize(new
        {
            token = cb.Token,
            method = "pending_callback_answer",
            owner = _owner,
            account = _account,
            answer = new { sessionId = cb.SessionId, callbackId = cb.CallbackId, kind = cb.Kind, output = choice },
        });
        try
        {
            var reply = await _peer(cb.Port, line, ct);
            if (reply is null) return;
            using var doc = JsonDocument.Parse(reply);
            var answered = doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("answered", out var a) && a.ValueKind == JsonValueKind.True;
            if (answered) _log.LogInformation("vibe approval {Id}: {Choice} from the phone", cb.CallbackId, choice);
            else _log.LogDebug("vibe approval {Id}: already answered in the terminal", cb.CallbackId);
        }
        catch (Exception ex) { _log.LogDebug("vibe approval {Id}: answer failed: {Msg}", cb.CallbackId, ex.Message); }
    }

    /// <summary>The pending_callbacks request line: one JSON line, token-authenticated, owner-scoped.</summary>
    private string ReadLine(string token) => JsonSerializer.Serialize(new
    {
        token,
        method = "pending_callbacks",
        owner = _owner,
        account = _account,
    });

    /// <summary>
    /// Parses a pending_callbacks reply into callbacks. Defensive on purpose: the protocol is strict camelCase
    /// and version-sensitive, so unknown fields are ignored and anything unexpected makes the whole read
    /// "unread" (null) rather than a partial list — a partial list could withdraw cards still open.
    /// </summary>
    internal static List<VibeCallback>? ParseCallbacks(string reply, Registration peer)
    {
        try
        {
            using var doc = JsonDocument.Parse(reply);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
                return null;
            var list = new List<VibeCallback>();
            foreach (var e in entries.EnumerateArray())
            {
                // an entry we cannot fully read makes the whole read "unread" (null): a partial list could withdraw
                // cards still open in Vibe's terminal
                if (e.ValueKind != JsonValueKind.Object) return null;
                var sessionId = Str(e, "sessionId", "session_id");
                if (sessionId is null) return null;
                var cb = e.TryGetProperty("callback", out var c) && c.ValueKind == JsonValueKind.Object ? c : e;
                var callbackId = Str(cb, "callbackId", "callback_id") ?? Str(e, "callbackId", "callback_id");
                if (callbackId is null) return null;
                var kind = Str(cb, "kind") ?? "approval";
                var detail = cb.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.Object ? d : cb;
                var choices = StrArr(detail, "choices") ?? StrArr(cb, "choices") ?? [];
                var toolName = Str(detail, "toolName", "tool_name") ?? Str(cb, "toolName", "tool_name");
                list.Add(new VibeCallback(peer.ProcessId, peer.Port, peer.Token, sessionId, callbackId, kind, choices, toolName));
            }
            return list;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// The registered app servers of the Vibe home, re-read every <see cref="ScanMs"/>. Own registration is
    /// skipped, and only a valid port with a token is kept — see <see cref="IsLoopbackPeer"/>.
    /// </summary>
    private List<Registration> CurrentPeers()
    {
        if (Environment.TickCount64 >= _nextScan)
        {
            _nextScan = Environment.TickCount64 + ScanMs;
            var home = _vibeHome ?? VibeHome();
            var dir = Path.Combine(home, "active", "app-servers");
            var found = new List<Registration>();
            try
            {
                if (Directory.Exists(dir))
                    foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
                    {
                        var r = ReadRegistration(file);
                        if (r is null || r.ProcessId == Environment.ProcessId) continue;
                        if (!IsLoopbackPeer(r.Port, r.Token)) continue;
                        found.Add(r);
                    }
            }
            catch (Exception ex) { _log.LogDebug("vibe approvals: registry: {Msg}", ex.Message); }
            lock (_peersLock) { _peers.Clear(); _peers.AddRange(found); }
            // the local owner is re-read with the registry: the account may have changed since
            (_owner, _account) = LocalOwner(home);
            if (found.Count > 0)
                _log.LogDebug("vibe approvals: {Count} app server(s) registered", found.Count);
        }
        lock (_peersLock) return [.. _peers];
    }

    /// <summary>$VIBE_HOME/active/app-servers/&lt;id&gt;.json: {"processId", "port", "token"}.</summary>
    private static Registration? ReadRegistration(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            if (!r.TryGetProperty("processId", out var pid) || pid.ValueKind != JsonValueKind.Number) return null;
            if (!r.TryGetProperty("port", out var port) || port.ValueKind != JsonValueKind.Number) return null;
            var token = Str(r, "token");
            if (!pid.TryGetInt32(out var p) || !port.TryGetInt32(out var po) || token is null) return null;
            return new Registration(p, po, token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>
    /// True when the registration can be a peer of this machine. The host is loopback by construction —
    /// <see cref="TcpPeer"/> only ever connects to <see cref="IPAddress.Loopback"/>, never to an address from the
    /// file — so this checks the port range and that a token is present (the token authenticates the peer to the
    /// app server; sending it anywhere else is refused by the fixed loopback connect).
    /// </summary>
    internal static bool IsLoopbackPeer(int port, string? token) =>
        port is >= 1 and <= 65535 && !string.IsNullOrEmpty(token);

    /// <summary>
    /// The local Vibe user's owner key ("cli", organizationId, workspaceId, userId), read from the Vibe home's
    /// whoami cache — account ids only, never credentials. A missing or wrong owner simply lists no callbacks
    /// (fail-open); isolated here so a Vibe-side change touches this one method.
    /// </summary>
    internal static (string[] Owner, bool Account) LocalOwner(string vibeHome)
    {
        try
        {
            var cache = Path.Combine(vibeHome, "whoami_cache.json");
            if (!File.Exists(cache)) return (["cli", "", "", ""], false);
            using var doc = JsonDocument.Parse(File.ReadAllText(cache));
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                var e = p.Value;
                if (e.ValueKind != JsonValueKind.Object) continue;
                string? Pick(JsonElement el, params string[] names)
                {
                    if (el.ValueKind != JsonValueKind.Object) return null;
                    foreach (var n in names)
                        if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String)
                            return v.GetString();
                    return null;
                }
                var account = e.TryGetProperty("account", out var a) && a.ValueKind == JsonValueKind.Object ? a : e;
                var user = Pick(account, "userId", "user_id");
                var org = Pick(account, "organizationId", "organization_id");
                var ws = Pick(account, "workspaceId", "workspace_id");
                return (["cli", org ?? "", ws ?? "", user ?? ""], user is { Length: > 0 });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return (["cli", "", "", ""], false);
    }

    /// <summary>The Vibe home: $VIBE_HOME, defaulting to ~/.vibe — the same resolution as the Vibe session reader.</summary>
    internal static string VibeHome()
    {
        var vibeHome = Environment.GetEnvironmentVariable("VIBE_HOME");
        if (!string.IsNullOrWhiteSpace(vibeHome)) return vibeHome;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".vibe");
    }

    /// <summary>
    /// The one-line peer protocol over loopback TCP: connect to 127.0.0.1:port, write the request line, read the
    /// reply line. Any failure (refused, timeout, EOF) is null — an unreachable peer simply has no callbacks this
    /// round, and its cards are left alone (an unread peer is not an empty one).
    /// </summary>
    internal static async Task<string?> TcpPeer(int port, string line, CancellationToken ct)
    {
        try
        {
            using var client = new TcpClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(PeerTimeout);
            await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
            var stream = client.GetStream();
            var bytes = Encoding.UTF8.GetBytes(line + "\n");
            await stream.WriteAsync(bytes, timeout.Token);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var reply = await reader.ReadLineAsync(timeout.Token);
            return reply is { Length: <= MaxLine } ? reply : null;
        }
        catch (Exception) { return null; }
    }

    private void Withdraw(string id)
    {
        if (_offered.TryRemove(id, out var offer)) offer.Cancel.Cancel();
        // AskAsync ends with no decision; its cleanup also tells the phone the card is gone (approval-done)
    }

    private void WithdrawAll()
    {
        foreach (var id in _offered.Keys.ToList()) Withdraw(id);
    }

    /// <summary>
    /// Fail-closed: only known read-only tools pass; everything else — bash, process_start, edit, write, every
    /// mcp_* tool (an MCP tool names itself with the server prefix), and any name a future Vibe adds — is high
    /// risk and asks for a second tap on the phone. The list is hardcoded here (the agent is the trusted end)
    /// and can only ever be tightened, never loosened from the phone.
    /// </summary>
    internal static bool IsHighRisk(string? tool) =>
        tool is not ("read" or "glob" or "grep" or "ls" or "webfetch" or "websearch");

    private static string? Str(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var n in names)
            if (e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString();
        return null;
    }

    private static string[]? StrArr(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var n in names)
            if (e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array)
                return v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                    .Select(x => x.GetString() ?? "").Where(s => s.Length > 0).ToArray();
        return null;
    }
}
