using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// WorkBuddy answers the same PermissionRequest hook Claude Code does, but keeps its sessions in ~/.workbuddy, so
/// <see cref="SessionMonitor"/> has no live session to take a name from and the approval card would show the folder
/// name ("2026-11-16-08-55-00"). WorkBuddy stores the name you gave each workspace in
/// .workbuddy/workspace-display-names.json; reading that keeps the card on "Quarterly report" instead.
/// </summary>
public static class WorkBuddyNames
{
    private static readonly object Gate = new();
    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();
    private static string _stamp = "";
    private static string? _cachedFile;
    private static IReadOnlyDictionary<string, string> _names = Empty;

    /// <summary>The display name of a WorkBuddy workspace, or null when WorkBuddy is not installed or has no name for it.</summary>
    public static string? For(string? cwd, string? homeDir = null)
    {
        if (string.IsNullOrWhiteSpace(cwd)) return null;
        return Load(homeDir).TryGetValue(Normalize(cwd), out var name) && name.Length > 0 ? name : null;
    }

    /// <summary>WorkBuddy keys its map with lowercase forward slashes, so every lookup and key goes through this.</summary>
    internal static string Normalize(string path) => path.Replace('\\', '/').TrimEnd('/').ToLowerInvariant();

    private static IReadOnlyDictionary<string, string> Load(string? homeDir)
    {
        var home = homeDir ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length == 0) return Empty;
        var file = Path.Combine(home, ".workbuddy", "workspace-display-names.json");
        // The hook runs on every permission request, so the file is only re-read when it actually changed. The path is
        // part of the stamp: two homes can hold files of the same age and size.
        var info = new FileInfo(file);
        var stamp = file + "|" + (info.Exists ? info.LastWriteTimeUtc.Ticks + "|" + info.Length : "-");
        lock (Gate)
        {
            if (stamp == _stamp) return _names;
            var names = Read(file, out var settled);
            // A read that failed is not a refresh: the old names stay and the next request tries again. Storing the
            // stamp here would keep the folder fallback until something happened to touch the file.
            if (!settled) return file == _cachedFile ? _names : Empty;
            _cachedFile = file;
            _stamp = stamp;
            _names = names;
            return names;
        }
    }

    private static IReadOnlyDictionary<string, string> Read(string file, out bool settled)
    {
        settled = true;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("workspaces", out var workspaces)
                || workspaces.ValueKind != JsonValueKind.Object) return Empty;
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var workspace in workspaces.EnumerateObject())
            {
                if (workspace.Value.ValueKind != JsonValueKind.Object) continue;
                var name = Str(workspace.Value, "displayName");
                if (string.IsNullOrWhiteSpace(name)) continue;
                names[Normalize(workspace.Name)] = name;
                // the entry carries the real path as well: use it in case the key is ever encoded differently
                if (Str(workspace.Value, "path") is { Length: > 0 } path) names[Normalize(path)] = name;
            }
            return names;
        }
        // No WorkBuddy, or no file yet: that is a definite answer, and the card falls back to the folder name.
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return Empty; }
        catch { settled = false; return Empty; }   // locked or half-written: try again on the next request
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <summary>One step in a WorkBuddy chat's task list: its name and current status.</summary>
/// <param name="Subject">The step's title, or null when titles are not shared.</param>
/// <param name="Status">pending | in_progress | completed</param>
public readonly record struct WorkBuddyStep(string? Subject, string Status);

/// <summary>How far a WorkBuddy chat's own task list has got: completed, total, the step running now,
/// and the full list of steps for detail display.</summary>
/// <param name="Current">The running step's subject, or null when titles are not shared (or no step has one). The
/// count stays either way: "3/7" is a number and says nothing about what the work is.</param>
/// <param name="Steps">Every step's subject and status, capped at 50 entries. Empty when titles are not shared.
/// The phone expands this into a checklist.</param>
public readonly record struct WorkBuddyProgress(int Done, int Total, string? Current, IReadOnlyList<WorkBuddyStep> Steps)
{
    public WorkBuddyProgress(int Done, int Total, string? Current) : this(Done, Total, Current, []) { }
}

/// <summary>
/// WorkBuddy writes each chat's task list to ~/.workbuddy/tasks/&lt;sessionId&gt;/&lt;n&gt;.json, one task per file, so the
/// phone can show how far the chat got without asking WorkBuddy for anything. Each file is parsed as a whole, but
/// only the subject and the status are kept or sent: the description holds whatever the chat wrote into it — often
/// long, sometimes private — and is parsed but not kept or sent.
/// </summary>
public static class WorkBuddyTasks
{
    private const int MaxSubject = 40;

    // WorkFeed.Build runs every two seconds, and a step file is a few hundred bytes: one several times larger is some
    // other shape (or a file caught mid-write with a long description inlined) and buying a count from it is not worth
    // the parse. 256 KB is far above any real list and far below anything that could stall a frame.
    private const long MaxStepBytes = 256 * 1024;
    // A chat's list is a handful of steps; a folder holding thousands means something else is filing JSON here. The
    // cap keeps one such folder from costing every other chat's progress its turn on the two-second clock.
    private const int MaxStepFiles = 200;
    // The full step list sent to the phone: a chat rarely has more than a dozen steps, and this cap keeps a runaway
    // folder from flooding the progress payload.
    private const int MaxStepsInList = 50;
    private static readonly object Gate = new();

    // The team lookup runs on every state refresh, and a team's lead session never changes; the stamp makes a
    // change on disk (a new team, an edited config) the only reason to walk ~/.workbuddy/teams again.
    private static readonly Dictionary<string, (string Stamp, Dictionary<string, string> Map)> TeamCache = new();

    // WorkFeed.Build walks every chat's list every two seconds and a chat with a plan answers the same "3/7" each
    // time, so a parsed list is held until something on disk moves. Keyed by the folder rather than the session id:
    // a team's list is one folder that several chats ask about, and the folder is what a cache has to invalidate on.
    private static readonly Dictionary<string, TaskEntry> TaskCache = new(StringComparer.Ordinal);

    // A home holds one list per chat that ever used one; five hundred folders is a runaway rather than a history. The
    // oldest entry is dropped rather than the whole map — emptying it would make the next frame re-parse every list it
    // had, which is worse than never having cached them.
    private const int MaxCachedLists = 512;

    // Insertion order for that eviction, with the stamp the entry was written under: a folder re-read queues again,
    // and the old stamp is what keeps the second eviction from dropping the fresh entry.
    private static readonly Queue<(string Dir, string Stamp)> TaskOrder = new();

    private readonly record struct TaskEntry(string Stamp, WorkBuddyProgress? Value);

    /// <summary>The chat's task progress, or null when the chat has no task list or it holds no task this can read.
    /// <paramref name="titles"/> decides whether the running step's subject is carried: with it off the counts are
    /// still read and returned, because "3/7" needs the files and names nothing.</summary>
    public static WorkBuddyProgress? For(string? sessionId, string? homeDir = null, bool titles = false, bool steps = false)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return null;
        var home = homeDir ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length == 0) return null;
        // the id comes from a status file and becomes a path segment here: an id that could climb out of
        // ~/.workbuddy/tasks is refused rather than cleaned up, because a "fixed up" id would list someone else's
        // tasks as this chat's. The team name used below needs no check: it is a folder name an enumeration returned.
        if (!WorkBuddyIds.Usable(sessionId)) return null;

        if (ListOf(home, sessionId) is not { } progress) return null;
        // The steps and subject are kept in the cache beside the counts so that flipping a switch costs no
        // re-parse; they are dropped here, the one place the value leaves for the phone. The step list goes only
        // when the row draws it (progressDetail compact or full, <paramref name="steps"/>): with it off the phone
        // gets what it got before, the count and the running step. Without the names switch the list keeps each
        // step's state and loses its subject, which is the part written in the chat.
        var list = !steps ? [] : titles ? progress.Steps : progress.Steps.Select(st => st with { Subject = null }).ToList();
        return progress with { Current = titles ? progress.Current : null, Steps = list };
    }

    /// <summary>
    /// The chat's list, filled in with its own folder or the one its team is filed under. No folder either way is the
    /// ordinary answer — most chats never write a list — and it is also the moment a cached list for that folder, if
    /// one is left over from before the folder was removed, has to go.
    /// </summary>
    private static WorkBuddyProgress? ListOf(string home, string sessionId)
    {
        var own = Path.Combine(home, ".workbuddy", "tasks", sessionId);
        if (Directory.Exists(own)) return From(own);
        // A chat that runs as a team is filed under the team's name rather than its own session id, so looking only by
        // session id would leave every team chat — the case that most needs a progress line — blank. The session id
        // wins when both exist: it is the chat's own list, and a team name is shared by every chat in that team.
        if (!Teams(home).TryGetValue(sessionId, out var team)) { Drop(own); return null; }
        var shared = Path.Combine(home, ".workbuddy", "tasks", team);
        if (Directory.Exists(shared)) return From(shared);
        Drop(shared);
        return null;
    }

    /// <summary>
    /// The list filed in <paramref name="dir"/>, from the cache while its stamp holds. Every chat's folder is walked on
    /// every frame, so without this a chat with six steps cost six reads and six JSON parses twice a second, for an
    /// answer that had not moved since the last step was ticked off.
    /// </summary>
    private static WorkBuddyProgress? From(string dir)
    {
        FileInfo[] files;
        // a folder removed between the check and the listing is that same "no list yet", not an error for the caller
        try { files = new DirectoryInfo(dir).GetFiles("*.json"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            Drop(dir);
            return null;
        }
        // Sorted before the cap is applied: GetFiles returns them in whatever order the file system hands them over,
        // so an unsorted truncation would count a different 200 on every frame and the row's "3/7" would jitter.
        // Numeric order, not text order: the files are numbered "1", "2", …, and compared as text
        // "10" comes before "2", so a long list would draw out of order and a folder past the
        // file cap would keep the wrong steps.
        Array.Sort(files, static (a, b) =>
        {
            var an = a.Name;
            var bn = b.Name;
            // a name holds one digit run each side of any other characters; numbers without a
            // shared prefix compare by length first, so "10" sorts after "9"
            var i = 0;
            var j = 0;
            while (i < an.Length && j < bn.Length)
            {
                var (ad, bd) = (char.IsDigit(an[i]), char.IsDigit(bn[j]));
                if (ad && bd)
                {
                    var i0 = i;
                    var j0 = j;
                    while (i < an.Length && char.IsDigit(an[i])) i++;
                    while (j < bn.Length && char.IsDigit(bn[j])) j++;
                    // leading zeros are treated as text would: longer run is the larger number
                    // ("007" vs "8"), unless the same length, where ordinal on the run decides
                    var ai = i - i0;
                    var bj = j - j0;
                    if (ai != bj) return ai - bj;
                    var c = string.CompareOrdinal(an, i0, bn, j0, ai);
                    if (c != 0) return c;
                }
                else
                {
                    var c = string.CompareOrdinal(an[i].ToString(), bn[j].ToString());
                    if (c != 0) return c;
                    i++;
                    j++;
                }
            }
            return (an.Length - i) - (bn.Length - j);
        });
        if (files.Length > MaxStepFiles) Array.Resize(ref files, MaxStepFiles);

        var stamp = StampOf(dir, files);
        lock (Gate)
        {
            if (TaskCache.TryGetValue(dir, out var hit) && hit.Stamp == stamp) return hit.Value;
            var progress = Read(files, out var settled);
            // A locked file can become readable without its time or length moving, so that read is not remembered:
            // the next frame tries again. Text that does not parse is a different thing — the same bytes fail the
            // same way until something writes the file — and waiting for that is what the stamp already does.
            if (settled) Remember(dir, stamp, progress);
            return progress;
        }
    }

    /// <summary>
    /// Counts the steps of one folder, and reports whether every file it saw was answered for. Called under
    /// <see cref="Gate"/>: the cache is filled from this and two threads parsing the same folder would be wasted work.
    /// </summary>
    private static WorkBuddyProgress? Read(FileInfo[] files, out bool settled)
    {
        settled = true;
        var done = 0;
        var total = 0;
        string? current = null;
        var currentAt = long.MinValue;
        var steps = new List<WorkBuddyStep>();
        foreach (var file in files)
        {
            // the size is the cap on what gets parsed: a file over it is skipped unread rather than counted wrong
            if (file.Length > MaxStepBytes) continue;
            byte[] bytes;
            try { bytes = File.ReadAllBytes(file.FullName); }
            // gone between the listing and now: this read is short by one, and the next listing will not have it
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { continue; }
            // one half-written or locked file must not cost the phone the rest of the list
            catch { settled = false; continue; }
            // and one whose bytes are not a document is that file's own problem, not the list's
            JsonDocument doc;
            try { doc = JsonDocument.Parse(bytes); }
            catch (JsonException) { continue; }
            using (doc)
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object) continue;
                var status = Str(doc.RootElement, "status");
                // a word outside the three known states describes nothing on its own, so the task is left out
                // rather than counted under a state it may not be in
                if (status is not ("pending" or "in_progress" or "completed")) continue;
                total++;
                if (status == "completed") done++;
                // a list can hold more than one step in progress, and the file order says nothing; the one touched
                // last is the step the chat is on now, and a step with no subject leaves nothing to name. The subject
                // is kept whether or not the switch is on — it picks the step, and holding it here is what makes the
                // switch cost nothing but a field — but <see cref="For"/> is where it is dropped.
                else if (status == "in_progress" && Str(doc.RootElement, "subject") is { Length: > 0 } subject
                    && Num(doc.RootElement, "updatedAt") is var at && at > currentAt)
                {
                    currentAt = at;
                    current = Clip(subject);
                }
                // Collect the step for the phone's detail view. Clipped subject like the current step.
                if (steps.Count < MaxStepsInList)
                    steps.Add(new WorkBuddyStep(Clip(Str(doc.RootElement, "subject")), status));
            }
        }
        // an empty list is not "0 of 0 done": there is no denominator the phone could draw, so say nothing instead
        return total == 0 ? null : new WorkBuddyProgress(done, total, current, steps.AsReadOnly());
    }

    /// <summary>
    /// What the list would change with: the folder's own time, plus every step file's name, time and length. The names
    /// are in it because a file added or removed moves nothing else readable here; the lengths are in it because a
    /// coarse clock can land a write and the read that followed it in the same tick, and a length that differs is the
    /// only thing left that tells them apart. Stamping the folder alone is what once answered "4 steps" with "1" on a
    /// CI run over win-arm64.
    /// </summary>
    private static string StampOf(string dir, FileInfo[] files)
    {
        var parts = new List<string>(files.Length + 1) { new DirectoryInfo(dir).LastWriteTimeUtc.Ticks.ToString() };
        foreach (var file in files) parts.Add(file.Name + ":" + file.LastWriteTimeUtc.Ticks + "." + file.Length);
        return string.Join('|', parts);
    }

    /// <summary>Called under <see cref="Gate"/>.</summary>
    private static void Remember(string dir, string stamp, WorkBuddyProgress? value)
    {
        if (!TaskCache.ContainsKey(dir)) Evict();
        TaskCache[dir] = new TaskEntry(stamp, value);
        TaskOrder.Enqueue((dir, stamp));
        // A chat whose plan is rewritten all day queues a slot per rewrite while the cache itself stays small, so the
        // slots of entries that have since been re-read are pruned here rather than kept.
        if (TaskOrder.Count > MaxCachedLists * 4) Prune();
    }

    /// <summary>The folder is gone, so its answer must not outlive it. Called for each path the chat could have been
    /// filed under, since a list that was removed would otherwise keep answering with what it used to hold.</summary>
    private static void Drop(string dir)
    {
        lock (Gate) TaskCache.Remove(dir);
    }

    /// <summary>Drops the oldest entry until there is room for one more. Called under <see cref="Gate"/>.</summary>
    private static void Evict()
    {
        while (TaskCache.Count >= MaxCachedLists && TaskOrder.TryDequeue(out var old))
        {
            // an entry re-read since it was queued carries a newer stamp, and its own queue slot is still behind this
            // one: dropping it here would lose a fresh parse, so only the stale stamp is removed
            if (TaskCache.TryGetValue(old.Dir, out var hit) && hit.Stamp == old.Stamp) TaskCache.Remove(old.Dir);
        }
    }

    /// <summary>Rebuilds <see cref="TaskOrder"/> from the live entries, newest last, so it cannot grow past what the
    /// cache holds. Called under <see cref="Gate"/> when it has drifted.</summary>
    private static void Prune()
    {
        var live = TaskOrder.Where(o => TaskCache.TryGetValue(o.Dir, out var hit) && hit.Stamp == o.Stamp).ToList();
        TaskOrder.Clear();
        foreach (var slot in live) TaskOrder.Enqueue(slot);
    }

    private static string? Clip(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject)) return null;
        return subject.Length > MaxSubject ? subject[..MaxSubject] + "…" : subject;
    }

    /// <summary>Which team each lead session belongs to, read from ~/.workbuddy/teams/&lt;name&gt;/config.json.</summary>
    private static Dictionary<string, string> Teams(string home)
    {
        var root = Path.Combine(home, ".workbuddy", "teams");
        // never having made a team is the ordinary case, and it has to cost one stat rather than a folder walk
        var stamp = Stamp(root);
        lock (Gate)
        {
            if (TeamCache.TryGetValue(home, out var hit) && hit.Stamp == stamp) return hit.Map;
            var map = ReadTeams(root, out var settled, out var unread);
            // A config that could not be opened leaves its team out of this read, and a lock can clear without the
            // file's time or length moving, so a stamp written now would keep the chat without its tasks until
            // something unrelated touched those files. An unsettled read is therefore not cached at all: the teams it
            // did read are returned for this call (a newly added team must show up even while a neighbour is broken),
            // the previous entry supplies only the teams whose own config could not be read (or all of them when the
            // folder itself could not be listed), so a team deleted since is not brought back by a neighbour's lock,
            // and the next call reads again and can settle. A config that merely holds text no one can parse is a
            // settled read: see ReadTeams.
            if (settled)
            {
                TeamCache[home] = (stamp, map);
                return map;
            }
            if (TeamCache.TryGetValue(home, out var known))
                foreach (var (lead, team) in known.Map)
                    if (unread is null || unread.Contains(team)) map.TryAdd(lead, team);
            return map;
        }
    }

    // A team an agent runs is one folder per team; a teams folder with hundreds is someone else's data or a broken
    // sync. The cap bounds one frame's walk rather than discovering which of them matter.
    private const int MaxTeamFolders = 200;
    // A team's config holds a name and one session id — a couple of hundred bytes. 64 KB is three hundred times that,
    // so no real config is refused, and a file that size is something else wearing the name: reading it every frame
    // to find it is not a team is the cost this avoids.
    private const long MaxTeamConfigBytes = 64 * 1024;

    /// <param name="unread">The team folders whose config could not be read this time, or null when the teams folder
    /// itself could not be listed (nothing is known about any team then).</param>
    private static Dictionary<string, string> ReadTeams(string root, out bool settled, out HashSet<string>? unread)
    {
        settled = true;
        unread = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var teams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string[] dirs;
        try { dirs = Directory.GetDirectories(root); }
        // no teams folder at all means "no team list": a definite answer, worth caching
        catch (DirectoryNotFoundException) { return teams; }
        // a folder this user cannot list right now says nothing about the teams inside it, so it is not an answer
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { settled = false; unread = null; return teams; }
        // the listing is capped, not the result: the extra folders are simply not looked at this time round. Sorted
        // first so the same teams answer on every frame rather than whichever ones the file system listed first.
        Array.Sort(dirs, StringComparer.Ordinal);
        if (dirs.Length > MaxTeamFolders) Array.Resize(ref dirs, MaxTeamFolders);
        foreach (var dir in dirs)
        {
            // one unreadable team must not hide the others: a chat else keeps showing nothing because a
            // neighbouring team's config is half-written
            try
            {
                var file = new FileInfo(Path.Combine(dir, "config.json"));
                // A config this large is not one WorkBuddy wrote, so there is no team here to miss and no reason to
                // come back: it is skipped the same way an oversized step file is.
                if (!file.Exists || file.Length > MaxTeamConfigBytes) continue;
                using var doc = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
                if (doc.RootElement.ValueKind != JsonValueKind.Object) continue;
                if (Str(doc.RootElement, "leadSessionId") is not { Length: > 0 } lead) continue;
                // the folder name is what WorkBuddy named the task folder after; the config's own "name" can differ
                teams[lead] = Path.GetFileName(dir);
            }
            // Bytes that are not a document fail the same way until something writes the file, and that write moves
            // the stamp — so this team is missing from the map and the map is still the final answer for these bytes.
            // Calling it unsettled instead is what once made a single permanently broken config re-parse every other
            // team's config on every frame, forever.
            catch (JsonException) { continue; }
            // A locked file, one this user cannot open, or one another program is midway through writing: a lock can
            // clear without the time or length moving, so the caller must not cache the map as final
            catch { settled = false; unread.Add(Path.GetFileName(dir)); continue; }
        }
        return teams;
    }

    /// <summary>
    /// Changes whenever the team list could have changed: the folder's own write time, plus each config's, since a
    /// file edited inside an old folder moves neither the folder nor its siblings. Sorted and capped exactly as
    /// <see cref="ReadTeams"/> caps its walk, or the stamp would describe a different set of folders than the map it
    /// is meant to guard and would differ between two frames with nothing changed on disk.
    /// </summary>
    private static string Stamp(string root)
    {
        var info = new DirectoryInfo(root);
        if (!info.Exists) return "-";
        string[] dirs;
        try { dirs = Directory.GetDirectories(root); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return info.LastWriteTimeUtc.Ticks + "|?"; }
        Array.Sort(dirs, StringComparer.Ordinal);
        if (dirs.Length > MaxTeamFolders) Array.Resize(ref dirs, MaxTeamFolders);
        var parts = new List<string>(dirs.Length + 1) { info.LastWriteTimeUtc.Ticks.ToString() };
        foreach (var dir in dirs)
        {
            var config = new FileInfo(Path.Combine(dir, "config.json"));
            parts.Add(config.Exists ? config.LastWriteTimeUtc.Ticks + "." + config.Length : "-");
        }
        return string.Join('|', parts);
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>A millisecond stamp; a list written before this field existed counts as the oldest there is.</summary>
    private static long Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
}

/// <summary>
/// One rule for the id a status file supplies before it becomes a path segment anywhere under ~/.workbuddy. An id
/// that is a separator, a traversal, a drive, or any character the file system refuses in a name is turned away
/// rather than cleaned up: a "fixed up" id would silently read a different chat's file. NUL matters most: it is a
/// valid JSON string, but Path.Combine carries it into the path and FileInfo throws ArgumentException, which used
/// to end /api/stream on every reconnect. "." reads the tasks folder itself as a step list, so it goes too.
/// Windows strips trailing dots and spaces from a path before it is opened, so an id like "fixture." or "fixture "
/// would name a different chat's folder (and "..." or ". " would read the tasks folder itself the way "." does);
/// those go too, on every platform, so the answer is not the Windows rule carried by a Linux quirk.
/// </summary>
internal static class WorkBuddyIds
{
    internal static bool Usable(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id is "." or "..") return false;
        // GetInvalidFileNameChars covers each platform's own forbiddens (on Windows: NUL, the control characters,
        // and / \ : * ? " < > |); the explicit set keeps the answer the same on every platform the agent runs on.
        if (id.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|', '\0']) >= 0) return false;
        // a trailing dot or space is a Windows quirk that turns into a different name there and a valid one elsewhere;
        // refusing it everywhere keeps the path the caller intended
        if (id[^1] is '.' or ' ') return false;
        return id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }
}
