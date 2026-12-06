using System.Text.Json;
using System.Text.Json.Nodes;

namespace PhoneBox.Agent;

/// <summary>
/// "Always allow" for WorkBuddy's approval cards: the phone's answer is remembered per workspace and
/// tool (<c>~/.workbuddy/phonebox-always.json</c>), and the next request that matches is allowed
/// without a card at all. Decided on the agent, never on the phone; the audit trail is the agent's own
/// log, which stays on this computer. Only tools that read this computer's own files (see
/// <see cref="IsAlwaysTool"/>) in a fully qualified workspace are ever remembered or matched: everything
/// else always asks again, also when the file was edited by hand. Whether the feature is on at all is the caller's check
/// (<see cref="WorkBuddyConfig.AlwaysAllow"/>); the settings page lists and clears the entries.
/// </summary>
public static class WorkBuddyAlways
{
    internal const int MaxEntries = 256;
    internal const string FileName = "phonebox-always.json";

    /// <summary>One remembered pair: when it was allowed, the tool, and the workspace path as WorkBuddy sent it
    /// (the key is the normalized path; this one is only for the settings page's list).</summary>
    private sealed record Entry(long AllowedAt, string Tool, string Path);

    /// <summary>One remembered pair for the settings page: the key to forget it by, the workspace path and the tool.</summary>
    public sealed record Remembered(string Key, string Path, string Tool, long AllowedAt);

    private static readonly object Gate = new();
    private static string _stamp = "";
    private static string? _cachedFile;
    private static Dictionary<string, Entry> _entries = [];

    /// <summary>Whether a request may be remembered or matched at all: a tool on <see cref="IsAlwaysTool"/> in a fully
    /// qualified workspace.</summary>
    public static bool Rememberable(string cwd, string tool) => IsAlwaysTool(tool) && WorkspaceKey(cwd) is not null;

    /// <summary>
    /// The tools an Always may cover: the ones that only read this computer's own files (and TodoWrite, WorkBuddy's own
    /// task list). Narrower than the card's read-only whitelist (<see cref="ClaudeHook.IsHighRisk"/>): WebFetch and
    /// WebSearch reach the network, and a remembered Always for them would let any later URL or query through without a
    /// card, so a prompt injected into the chat could send data out unseen. Those, the question tool, commands, writes
    /// and every MCP tool always ask. Fail-closed: a tool not named here is never remembered.
    /// </summary>
    internal static bool IsAlwaysTool(string tool) => tool is "Read" or "Glob" or "Grep" or "LS" or "TodoWrite";

    /// <summary>Whether this workspace + tool was allowed always before.</summary>
    public static bool IsAlways(string cwd, string tool, string? homeDir = null)
    {
        if (!Rememberable(cwd, tool) || StorePath(homeDir) is not { } file) return false;
        var key = Key(cwd, tool)!;
        lock (Gate)
        {
            // a file that changed and cannot be read now is no answer: the old entries may include a forgotten one
            return Load(file) && _entries.ContainsKey(key);
        }
    }

    /// <summary>Remembers the workspace + tool the phone allowed always, for the next request. Returns false when
    /// nothing was remembered: a request that may not be, a file that could not be read (an existing file is never
    /// replaced by one that lost its entries), or one that could not be written.</summary>
    public static bool Remember(string cwd, string tool, string? homeDir = null)
    {
        if (!Rememberable(cwd, tool) || StorePath(homeDir) is not { } file) return false;
        var key = Key(cwd, tool)!;
        lock (Gate)
        {
            if (!Load(file)) return false;
            _entries[key] = new Entry(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), tool, cwd);
            Trim(_entries);
            return Write(file);
        }
    }

    /// <summary>Everything remembered, newest first, for the settings page.</summary>
    public static IReadOnlyList<Remembered> All(string? homeDir = null) => TryAll(homeDir) ?? [];

    /// <summary>Everything remembered, newest first; null when the file is there but cannot be read, so the settings
    /// page can say so instead of showing an empty list.</summary>
    internal static IReadOnlyList<Remembered>? TryAll(string? homeDir = null)
    {
        if (StorePath(homeDir) is not { } file) return [];
        lock (Gate)
        {
            if (!Load(file)) return null;
            return _entries.OrderByDescending(e => e.Value.AllowedAt)
                .Select(e => new Remembered(e.Key, e.Value.Path, e.Value.Tool, e.Value.AllowedAt)).ToList();
        }
    }

    /// <summary>Forgets one remembered pair by its key (see <see cref="All"/>). True once it is not in the file: also
    /// for a key that was not there; false when the file could not be read or changed.</summary>
    public static bool Forget(string key, string? homeDir = null)
    {
        if (StorePath(homeDir) is not { } file) return true;
        lock (Gate)
        {
            if (!Load(file)) return false;
            if (!_entries.Remove(key)) return true;
            return _entries.Count == 0 ? Delete(file) : Write(file);
        }
    }

    /// <summary>Forgets everything: the file is deleted. Returns false only when it could not be deleted.</summary>
    public static bool Clear(string? homeDir = null)
    {
        if (StorePath(homeDir) is not { } file) return true;
        lock (Gate)
        {
            _entries = [];
            return Delete(file);
        }
    }

    /// <summary>The settings page's list (GET /api/workbuddy/always, local only): each pair with the workspace's name as
    /// the panel shows it (WorkBuddy's own name for it, otherwise the folder name) and its full path. Null when the file
    /// cannot be read: the route answers with an error, and the page shows one.</summary>
    public static object? ForSettings(string? homeDir = null) => TryAll(homeDir) is { } all ? new
    {
        entries = all.Select(e => new
        {
            key = e.Key, name = ClaudeHook.ProjectName(e.Path, homeDir), path = e.Path, tool = e.Tool, allowedAt = e.AllowedAt,
        }),
    } : null;

    /// <summary>The settings page's Forget (one pair, by its key) and Forget all (no key) for DELETE
    /// /api/workbuddy/always, local only. False when the file could not be read or changed; a key that is not there
    /// (already forgotten) is fine.</summary>
    public static bool ForgetFromSettings(string? key, string? homeDir = null) =>
        key is null ? Clear(homeDir) : Forget(key, homeDir);

    // the stamp cache like WorkBuddyNames.Load: the hook runs on every permission request, so the file is re-read only
    // when it changed. Called under the gate. False when the file is there but could not be read (locked, no access):
    // the entries then stay as they were for the same file and are empty for another, and nothing is written over it.
    private static bool Load(string file)
    {
        var info = new FileInfo(file);
        var stamp = info.Exists ? info.LastWriteTimeUtc.Ticks + "|" + info.Length : "-";
        if (stamp == _stamp && file == _cachedFile) return true;
        var entries = Read(file, out var settled);
        if (!settled)
        {
            if (file != _cachedFile) { _entries = []; _cachedFile = null; _stamp = ""; }
            return false;
        }
        _entries = entries;
        _cachedFile = file;
        _stamp = stamp;
        return true;
    }

    private static Dictionary<string, Entry> Read(string file, out bool settled)
    {
        settled = true;
        string text;
        try { text = File.ReadAllText(file); }
        // no file yet is the ordinary case: nothing remembered, and a definite answer
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return []; }
        // locked or not readable: not an answer, so the next request tries again and no Remember writes over it
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { settled = false; return []; }
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return [];
            foreach (var e in doc.RootElement.EnumerateObject())
            {
                if (e.Value.ValueKind != JsonValueKind.Object
                    || Str(e.Value, "tool") is not { Length: > 0 } tool
                    || !e.Value.TryGetProperty("allowedAt", out var at)
                    || at.ValueKind != JsonValueKind.Number || !at.TryGetInt64(out var ts)) continue;
                var path = Str(e.Value, "path") is { Length: > 0 } p ? p : e.Name[..Math.Max(0, e.Name.LastIndexOf('|'))];
                // an entry edited by hand counts only when it is one this class would have written: the key must be
                // the one its own path and tool give, and the tool a read-only one
                if (!Rememberable(path, tool) || Key(path, tool) != e.Name) continue;
                entries[e.Name] = new Entry(ts, tool, path);
            }
        }
        // a broken file reads as empty, and is replaced by the next Remember
        catch (JsonException) { return []; }
        Trim(entries);
        return entries;
    }

    // the cap holds for a file written elsewhere too: the newest entries stay
    private static void Trim(Dictionary<string, Entry> entries)
    {
        if (entries.Count <= MaxEntries) return;
        foreach (var key in entries.OrderBy(e => e.Value.AllowedAt).Take(entries.Count - MaxEntries).Select(e => e.Key).ToList())
            entries.Remove(key);
    }

    // Written to a temporary file next to it (owner-only on macOS and Linux) and moved over the old one, so a write that
    // stops half-way never leaves a truncated file. Called under the gate. False when it could not be written: the cache
    // is then dropped, so what counts is what the file still says.
    private static bool Write(string file)
    {
        var tmp = file + ".tmp";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
            var obj = new JsonObject();
            foreach (var (key, e) in _entries)
                obj[key] = new JsonObject { ["allowedAt"] = e.AllowedAt, ["tool"] = e.Tool, ["path"] = e.Path };
            AppPaths.WriteAllTextPrivate(tmp, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, file, overwrite: true);
            // the next read loads the file again rather than trusting what was written: an edit that lands between the
            // move and a stamp taken here would otherwise keep a revoked pair alive under the edited file's stamp
            _cachedFile = null;
            _stamp = "";
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(tmp); } catch (Exception d) when (d is IOException or UnauthorizedAccessException) { }
            _cachedFile = null;
            _stamp = "";
            _entries = [];
            return false;
        }
    }

    // Called under the gate. The cache is reset either way, so a failed delete is read from the file again.
    private static bool Delete(string file)
    {
        _cachedFile = null;
        _stamp = "";
        try { File.Delete(file); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static string? StorePath(string? homeDir)
    {
        var home = homeDir ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length == 0 ? null : System.IO.Path.Combine(home, ".workbuddy", FileName);
    }

    /// <summary>
    /// The workspace part of a key: the full path, with "." and ".." segments resolved and no trailing separator, so
    /// only spellings of the same folder match. Windows paths compare with forward slashes and without case, as NTFS
    /// does. macOS and Linux paths keep their case (a volume can be case-sensitive), their spaces and their
    /// backslashes, which are ordinary characters in a name there: a spelling that differs only in those asks again
    /// rather than matching another folder. Null for a path that is not fully qualified (a relative "." would match
    /// every workspace) and for the root of a file system.
    /// </summary>
    internal static string? WorkspaceKey(string? cwd)
    {
        if (string.IsNullOrWhiteSpace(cwd)) return null;
        string full;
        try
        {
            if (!System.IO.Path.IsPathFullyQualified(cwd)) return null;
            full = System.IO.Path.GetFullPath(cwd);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        if (OperatingSystem.IsWindows()) full = full.Replace('\\', '/');
        full = full.TrimEnd('/');
        // "C:" or "": a whole drive is never one workspace
        if (full.Length == 0 || full.EndsWith(':')) return null;
        return OperatingSystem.IsWindows() ? full.ToLowerInvariant() : full;
    }

    /// <summary>The key one request matches by: the workspace key and the tool name (null when it has none).</summary>
    internal static string? Key(string cwd, string tool) => WorkspaceKey(cwd) is { } w ? w + "|" + tool : null;

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
