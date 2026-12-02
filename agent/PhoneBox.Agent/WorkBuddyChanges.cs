using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// WorkBuddy records what a turn changed in ~/.workbuddy/changes-index/&lt;conversationId&gt;.json, one entry per
/// request, so a finished chat can say what it did instead of only that it finished. The conversation id is the
/// session id the status files carry (checked against real files). A recorded file's path is the full path on this
/// computer and names the user's home folder, so only the file's own name is read out: the rest never leaves here.
/// Diff text is parsed but not kept or sent — a count says what happened, the text of someone's work does not belong on a phone.
/// </summary>
public static class WorkBuddyChanges
{
    private static readonly object Gate = new();

    // WorkFeed.Build runs every two seconds and a record only changes when a turn ends, so a parsed record is held
    // until its file's own write time moves. Keyed by path rather than by conversation id: the id is the file's last
    // segment anyway, and the path is what the cache has to invalidate on.
    private static readonly Dictionary<string, Cached> Cache = new(StringComparer.Ordinal);

    // The records carry diff text and the tool's own summary sentence, both parsed but not kept or sent, but they still
    // have to be walked past to reach the counts: real records are up to 490 KB, and 4 MB is eight times the largest
    // one seen — far above any record the counts live in, and low enough that a pathological file costs a stat, not a
    // parse on every frame.
    private const long MaxRecordBytes = 4 * 1024 * 1024;
    // A record can list thousands of names, and every one of them rides along in every work frame while the panel
    // only ever shows eight behind the tap. The counts stay exact — only the list sent to the phone is capped.
    private const int MaxNames = 50;
    // A home holds one record per chat it ever ran; a thousand chat folders is not one machine's history, it is a
    // runaway. The oldest entry is dropped rather than the whole map: emptying the cache would make the very next
    // frame re-parse every record it had, which is worse than never having cached them.
    private const int MaxCachedRecords = 512;

    // Insertion order for that eviction, with the stamp the entry was written under: a path cached twice queues twice,
    // and the stale stamp is what keeps the second eviction from dropping the fresh entry.
    private static readonly Queue<(string Path, long Ticks)> Order = new();

    private readonly record struct Cached(long Ticks, long Length, WorkChangeSummary? Value);

    /// <summary>The latest change of this conversation, or null when it changed nothing (or has no record yet).
    /// <paramref name="titles"/> decides whether the file names are carried: with it off the counts still answer, so
    /// the row reads "3 files · +127 −40" and simply has no list to open.</summary>
    public static WorkChangeSummary? Latest(string? sessionId, string? homeDir = null, bool titles = false)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return null;
        var home = homeDir ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length == 0) return null;
        // the id becomes part of a path: anything that could climb out of the folder — or that the file system
        // refuses in a name, NUL included — is refused rather than sanitised, because a "fixed up" id would
        // silently read someone else's record and an uncaught ArgumentException would end the live stream
        if (!WorkBuddyIds.Usable(sessionId)) return null;
        var path = Path.Combine(home, ".workbuddy", "changes-index", sessionId + ".json");
        var summary = Read(path);
        if (summary is null) return null;
        return titles ? summary : summary with { Names = [] };
    }

    /// <summary>
    /// The parsed newest entry of <paramref name="path"/>, or null when there is nothing to read. The file is parsed
    /// only when its write time or length has moved since the last read: one record can hold a long turn's diff text,
    /// and walking it again every two seconds to answer with the same two numbers is what the cache is for.
    /// </summary>
    private static WorkChangeSummary? Read(string path)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(path);
            if (!info.Exists)
            {
                // the record was cleaned up: drop the entry so a later file of the same name is read afresh. The queue
                // slot is left alone; Evict and Prune both ignore a slot whose entry is gone.
                lock (Gate) Cache.Remove(path);
                return null;
            }
            // above the cap the counts are not worth the walk; the row simply shows no summary for this turn
            if (info.Length > MaxRecordBytes) return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }

        var ticks = info.LastWriteTimeUtc.Ticks;
        var length = info.Length;
        lock (Gate)
        {
            // the length rides along with the time: a filesystem with coarse timestamps can land two writes in the
            // same tick, and an edited record of the same length is rare but a rewritten one is not
            if (Cache.TryGetValue(path, out var hit) && hit.Ticks == ticks && hit.Length == length) return hit.Value;
            WorkChangeSummary? parsed;
            try { parsed = Parse(File.ReadAllBytes(path)); }
            // a record being rewritten (IOException) or one this user cannot open: the row shows no summary. The stamp
            // is deliberately not cached here — a lock can clear without the file moving, so the next frame tries
            // again. Malformed JSON is different: Parse catches JsonException and answers "no summary", which IS
            // cached with the stamp below — the same bytes fail the same way until something writes the file.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
            // a read that raced a write would otherwise stick: the caller sees this parse, and the next call with a
            // moved stamp reads again. Only a settled read is remembered.
            var settled = new FileInfo(path);
            if (settled.Exists && settled.LastWriteTimeUtc.Ticks == ticks && settled.Length == length)
            {
                if (!Cache.ContainsKey(path)) Evict();
                Cache[path] = new Cached(ticks, length, parsed);
                Order.Enqueue((path, ticks));
                // A handful of chats rewritten all day would queue an entry per rewrite while the cache itself stays
                // small, so the slots of entries that have since been re-read are pruned here rather than kept.
                if (Order.Count > MaxCachedRecords * 4) Prune();
            }
            return parsed;
        }
    }

    /// <summary>Drops the oldest entry until there is room for one more. Called under <see cref="Gate"/>.</summary>
    private static void Evict()
    {
        while (Cache.Count >= MaxCachedRecords && Order.TryDequeue(out var old))
        {
            // an entry re-read since it was queued carries a newer stamp, and its own queue slot is still behind this
            // one: dropping it here would lose a fresh parse, so only the stale stamp is removed
            if (Cache.TryGetValue(old.Path, out var hit) && hit.Ticks == old.Ticks) Cache.Remove(old.Path);
        }
    }

    /// <summary>Rebuilds <see cref="Order"/> from the live entries, newest last, so it cannot grow past what the cache
    /// holds. Called under <see cref="Gate"/> when it has drifted.</summary>
    private static void Prune()
    {
        var live = Order.Where(o => Cache.TryGetValue(o.Path, out var hit) && hit.Ticks == o.Ticks).ToList();
        Order.Clear();
        foreach (var slot in live) Order.Enqueue(slot);
    }

    /// <summary>The newest entry of a changes-index document. Entries are appended, but the file belongs to another
    /// program, so the entry with the largest createdAt is taken rather than whichever was written last.</summary>
    internal static WorkChangeSummary? Parse(ReadOnlySpan<byte> json)
    {
        // JsonDocument rather than a streaming reader: the file is written by another program and is small, and a
        // reader that tracks its own depth breaks on any shape it did not anticipate. A malformed document is the
        // caller's "nothing recorded", not an error to raise at the row.
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json.ToArray()); }
        catch (JsonException) { return null; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (!doc.RootElement.TryGetProperty("changes", out var changes) || changes.ValueKind != JsonValueKind.Array) return null;
            WorkChangeSummary? best = null;
            foreach (var entry in changes.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) continue;
                var at = Number(entry, "createdAt");
                // the folder each file lives in names this computer's user, so only its own name is kept. All of the
                // files are walked for the exact counts; only the names that can be shown are kept for the phone.
                var names = new List<WorkChangeFile>();
                long listedAdditions = 0, listedDeletions = 0;
                var listedFiles = 0;
                if (entry.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
                {
                    foreach (var file in files.EnumerateArray())
                    {
                        if (file.ValueKind != JsonValueKind.Object) continue;
                        if (NameOf(Str(file, "filePath")) is not { Length: > 0 } name) continue;
                        listedFiles++;
                        var add = Number(file, "additions");
                        var del = Number(file, "deletions");
                        listedAdditions += add;
                        listedDeletions += del;
                        if (names.Count < MaxNames) names.Add(new WorkChangeFile(name, Str(file, "action"), add, del));
                    }
                }
                // a count the tool wrote wins over the names this kept: a long turn lists more files than a card
                // shows. Zero is not a count, though: an entry that predates the field is summed from every file it
                // listed — not just the capped names — so an older record still reads "changed 2 files · +12 −3"
                // instead of nothing, and Files stays the real number even when the list is cut to MaxNames.
                var fileCount = (int)Math.Min(int.MaxValue, Number(entry, "fileCount"));
                var additions = Number(entry, "additions");
                var deletions = Number(entry, "deletions");
                if (fileCount <= 0 || additions <= 0) additions = listedAdditions;
                if (fileCount <= 0 || deletions <= 0) deletions = listedDeletions;
                var summary = new WorkChangeSummary(fileCount > 0 ? Math.Max(fileCount, listedFiles) : listedFiles,
                    additions, deletions, at, names);
                // the newest entry is chosen whether or not it touched anything: skipping an empty one here would
                // hand the row an older turn's counts, which reads as "this turn changed 2 files" when it changed none
                if (best is null || summary.At >= best.At) best = summary;
            }
            // an entry that touched nothing says nothing: a "0 files, +0 −0" line would read as a real result. The
            // check comes after the newest is picked, so an empty latest turn answers "nothing" rather than falling
            // back to what an earlier turn did.
            return best is { Files: 0, Names.Count: 0 } ? null : best;
        }
    }

    /// <summary>A file's own name, from a path written with either separator; null when the record carries no path.</summary>
    private static string? NameOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        // both separators: a record can name a file either way on this computer
        var cut = path.LastIndexOfAny(['\\', '/']);
        return cut >= 0 ? path[(cut + 1)..] : path;
    }

    private static long Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <param name="Files">How many files the turn touched.</param>
/// <param name="Additions">Lines added.</param>
/// <param name="Deletions">Lines removed.</param>
/// <param name="At">When the change was recorded (epoch ms).</param>
/// <param name="Names">Each file's own name (never its folder) and what happened to it.</param>
public sealed record WorkChangeSummary(int Files, long Additions, long Deletions, long At, IReadOnlyList<WorkChangeFile> Names);

/// <param name="Name">The file's name only: its folder names the user and stays on this computer.</param>
/// <param name="Action">create | modify | delete, as the tool recorded it.</param>
public sealed record WorkChangeFile(string Name, string? Action, long Additions, long Deletions);
