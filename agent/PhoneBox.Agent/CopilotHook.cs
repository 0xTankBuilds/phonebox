using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PhoneBox.Agent;

/// <summary>
/// GitHub Copilot CLI remote approval. Copilot CLI's permissionRequest hook runs docs/copilot-cli-bridge.py approve,
/// which registers the request here, then polls its status once a second until the phone has answered, the time has run
/// out or the request is cancelled. The phone sees it as a normal approval card (<see cref="ApprovalStore"/>), so its
/// countdown, high-risk confirmation and several waiting cards work as for Claude Code.
///
/// The bridge may sit behind the Wi-Fi port (WSL2 with NAT networking), so these paths are webhook paths: the webhook key
/// opens them, and it can only register, read and cancel a request, never decide one. Deciding stays with the phone's
/// own <c>POST /api/approvals/{id}</c>. Requests live in memory, like the approval cards: after an agent restart the
/// bridge finds its request gone and denies.
/// </summary>
public sealed class CopilotApprovals(ConfigStore cfg, ApprovalStore approvals, SessionMonitor sessions, ILogger<CopilotApprovals> log)
{
    public const string Endpoint = "/api/hooks/copilot/permission";
    public const string Source = "Copilot CLI";
    internal const int MaxPending = 20;
    internal const int MaxEntries = 200;
    internal const int MaxBody = 64 * 1024;
    internal const int DefaultTimeoutSec = 120;
    private static readonly TimeSpan Retention = TimeSpan.FromHours(1);

    private readonly TimeProvider _clock = TimeProvider.System;
    internal CopilotApprovals(ConfigStore cfg, ApprovalStore approvals, SessionMonitor sessions, ILogger<CopilotApprovals> log, TimeProvider clock)
        : this(cfg, approvals, sessions, log) => _clock = clock;

    /// <summary>The bridge polls every second; one that has been silent this long is gone (the user answered in the
    /// terminal and Copilot CLI ended it), and its card leaves the phone.</summary>
    internal int StaleAfterMs = 15_000;

    private sealed class Entry(string id, string session, string tool, long createdAt, long expiresAt)
    {
        public readonly string Id = id, Session = session, Tool = tool;
        public readonly long CreatedAt = createdAt, ExpiresAt = expiresAt;
        public readonly CancellationTokenSource Cts = new();
        public readonly object Gate = new();
        public string Status = "pending";
        public string? Decision, Reason;
        public long DecidedAt, LastPoll = createdAt;
        public Task Run = Task.CompletedTask;
    }

    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private readonly object _createGate = new();

    private static (string Status, long DecidedAt) Snap(Entry e)
    {
        lock (e.Gate) return (e.Status, e.DecidedAt);
    }

    private long Now() => _clock.GetUtcNow().ToUnixTimeMilliseconds();

    /// <summary>Registers one request. Returns the HTTP status and the body to answer with.</summary>
    public (int Status, object Body) Create(JsonElement body)
    {
        Prune();
        if (body.ValueKind != JsonValueKind.Object) return (400, new { error = "the body must be a JSON object" });
        var id = Str(body, "request_id") ?? "";
        // the id is the bridge's secret handle on its request: a random UUID, never a guessable value
        if (!Guid.TryParseExact(id, "D", out _)) return (400, new { error = "request_id must be a UUID" });
        id = id.ToLowerInvariant();
        var tool = (Str(body, "tool_name") ?? "").Trim();
        if (tool.Length is 0 or > 100) return (400, new { error = "tool_name is missing or too long" });
        var session = Str(body, "session_id") ?? "";
        var cwd = (Str(body, "cwd") ?? "").Trim();
        if (session.Length > 200 || cwd.Length > 1000) return (400, new { error = "session_id or cwd is too long" });
        JsonObject args;
        if (!body.TryGetProperty("tool_args", out var ta) || ta.ValueKind == JsonValueKind.Null) args = [];
        else if (ta.ValueKind == JsonValueKind.Object) args = (JsonObject)JsonNode.Parse(ta.GetRawText())!;
        else return (400, new { error = "tool_args must be an object" });
        var timeout = body.TryGetProperty("timeout_sec", out var ts) && ts.TryGetInt32(out var t) ? Math.Clamp(t, 10, 300) : DefaultTimeoutSec;

        var now = Now();
        // the deadline is this agent's clock, never the bridge's
        var entry = new Entry(id, session, tool, now, now + timeout * 1000L);
        // one gate for the duplicate check, the pending limit and the insert, so concurrent calls cannot pass the limit together
        lock (_createGate)
        {
            if (_entries.ContainsKey(id)) return (409, new { error = "this request_id is already used" });
            if (_entries.Values.Count(e => Snap(e).Status == "pending") >= MaxPending) return (429, new { error = "too many requests are waiting" });
            EvictOldestFinished();
            _entries.TryAdd(id, entry);
        }
        entry.Run = Task.Run(() => RunAsync(entry, ToPermissionRequest(tool, args, cwd, session), timeout));
        return (200, Status(entry));
    }

    /// <summary>The state of a request, or null when it is not known or belongs to another session.</summary>
    public object? Get(string id, string? session)
    {
        if (!_entries.TryGetValue(id.ToLowerInvariant(), out var e) || e.Session != (session ?? "")) return null;
        Interlocked.Exchange(ref e.LastPoll, Now());
        return Status(e);
    }

    /// <summary>The bridge went away: a request still pending is withdrawn from the phone and counts as denied.</summary>
    public bool Cancel(string id, string? session)
    {
        if (!_entries.TryGetValue(id.ToLowerInvariant(), out var e) || e.Session != (session ?? "")) return false;
        if (Finish(e, "denied", "denied", "cancelled")) e.Cts.Cancel();
        return true;
    }

    /// <summary>Finished requests, newest first, for the audit view. No arguments, paths or prompts.</summary>
    public IReadOnlyList<object> History() => _entries.Values.Select(e => { lock (e.Gate) return (e, e.Status, e.Decision, e.Reason, e.DecidedAt); })
        .Where(x => x.Status != "pending")
        .OrderByDescending(x => x.DecidedAt).Take(50)
        .Select(x => (object)new { request_id = x.e.Id, session_id = x.e.Session, tool_name = x.e.Tool, status = x.Status,
            decision = x.Decision, reason = x.Reason, created_at = x.e.CreatedAt, decided_at = x.DecidedAt }).ToList();

    private object Status(Entry e)
    {
        lock (e.Gate)
            return new { request_id = e.Id, status = e.Status, decision = e.Decision, reason = e.Reason, expires_at = e.ExpiresAt };
    }

    // the first transition wins; a finished request never changes again
    private bool Finish(Entry e, string status, string? decision, string? reason)
    {
        lock (e.Gate)
        {
            if (e.Status != "pending") return false;
            e.Status = status; e.Decision = decision; e.Reason = reason; e.DecidedAt = Now();
        }
        log.LogInformation("copilot approval {Id}: {Status}{Reason}", e.Id, status, reason is null ? "" : " (" + reason + ")");
        return true;
    }

    private async Task RunAsync(Entry e, JsonElement request, int timeoutSec)
    {
        try
        {
            var c = cfg.Get().Claude;
            // "skipped" is not an approval: the bridge prints nothing and Copilot CLI asks in its own window, as the other
            // agents do when the phone is off, away or the user is at the computer
            if (!c.PhoneApprovals) { approvals.Skipped(Source, "Ask on the phone is off"); Finish(e, "skipped", null, "disabled"); return; }
            if (c.OnlyWhenAway && Idle.Seconds() < 60) { approvals.Skipped(Source, "the computer is in use (Only when I am away)"); Finish(e, "skipped", null, "computer_in_use"); return; }
            if (!ApprovalStore.PhoneConnected) { approvals.Skipped(Source, "the phone is not connected"); Finish(e, "skipped", null, "no_phone"); return; }

            var ask = ClaudeHook.DecideAsync(request, cfg, approvals, sessions, e.Cts.Token, Source, null, false, timeoutSec);
            while (!ask.IsCompleted)
            {
                await Task.WhenAny(ask, Task.Delay(500));
                if (Now() - Interlocked.Read(ref e.LastPoll) > StaleAfterMs) e.Cts.Cancel();
            }
            switch (await ask)
            {
                case "allow" or "always": Finish(e, "approved", "approved", null); break;
                case "deny": Finish(e, "denied", "denied", null); break;
                default:
                    if (e.Cts.IsCancellationRequested) Finish(e, "denied", "denied", "cancelled");
                    else Finish(e, "expired", null, "timeout");
                    break;
            }
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "copilot approval {Id} failed", e.Id);
            Finish(e, "denied", "denied", "error");
        }
    }

    private void Prune()
    {
        var limit = Now() - (long)Retention.TotalMilliseconds;
        foreach (var e in _entries.Values)
        {
            var (status, decidedAt) = Snap(e);
            if (status != "pending" && decidedAt < limit && _entries.TryRemove(e.Id, out _)) e.Cts.Dispose();
        }
    }

    /// <summary>Keeps the table under <see cref="MaxEntries"/> by dropping the oldest finished requests; pending ones stay.</summary>
    private void EvictOldestFinished()
    {
        var excess = _entries.Count - (MaxEntries - 1);
        if (excess <= 0) return;
        foreach (var id in _entries.Values.Select(e => (e.Id, Snap(e))).Where(x => x.Item2.Status != "pending")
                     .OrderBy(x => x.Item2.DecidedAt).Take(excess).Select(x => x.Id).ToList())
            _entries.TryRemove(id, out _);
    }

    /// <summary>
    /// The request in the PermissionRequest shape the approval card reads (tool_name, tool_input, cwd, session_id). Copilot
    /// CLI's tools take the names and fields of the Claude Code tools they match, so the card says "Run a command" and
    /// shows the command; a tool with no match keeps its own name and counts as a high-risk write.
    /// </summary>
    internal static JsonElement ToPermissionRequest(string tool, JsonObject args, string cwd, string session)
    {
        string? Arg(string name) => args[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        var input = new JsonObject();
        string name;
        switch (tool.ToLowerInvariant())
        {
            case "bash" or "powershell":
                name = "Bash";
                input["command"] = Arg("command") ?? "";
                if (Arg("description") is { } d) input["description"] = d;
                break;
            case "edit" or "str_replace_editor":
                name = "Edit";
                input["file_path"] = Arg("path") ?? Arg("file_path") ?? "";
                if ((Arg("new_str") ?? Arg("new_string")) is { } n) input["new_string"] = n;
                break;
            case "create":
                name = "Write";
                input["file_path"] = Arg("path") ?? Arg("file_path") ?? "";
                input["content"] = Arg("file_text") ?? Arg("content") ?? "";
                break;
            case "view":
                name = "Read";
                input["file_path"] = Arg("path") ?? Arg("file_path") ?? "";
                break;
            case "web_fetch":
                name = "WebFetch";
                input["url"] = Arg("url") ?? "";
                break;
            default:
                name = tool;
                input = (JsonObject)args.DeepClone();
                break;
        }
        // a request that leaves the sandbox is shown as such: Copilot CLI asks for its own confirmation either way
        if (args["requestSandboxBypass"] is JsonValue b && b.TryGetValue<bool>(out var bypass) && bypass)
            input["description"] = "Asks to run outside the sandbox. " + ((input["description"] as JsonValue)?.ToString() ?? "");
        return JsonSerializer.SerializeToElement(new JsonObject
        {
            ["cwd"] = cwd, ["session_id"] = session, ["tool_name"] = name, ["tool_input"] = input,
        });
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Reads a request body of at most <see cref="MaxBody"/> bytes; null when it is larger or not JSON.</summary>
    public static async Task<JsonElement?> ReadBody(HttpRequest req)
    {
        if (req.ContentLength > MaxBody) return null;
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int n;
        while ((n = await req.Body.ReadAsync(buffer, req.HttpContext.RequestAborted)) > 0)
        {
            if (ms.Length + n > MaxBody) return null;
            ms.Write(buffer, 0, n);
        }
        try { using var doc = JsonDocument.Parse(ms.ToArray()); return doc.RootElement.Clone(); }
        catch (JsonException) { return null; }
    }
}
