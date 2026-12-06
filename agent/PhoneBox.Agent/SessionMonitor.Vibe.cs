using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace PhoneBox.Agent;

public sealed partial class SessionMonitor
{
    private const int VibeDiscoveryIntervalMs = 30_000;
    private const int VibeMaxSessions = 50;
    private static readonly TimeSpan VibeWindow = TimeSpan.FromHours(3);
    private static readonly TimeSpan VibeBusyWindow = TimeSpan.FromMinutes(3);

    // per unified root: when it is scanned again, and the session directories it held
    private readonly ConcurrentDictionary<string, (long Next, string[] SessionIds)> _vibeDiscovery = new(StringComparer.Ordinal);
    // per session directory: its parsed metadata, keyed on (LastWriteUtc, Length) of the source files
    private readonly ConcurrentDictionary<string, (string Stamp, bool Titles, VibeParsed Parsed)> _vibeParsed = new();

    private sealed record VibeParsed(
        string Project, string? Model, string? Effort, long? TotalTokens, long? InputTokens,
        long? OutputTokens, long? CachedInputTokens, long? ContextWindow, long Since, long StartedAt,
        string? Title, string? StatusType);

    /// <summary>
    /// Recent Mistral Vibe sessions under <paramref name="sessionLogRoot"/> (or $VIBE_HOME/logs/session, with
    /// $VIBE_HOME defaulting to ~/.vibe). Reads <c>unified/&lt;session-id&gt;/listing-summary.json</c> (with
    /// <c>meta.json</c> as a fallback) and <c>active/&lt;id&gt;.lock.json</c> for liveness. The phone gets the
    /// project folder, status, model, effort and token counters. Prompts, titles (unless shared), preview text,
    /// journal, tool results and generations are never read or copied out.
    /// </summary>
    internal IEnumerable<AgentSession> ReadVibe(string? sessionLogRoot = null, Func<int, bool>? isAlive = null,
        long? nowMs = null, bool titles = false)
    {
        var root = sessionLogRoot ?? VibeSessionRoot();
        var unifiedRoot = Path.Combine(root, "unified");
        var activeRoot = Path.Combine(root, "active");

        if (!Directory.Exists(unifiedRoot)) yield break;

        var alive = isAlive ?? Alive;
        var now = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var cutoffMs = now - (long)VibeWindow.TotalMilliseconds;
        var cutoffTime = DateTimeOffset.FromUnixTimeMilliseconds(cutoffMs).UtcDateTime;

        var candidates = DiscoverVibe(unifiedRoot, cutoffMs);

        // Build active lock map: session_id -> (pid, acquired_at)
        var locks = ReadVibeLocks(activeRoot);

        // Process newest first, capped at VibeMaxSessions
        var shown = new List<(string SessionId, DateTime UpdatedAt)>();
        foreach (var id in candidates)
        {
            try
            {
                if (id.StartsWith("child-", StringComparison.Ordinal)) continue;
                var sessionDir = Path.Combine(unifiedRoot, id);
                var summaryPath = Path.Combine(sessionDir, "listing-summary.json");
                var metaPath = Path.Combine(sessionDir, "meta.json");

                var fileInfo = new FileInfo(summaryPath);
                if (!fileInfo.Exists) fileInfo = new FileInfo(metaPath);
                if (!fileInfo.Exists) continue;

                if (fileInfo.LastWriteTimeUtc < cutoffTime) continue;

                shown.Add((id, fileInfo.LastWriteTimeUtc));
            }
            catch { }
        }

        // Sort by updatedAt descending, take max
        shown = shown.OrderByDescending(s => s.UpdatedAt).Take(VibeMaxSessions).ToList();

        // Clean cache for session directories no longer under this root's shown set
        foreach (var gone in _vibeParsed.Keys.Where(k => !shown.Any(s => k == Path.Combine(unifiedRoot, s.SessionId))).ToList())
            _vibeParsed.TryRemove(gone, out _);

        foreach (var (id, _) in shown)
        {
            AgentSession? session = null;
            try
            {
                var sessionDir = Path.Combine(unifiedRoot, id);
                var parsed = ParsedVibe(sessionDir, id, titles);
                if (parsed is null) continue;

                var lockEntry = locks.TryGetValue(id, out var lockData) ? lockData : default;
                var hasLock = lockEntry.Pid > 0;
                var lockAlive = hasLock && alive(lockEntry.Pid);
                var recent = now - parsed.Since < VibeBusyWindow.TotalMilliseconds;

                // Status: busy when the session says it is running (or says nothing, meta.json fallback) AND the
                // lock process is alive AND updatedAt is fresh
                var isBusy = (parsed.StatusType is null or "running") && lockAlive && recent;

                session = new AgentSession(
                    Id: "vibe:" + id,
                    Tool: "vibe",
                    Name: $"{parsed.Project.ToLowerInvariant()}-{VibeShortId(id)}",
                    Project: parsed.Project,
                    Status: isBusy ? "busy" : "idle",
                    WaitingFor: null,
                    Since: parsed.Since,
                    StartedAt: parsed.StartedAt,
                    Pid: lockAlive ? lockEntry.Pid : null,
                    Model: parsed.Model,
                    Effort: parsed.Effort,
                    TotalTokens: parsed.TotalTokens,
                    InputTokens: parsed.InputTokens,
                    OutputTokens: parsed.OutputTokens,
                    CachedInputTokens: parsed.CachedInputTokens,
                    ContextWindow: parsed.ContextWindow,
                    Title: parsed.Title is not null ? CleanTitle(parsed.Title) : null,
                    Heartbeat: parsed.Since,
                    Recent: recent);
            }
            catch { }
            if (session is not null) yield return session;
        }
    }

    /// <summary>Parsed metadata of one Vibe session directory, read again only when its files changed.</summary>
    private VibeParsed? ParsedVibe(string sessionDir, string id, bool titles)
    {
        var summaryPath = Path.Combine(sessionDir, "listing-summary.json");
        var metaPath = Path.Combine(sessionDir, "meta.json");

        var stamp = BuildVibeStamp(summaryPath, metaPath);
        if (stamp is null) return null;

        if (_vibeParsed.TryGetValue(sessionDir, out var cached) && cached.Stamp == stamp && cached.Titles == titles) return cached.Parsed;

        var parsed = ParseVibeSession(sessionDir, id, titles);
        if (parsed is null)
        {
            _vibeParsed.TryRemove(sessionDir, out _);
            return null;
        }

        _vibeParsed[sessionDir] = (stamp, titles, parsed);
        return parsed;
    }

    private static string? BuildVibeStamp(string summaryPath, string metaPath)
    {
        try
        {
            var parts = new List<string>();
            if (File.Exists(summaryPath))
            {
                var info = new FileInfo(summaryPath);
                parts.Add($"summary:{info.LastWriteTimeUtc.Ticks}:{info.Length}");
            }
            if (File.Exists(metaPath))
            {
                var info = new FileInfo(metaPath);
                parts.Add($"meta:{info.LastWriteTimeUtc.Ticks}:{info.Length}");
            }
            return parts.Count > 0 ? string.Join("|", parts) : null;
        }
        catch { return null; }
    }

    private VibeParsed? ParseVibeSession(string sessionDir, string id, bool titles)
    {
        var summaryPath = Path.Combine(sessionDir, "listing-summary.json");
        var metaPath = Path.Combine(sessionDir, "meta.json");

        // Try listing-summary.json first
        if (File.Exists(summaryPath))
        {
            try
            {
                using var doc = ReadSharedJsonVibe(summaryPath);
                if (doc is not null)
                {
                    var root = doc.RootElement;
                    if (root.ValueKind == JsonValueKind.Object)
                    {
                        var entry = root.TryGetProperty("entry", out var e) && e.ValueKind == JsonValueKind.Object ? e : default;
                        var sessionObj = entry.TryGetProperty("session", out var s) && s.ValueKind == JsonValueKind.Object ? s : default;
                        var metadata = entry.TryGetProperty("metadata", out var m) && m.ValueKind == JsonValueKind.Object ? m : default;

                        if (sessionObj.ValueKind != JsonValueKind.Object) return null;

                        var cwd = metadata.ValueKind == JsonValueKind.Object ? Str(metadata, "cwd") : null;
                        // the title is read only while titles are shared; with the switch off it stays unread
                        var title = titles && sessionObj.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;

                        var createdAt = sessionObj.TryGetProperty("createdAt", out var ca) && ca.ValueKind == JsonValueKind.Number && ca.TryGetInt64(out var caVal) ? caVal : 0L;
                        var updatedAt = sessionObj.TryGetProperty("updatedAt", out var ua) && ua.ValueKind == JsonValueKind.Number && ua.TryGetInt64(out var uaVal) ? uaVal : 0L;

                        var model = metadata.ValueKind == JsonValueKind.Object ? Str(metadata, "active_model") : null;
                        var effort = metadata.ValueKind == JsonValueKind.Object ? Str(metadata, "reasoning_effort") : null;
                        var statusType = sessionObj.TryGetProperty("status", out var st) && st.ValueKind == JsonValueKind.Object
                            ? Str(st, "type") : null;

                        // Extract context_window from completion_catalogue if present
                        long? contextWindow = null;
                        if (metadata.ValueKind == JsonValueKind.Object && metadata.TryGetProperty("completion_catalogue", out var cc)
                            && cc.ValueKind == JsonValueKind.String)
                        {
                            contextWindow = ParseContextWindowFromJsonString(cc.GetString());
                        }

                        var tokenUsage = sessionObj.TryGetProperty("tokenUsage", out var tu) && tu.ValueKind == JsonValueKind.Object ? tu : default;
                        var tokens = ParseVibeTokens(tokenUsage);

                        var project = VibeProject(cwd);

                        return new VibeParsed(
                            Project: project,
                            Model: SanitizeVibeLabel(model, 64),
                            Effort: SanitizeVibeLabel(effort, 16),
                            TotalTokens: tokens.TotalTokens,
                            InputTokens: tokens.InputTokens,
                            OutputTokens: tokens.OutputTokens,
                            CachedInputTokens: tokens.CachedInputTokens,
                            ContextWindow: contextWindow,
                            Since: updatedAt != 0L ? updatedAt : createdAt,
                            StartedAt: createdAt != 0L ? createdAt : updatedAt,
                            Title: title,
                            StatusType: statusType);
                    }
                }
            }
            catch { }
        }

        // Fallback to meta.json
        if (File.Exists(metaPath))
        {
            try
            {
                using var doc = ReadSharedJsonVibe(metaPath);
                if (doc is not null)
                {
                    var root = doc.RootElement;
                    if (root.ValueKind == JsonValueKind.Object)
                    {
                        var cwd = root.TryGetProperty("environment", out var env) && env.ValueKind == JsonValueKind.Object
                            ? Str(env, "working_directory") : null;
                        var config = root.TryGetProperty("config", out var cfg) && cfg.ValueKind == JsonValueKind.Object ? cfg : default;
                        var model = config.ValueKind == JsonValueKind.Object ? Str(config, "active_model") : null;
                        var modelName = config.ValueKind == JsonValueKind.Object ? Str(config, "model_name") : null;

                        // meta.json writes ISO-8601 strings, not Unix ms
                        var startTime = VibeIsoMs(root, "start_time") ?? 0L;
                        var endTime = VibeIsoMs(root, "end_time") ?? 0L;

                        var project = VibeProject(cwd);

                        return new VibeParsed(
                            Project: project,
                            Model: SanitizeVibeLabel(model ?? modelName, 64),
                            Effort: null,
                            TotalTokens: null,
                            InputTokens: null,
                            OutputTokens: null,
                            CachedInputTokens: null,
                            ContextWindow: null,
                            Since: endTime != 0L ? endTime : startTime,
                            StartedAt: startTime != 0L ? startTime : endTime,
                            Title: null,
                            StatusType: null);
                    }
                }
            }
            catch { }
        }

        return null;
    }

    private static (long? TotalTokens, long? InputTokens, long? OutputTokens, long? CachedInputTokens) ParseVibeTokens(JsonElement tokenUsage)
    {
        if (tokenUsage.ValueKind != JsonValueKind.Object) return (null, null, null, null);

        long? total = tokenUsage.TryGetProperty("totalTokens", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt64(out var tVal) ? tVal : null;
        long? input = tokenUsage.TryGetProperty("inputTokens", out var i) && i.ValueKind == JsonValueKind.Number && i.TryGetInt64(out var iVal) ? iVal : null;
        long? output = tokenUsage.TryGetProperty("outputTokens", out var o) && o.ValueKind == JsonValueKind.Number && o.TryGetInt64(out var oVal) ? oVal : null;
        long? cached = tokenUsage.TryGetProperty("cachedInputTokens", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt64(out var cVal) ? cVal : null;

        return (total, input, output, cached);
    }

    /// <summary>The session's project: the last folder of its working directory, as the other readers show it. A
    /// name with spaces or letters outside ASCII is kept; control characters are dropped and a long one is cut.</summary>
    private static string VibeProject(string? cwd)
    {
        if (string.IsNullOrWhiteSpace(cwd)) return "vibe";
        var name = Path.GetFileName(cwd.TrimEnd('\\', '/'));
        if (name is "" or "." or "..") return "vibe";
        if (name.Any(char.IsControl)) name = new string(name.Where(c => !char.IsControl(c)).ToArray());
        if (name.Length > 100) name = name[..100];
        return name.Length == 0 ? "vibe" : name;
    }

    /// <summary>The first characters of the session id, like the other tools' short names.</summary>
    private static string VibeShortId(string id) => id.Length > 6 ? id[..6] : id;

    /// <summary>meta.json timestamps are ISO-8601 strings (e.g. 2026-12-05T08:59:09.385+00:00), in Unix ms.</summary>
    private static long? VibeIsoMs(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n)) return n;
        if (v.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(v.GetString(), out var at)) return at.ToUnixTimeMilliseconds();
        return null;
    }

    private static long? ParseContextWindowFromJsonString(string? jsonString)
    {
        if (string.IsNullOrWhiteSpace(jsonString)) return null;
        try
        {
            using var doc = JsonDocument.Parse(jsonString);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("context_window", out var cw)
                && cw.ValueKind == JsonValueKind.Number
                && cw.TryGetInt64(out var val))
                return val;
        }
        catch { return null; }
        return null;
    }

    private static string? SanitizeVibeLabel(string? value, int max)
    {
        if (string.IsNullOrEmpty(value) || value.Length > max) return null;
        foreach (var c in value)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':' or '/')) return null;
        return value;
    }

    /// <summary>
    /// Discovers Vibe session directories under the unified root. Rescans at most every 30 seconds.
    /// </summary>
    private string[] DiscoverVibe(string unifiedRoot, long cutoffMs)
    {
        if (_vibeDiscovery.TryGetValue(unifiedRoot, out var cached) && Environment.TickCount64 < cached.Next)
            return cached.SessionIds;
        var cutoffTime = DateTimeOffset.FromUnixTimeMilliseconds(cutoffMs).UtcDateTime;

        var ids = new List<string>();
        try
        {
            if (Directory.Exists(unifiedRoot))
            {
                foreach (var dir in Directory.EnumerateDirectories(unifiedRoot))
                {
                    try
                    {
                        var id = Path.GetFileName(dir);
                        if (string.IsNullOrEmpty(id)) continue;

                        var summaryPath = Path.Combine(dir, "listing-summary.json");
                        var metaPath = Path.Combine(dir, "meta.json");

                        var fileInfo = new FileInfo(summaryPath);
                        if (!fileInfo.Exists) fileInfo = new FileInfo(metaPath);

                        if (fileInfo.Exists && fileInfo.LastWriteTimeUtc > cutoffTime)
                            ids.Add(id);
                    }
                    catch { }
                }
            }
        }
        catch { }

        _vibeDiscovery[unifiedRoot] = (Environment.TickCount64 + VibeDiscoveryIntervalMs, ids.ToArray());
        return ids.ToArray();
    }

    /// <summary>Reads all active lock files from the active directory.</summary>
    private Dictionary<string, (int Pid, long AcquiredAt)> ReadVibeLocks(string activeRoot)
    {
        var locks = new Dictionary<string, (int Pid, long AcquiredAt)>(StringComparer.Ordinal);
        if (!Directory.Exists(activeRoot)) return locks;

        try
        {
            foreach (var lockFile in Directory.EnumerateFiles(activeRoot, "*.lock.json"))
            {
                try
                {
                    using var doc = ReadSharedJsonVibe(lockFile);
                    if (doc is null) continue;

                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object) continue;

                    var sessionId = Str(root, "session_id");
                    var pid = root.TryGetProperty("process_id", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var pVal) ? pVal : 0;
                    // acquired_at is an ISO-8601 string in the lock file
                    var acquiredAt = VibeIsoMs(root, "acquired_at") ?? 0L;

                    if (sessionId is not null && pid > 0)
                        locks[sessionId] = (pid, acquiredAt);
                }
                catch { }
            }
        }
        catch { }

        return locks;
    }

    /// <summary>A metadata file larger than this is skipped, like Grok's cap: a runaway file must not be parsed whole.</summary>
    private const long VibeMaxJsonBytes = 4 * 1024 * 1024;

    private static JsonDocument? ReadSharedJsonVibe(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length > VibeMaxJsonBytes) return null;
            return JsonDocument.Parse(fs);
        }
        catch (JsonException) { return null; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// The Vibe session log root: $VIBE_HOME/logs/session (VIBE_HOME defaults to ~/.vibe).
    /// </summary>
    private static string VibeSessionRoot()
    {
        var vibeHome = Environment.GetEnvironmentVariable("VIBE_HOME");
        if (!string.IsNullOrWhiteSpace(vibeHome))
            return Path.Combine(vibeHome, "logs", "session");
        return Path.Combine(Home, ".vibe", "logs", "session");
    }

    /// <summary>Forget every Vibe session that was read, when the Vibe switch is turned off.</summary>
    internal void ClearVibeCache()
    {
        _vibeParsed.Clear();
        _vibeDiscovery.Clear();
    }

    /// <summary>Forget what was read from Vibe when its switch is turned off.</summary>
    internal void TrimVibeCache(IEnumerable<string> keepRoots)
    {
        var keep = new HashSet<string>(keepRoots, StringComparer.Ordinal);
        foreach (var root in _vibeDiscovery.Keys.Where(root => !keep.Contains(root)).ToArray())
        {
            if (_vibeDiscovery.TryRemove(root, out _))
            {
                // Remove all cached entries for this root
                foreach (var key in _vibeParsed.Keys.Where(k => k.StartsWith(root, StringComparison.Ordinal)).ToList())
                    _vibeParsed.TryRemove(key, out _);
            }
        }
    }
}
