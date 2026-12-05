using System.Collections.Concurrent;

namespace PhoneBox.Agent;

// Servers open on a phone: while a Discord widget shows a server's voice channels, the phone says so (ids only) and
// renews it; the agent then reads those channels too, within the same reads per pass as the favourites (at most
// DiscordFavorites.MaxRooms every 10 s), and tells the phone only how many are in each (DiscordFavorites.Shown). Kept in
// memory only.
public sealed partial class DiscordMonitor
{
    /// <summary>How long a server stays watched after the phone last said it is open: the phone renews well within this.</summary>
    internal static readonly TimeSpan WatchFor = TimeSpan.FromSeconds(30);
    /// <summary>The most servers watched at once, over every phone and widget.</summary>
    internal const int MaxWatched = 10;

    private readonly ConcurrentDictionary<string, long> _watched = new(); // server id -> until when (Environment.TickCount64)
    private readonly Lock _watchLock = new(); // the cap check and the add are one step: two phones at once cannot pass it together

    /// <summary>What one read pass found: people per channel, when each answer came, and when each channel was asked.</summary>
    private sealed record RoomsPass(IReadOnlyDictionary<string, IReadOnlyList<DiscordMember>> Found,
        IReadOnlyDictionary<string, long> Answered, IReadOnlyDictionary<string, long> Asked);
    private static readonly RoomsPass NoPass = new(new Dictionary<string, IReadOnlyList<DiscordMember>>(), new Dictionary<string, long>(), new Dictionary<string, long>());

    /// <summary>
    /// The phone has these servers open. Only ids the agent itself listed count, and only while a Discord widget on an
    /// enabled page shows channels; anything else is ignored, not refused, so a server Discord stopped listing costs
    /// nothing. Read-only: it changes which channels are read, never anything in Discord, so no Control option gates it.
    /// </summary>
    /// <returns>The ids that are now watched.</returns>
    internal IReadOnlyList<string> Watch(IEnumerable<string?> guilds, long? now = null)
    {
        var cfg = config.Get();
        if (!cfg.Discord.Enabled || !DiscordFavorites.ChannelsShown(cfg)) return [];
        var at = now ?? Environment.TickCount64;
        List<string> taken = [];
        lock (_watchLock)
        {
            Prune(at);
            foreach (var id in guilds.Where(DiscordFavorites.IsId).Select(id => id!).Distinct())
            {
                if (!Knows("guild", id)) continue;
                if (!_watched.ContainsKey(id) && _watched.Count >= MaxWatched) continue;
                _watched[id] = at + (long)WatchFor.TotalMilliseconds;
                taken.Add(id);
            }
        }
        return taken;
    }

    /// <summary>The servers watched right now: none once the widget's page or its Channels option is off.</summary>
    internal IReadOnlyCollection<string> WatchedGuilds(long? now = null)
    {
        Prune(now ?? Environment.TickCount64);
        return DiscordFavorites.ChannelsShown(config.Get()) ? [.. _watched.Keys] : [];
    }

    private void Prune(long now)
    {
        foreach (var (id, until) in _watched)
            if (until < now) _watched.TryRemove(new KeyValuePair<string, long>(id, until));
    }

    /// <summary>One pass of <see cref="ReadRooms"/> for the loop: a channel is still asked for only while it is still to be shown.</summary>
    private async Task<RoomsPass> ReadRoomsPass(IReadOnlyList<DiscordChannel> wanted, IReadOnlyCollection<DiscordChannel> known, CancellationToken ct)
    {
        Dictionary<string, long> answered = [], asked = [];
        var found = await ReadRooms(wanted, ct, answered: answered, asked: asked,
            stillWanted: id => DiscordFavorites.RoomsShown(config.Get(), known, WatchedGuilds()).Contains(id));
        return new(found, answered, asked);
    }
}
