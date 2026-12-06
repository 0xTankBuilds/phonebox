using System.Text.Json;
using System.Text.Json.Nodes;

namespace PhoneBox.Agent;

// Spotify library widget (#1283): playlists, playlist tracks and liked songs, paged.
// Only read while the widget is on an enabled page, cached in memory, and only plays what it listed.
public sealed partial class SpotifyControl
{
    internal const string LibraryScopes = "playlist-read-private playlist-read-collaborative user-library-read";
    internal const string NoLibraryWidget = "Add a Spotify library widget to an enabled page";
    internal const string LibraryReconnect = "Reconnect Spotify to allow playlists";
    internal const string NotOwnPlaylist = "Spotify lists the tracks only of playlists you own or collaborate on";
    private const string LibraryGone = "That item is no longer available; refresh the list";
    internal const int LibraryPageSize = 50;
    // max 250 playlists, 500 tracks
    internal const int PlaylistPages = 5, TrackPages = 10;
    // refetch after 1 min, accept taps on items shown in the last 15 min
    private const long LibraryFresh = 60_000, LibraryKept = 15 * 60_000;
    private const int LibraryEntries = 64;
    // the sweep runs this often and drops pages this much early, so nothing stays past 15 min
    internal const int LibrarySweep = 10_000;

    private sealed record LibraryEntry(JsonObject Value, string[] Uris, (string ClientId, string ManualToken) Auth, long Generation, long ReadAt);
    private readonly Dictionary<string, LibraryEntry> _library = [];
    internal int LibraryCached { get { lock (_library) return _library.Count; } }

    // Settings have no change event (the file is reread on use), so check here: another account, client or
    // manual token, or no widget on an enabled page, and the pages go without waiting for another read.
    internal void SweepLibrary()
    {
        // settings read under the lock, so a page saved for a new account meanwhile isn't judged by the old one
        lock (_library)
        {
            if (_library.Count == 0) return;
            var shown = LibraryShown(_config.Get());
            var auth = CurrentAuth();
            foreach (var old in _library.Where(e => !shown || !Valid(e.Value, auth) || Now - e.Value.ReadAt > LibraryKept - LibrarySweep).Select(e => e.Key).ToList())
                _library.Remove(old);
        }
    }

    internal static bool LibraryShown(AgentConfig cfg) => cfg.Widgets(enabledPagesOnly: true).Any(w => w.Type == "spotify-library");

    // null for a manual token (scopes unknown)
    private bool? LibraryAllowed()
    {
        var token = _token;
        if (token is null || _tokenIsManual) return null;
        var granted = (token.Scope ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return LibraryScopes.Split(' ').All(granted.Contains);
    }

    private static JsonObject LibraryError(string message) => new() { ["connected"] = false, ["error"] = message };
    private static bool PlaylistUri(string? uri) => uri is not null && uri.StartsWith("spotify:playlist:", StringComparison.Ordinal) && PlaybackUri(uri);

    internal static JsonObject? PlaylistOf(JsonNode? playlist)
    {
        if (TrackOf(playlist) is not { } value) return null;
        value["artist"] = playlist!["owner"]?["display_name"]?.DeepClone() ?? JsonValue.Create("");
        return value;
    }

    // view: "playlists", "liked" or "playlist" (id must be a listed playlist)
    public async Task<JsonObject> Library(string? view, string? id, int page, CancellationToken ct)
    {
        if (!LibraryShown(_config.Get())) return LibraryError(NoLibraryWidget);
        if (view is not ("playlists" or "liked" or "playlist")) return LibraryError("Unknown Spotify library view");
        var cap = view == "playlists" ? PlaylistPages : TrackPages;
        if (page < 0 || page >= cap) return LibraryError("No more items");
        if (view == "playlist" ? !PlaylistShown(id) : id is not null) return LibraryError(LibraryGone);
        var auth = CurrentAuth();
        var key = view + "|" + id + "|" + page;
        lock (_library)
        {
            // another client id or manual token: drop the old account's pages now, not on the next successful read
            foreach (var old in _library.Where(e => !Valid(e.Value, auth)).Select(e => e.Key).ToList()) _library.Remove(old);
            if (_library.TryGetValue(key, out var hit) && Now - hit.ReadAt < LibraryFresh) return hit.Value;
        }
        var generation = Interlocked.Read(ref _generation);
        JsonObject value;
        string[] uris = [];
        try
        {
            if (await Access(false, ct) is null) return LibraryError("Connect Spotify in desktop settings");
            // connected before the widget existed
            if (LibraryAllowed() == false) return new() { ["connected"] = true, ["reconnect"] = true, ["error"] = LibraryReconnect };
            var path = view switch
            {
                "playlists" => "me/playlists?",
                "liked" => "me/tracks?",
                // Feb 2026 API: /items, entries under "item"
                _ => "playlists/" + id!["spotify:playlist:".Length..] + "/items?additional_types=track,episode&",
            };
            var answer = await Request(HttpMethod.Get, path + $"limit={LibraryPageSize}&offset={page * LibraryPageSize}", null, ct);
            var items = (answer?["items"] as JsonArray ?? []).Take(LibraryPageSize)
                .Select(i => view == "playlists" ? PlaylistOf(i) : TrackOf(i?["item"] ?? i?["track"]))
                // skip local files / unplayable
                .Where(i => i?["id"] is JsonValue v && v.TryGetValue<string>(out var uri) && PlaybackUri(uri)).ToArray();
            uris = items.Select(i => i!["id"]!.GetValue<string>()).ToArray();
            value = new() { ["connected"] = true, ["items"] = new JsonArray(items), ["more"] = answer?["next"] is JsonValue && page + 1 < cap };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        // not our playlist, can still play it whole
        catch (RefusedException ex) when (ex.Status == 403 && view == "playlist" && LibraryAllowed() == true)
        { value = new() { ["connected"] = true, ["items"] = new JsonArray(), ["more"] = false, ["note"] = NotOwnPlaylist }; }
        catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException)
        { return LibraryError(ex is IOException ? ex.Message : "Spotify is unavailable"); }
        // checked under the same lock NewGeneration clears with, so a disconnect can't slip in between
        lock (_library)
        {
            if (CurrentAuth() != auth || Interlocked.Read(ref _generation) != generation) return LibraryError("The Spotify account changed; try again");
            foreach (var old in _library.Where(e => !Valid(e.Value, auth)).Select(e => e.Key).ToList()) _library.Remove(old);
            // a refresh doesn't take back what the older copy listed, it still counts for taps until it expires
            if (_library.Remove(key, out var previous) && !previous.Uris.SequenceEqual(uris)) _library[key + "#" + previous.ReadAt] = previous;
            while (_library.Count >= LibraryEntries) _library.Remove(_library.MinBy(e => e.Value.ReadAt).Key);
            _library[key] = new(value, uris, auth, generation, Now);
        }
        return value;
    }

    private bool Valid(LibraryEntry entry, (string ClientId, string ManualToken) auth) =>
        entry.Auth == auth && entry.Generation == Interlocked.Read(ref _generation) && Now - entry.ReadAt < LibraryKept;

    // listed with the playlists, or opened from there and still open: its own track pages keep it valid while
    // the widget rereads them, after the playlists page itself has expired
    private bool PlaylistShown(string? id)
    {
        if (!PlaylistUri(id)) return false;
        if (HandedOut("playlists|", id!) is not null) return true;
        var auth = CurrentAuth(); var prefix = "playlist|" + id + "|";
        lock (_library) return _library.Any(e => e.Key.StartsWith(prefix, StringComparison.Ordinal) && Valid(e.Value, auth));
    }

    private LibraryEntry? HandedOut(string prefix, string uri)
    {
        var auth = CurrentAuth();
        lock (_library) return _library.Where(e => e.Key.StartsWith(prefix, StringComparison.Ordinal) && Valid(e.Value, auth) && e.Value.Uris.Contains(uri))
            .Select(e => e.Value).MaxBy(e => e.ReadAt);
    }

    // no context = liked song, plays with the rest of its page
    private async Task<DeckResult?> PlayFromLibrary(string action, string? id, string? context, CancellationToken ct)
    {
        if (!LibraryShown(_config.Get())) return new(false, NoLibraryWidget);
        if (id is null || !PlaybackUri(id)) return new(false, LibraryGone);
        // the account the item was listed for; a reconnect while the play waits must not send it to the new one
        var generation = Interlocked.Read(ref _generation);
        var auth = CurrentAuth();
        JsonObject body;
        if (action == "play-playlist")
        {
            if (!PlaylistShown(id)) return new(false, LibraryGone);
            body = new() { ["context_uri"] = id };
        }
        else if (context is not null)
        {
            if (!PlaylistShown(context) || HandedOut("playlist|" + context + "|", id) is null)
                return new(false, LibraryGone);
            body = new() { ["context_uri"] = context, ["offset"] = new JsonObject { ["uri"] = id } };
        }
        else
        {
            if (HandedOut("liked|", id) is not { } page) return new(false, LibraryGone);
            body = new() { ["uris"] = new JsonArray(page.Uris[Array.IndexOf(page.Uris, id)..].Select(u => (JsonNode?)u).ToArray()) };
        }
        await Request(HttpMethod.Put, "me/player/play" + DeviceQuery(), body, ct, (generation, auth));
        return null;
    }
}
