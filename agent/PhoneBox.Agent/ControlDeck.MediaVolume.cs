namespace PhoneBox.Agent;

/// <summary>
/// Now Playing's volume row: the volume of the app that plays (Chrome for a YouTube video, Spotify for Spotify) in the
/// volume mixer, instead of the whole computer's. When the player has no audio session of its own the caller falls back
/// to the master volume, as before.
/// </summary>
public sealed partial class ControlDeck
{
    // Friendly player names (MediaAppName.Friendly) whose player id does not name their process (Firefox's id is a hash)
    private static readonly string[] KnownPlayers = ["Chrome", "Edge", "Firefox", "Spotify", "VLC", "Apple Music"];

    /// <summary>The mixer sessions of the app that plays <paramref name="media"/>; empty when none is found.</summary>
    internal static IReadOnlyList<DeckSession> MediaSessions(string? sourceId, string? app, IEnumerable<DeckSession> sessions)
    {
        if (string.IsNullOrWhiteSpace(sourceId) && string.IsNullOrWhiteSpace(app)) return [];
        var known = app is not null && KnownPlayers.Contains(app);
        var list = sessions.Where(s => s.Pid != 0).ToList();
        var exact = list.Where(s =>
            sourceId is { Length: > 0 } id && (PlayerSessionMatches(id, s.Name)
                || s.ProcessName is { Length: > 0 } process && PlayerSessionMatches(id, process))
            || known && s.ProcessName is { Length: > 0 } p && MediaAppName.Friendly(p) == app).ToList();
        if (exact.Count > 0 || sourceId is not { Length: > 0 }) return exact;
        // Any other app: its id's words against the process name, e.g. "VideoLAN.VLC" -> vlc, "TelegramDesktop" ->
        // Telegram, "C:\Apps\foobar2000.exe" -> foobar2000, Media Player's "Microsoft.ZuneMusic_...!..." -> Microsoft.Media.Player
        var words = IdWords(sourceId);
        return list.Where(s => s.ProcessName is { Length: > 0 } p && words.Any(w => NameMatches(w, p))).ToList();
    }

    internal static IReadOnlyList<string> IdWords(string id)
    {
        var l = id.ToLowerInvariant();
        if (l.Contains("zunemusic") || l.Contains("zunevideo")) return ["microsoft.media.player", "video.ui"];
        var stem = l.Split('!')[0].Replace('/', '\\').Split('\\')[^1].Split('_')[0];
        if (stem.EndsWith(".exe")) stem = stem[..^4];
        var parts = stem.Split('.', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3
            && w is not ("com" or "org" or "net" or "app" or "desktop" or "microsoft" or "exe")).ToList();
        parts.Insert(0, stem);
        return parts.Distinct().ToList();
    }

    private static bool NameMatches(string word, string process)
    {
        var p = (process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? process[..^4] : process).ToLowerInvariant();
        if (p.Length < 3 || word.Length < 3) return false;
        return p == word || word.Length >= 4 && p.Length >= 4 && (word.Contains(p) || p.Contains(word));
    }

    /// <summary>
    /// The processes whose sound the Spectrum bars follow in "Now playing" mode: the shown player's mixer sessions,
    /// loudest first. Empty while nothing plays (paused, no player, or a player without a session of its own).
    /// </summary>
    internal static IReadOnlyList<int> PlayerPids(MediaSnapshot? media, IEnumerable<DeckSession> sessions) =>
        media is not { Playing: true, SourceId: not null } ? []
            : MediaSessions(media.SourceId, media.App, sessions).OrderByDescending(s => s.Peak).Select(s => s.Pid).Distinct().ToList();

    /// <summary><see cref="PlayerPids"/> for the player Now Playing shows.</summary>
    public IReadOnlyList<int> ShownPlayerPids(MediaSnapshot? systemMedia)
    {
        try
        {
            var media = EffectiveMedia(systemMedia);
            if (media is not { Playing: true }) return [];
            var audio = Audio();
            return audio.Available ? PlayerPids(media, audio.Sessions) : [];
        }
        catch { return []; }
    }

    /// <summary>The playing app's own volume, or null when it has no session in the mixer.</summary>
    public AudioSnapshot? MediaAppAudio(MediaSnapshot? media)
    {
        if (media?.SourceId is null) return null;
        try
        {
            var audio = Audio();
            if (!audio.Available) return null;
            return Summarize(MediaSessions(media.SourceId, media.App, audio.Sessions));
        }
        catch { return null; }
    }

    private static AudioSnapshot? Summarize(IReadOnlyList<DeckSession> found) =>
        found.Count == 0 ? null : new AudioSnapshot(found.Max(s => s.Volume), found.All(s => s.Muted));

    /// <summary>Sets the playing app's volume (level, or op = up / down / mute). Null when the app has no session.</summary>
    public AudioSnapshot? SetMediaAppVolume(MediaSnapshot? media, int? level, string? op)
    {
        if (media?.SourceId is null) return null;
        try
        {
            var audio = _native.Audio(); // fresh: a session may have started since the cached reading
            var found = MediaSessions(media.SourceId, media.App, audio.Sessions);
            if (Summarize(found) is not { } now) return null;
            int? volume = op switch
            {
                "up" => Math.Min(100, now.Volume + 5),
                "down" => Math.Max(0, now.Volume - 5),
                "mute" => null,
                _ => level is { } l ? Math.Clamp(l, 0, 100) : null,
            };
            bool? muted = op == "mute" ? !now.Muted : volume > 0 ? false : null;
            if (volume is null && muted is null) return null;
            var ok = false;
            foreach (var s in found) ok |= _native.Session(s.Id, volume, muted);
            Invalidate();
            if (!ok) return null;
            return Summarize(MediaSessions(media.SourceId, media.App, _native.Audio().Sessions)) ?? now;
        }
        catch { return null; }
    }
}
