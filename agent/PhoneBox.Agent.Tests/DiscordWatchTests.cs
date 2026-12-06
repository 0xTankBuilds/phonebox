using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>Servers open on a phone: which voice channels get their people read, and what the phone may ask for.</summary>
public sealed class DiscordWatchTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"phonebox-dcwatch-{Guid.NewGuid():N}.json");

    public void Dispose() { try { File.Delete(_path); File.Delete(_path + ".bak"); } catch { } }

    private ConfigStore Config(bool discord = true, bool pageEnabled = true, params object[] options)
    {
        File.WriteAllText(_path, JsonSerializer.Serialize(new
        {
            discord = new { enabled = discord },
            pages = new[]
            {
                new { id = "p", title = "P", enabled = pageEnabled, widgets = (options.Length == 0 ? new object[] { new { } } : options).Select((o, i) => (object)new { id = "d" + i, type = "discord", options = o }).ToArray() },
                new { id = "q", title = "Q", enabled = true, widgets = Array.Empty<object>() },
            },
        }));
        return new ConfigStore(_path);
    }

    private static DiscordChannel Room(string id, string guild) => new(id, "Room " + id, "Server " + guild, guild, null);
    // channel ids are digits, as Discord's are (favourite lists keep nothing else): server 20's third channel is 20003
    private static DiscordChannel[] Server(string guild, int count, int from = 1) => [.. Enumerable.Range(from, count).Select(i => Room($"{guild}{i:D3}", guild))];
    private static readonly Dictionary<string, DiscordFavorites.RoomRead> NoReads = [];
    private static DiscordMember Person(string name) => new(name, name, false, false, null);

    // when each channel was last asked for: here the time of its read
    private static string[] ToRead(ConfigStore cfg, IReadOnlyCollection<DiscordChannel> known, string[] watched, IReadOnlyDictionary<string, DiscordFavorites.RoomRead>? reads = null) =>
        [.. DiscordFavorites.RoomsToRead(cfg.Get(), known, watched, (reads ?? NoReads).ToDictionary(kv => kv.Key, kv => kv.Value.At)).Select(c => c.Id)];

    // ---- which channels a pass reads ----

    [Fact]
    public void The_open_server_is_read_first_and_the_favourites_fill_what_is_left()
    {
        var cfg = Config(options: new { favGuilds = new[] { "20" } });
        var known = Server("10", 15).Concat(Server("20", 10)).ToArray();
        var read = ToRead(cfg, known, ["10"]);
        Assert.Equal(DiscordFavorites.MaxRooms, read.Length);
        Assert.Equal(Server("10", 15).Select(c => c.Id), read.Take(15));
        Assert.Equal(Server("20", 5).Select(c => c.Id), read.Skip(15));
    }

    [Fact]
    public void A_big_open_server_is_read_in_turns_the_ones_read_longest_ago_first()
    {
        var cfg = Config();
        var known = Server("10", 50);
        var first = ToRead(cfg, known, ["10"]);
        Assert.Equal(known.Take(20).Select(c => c.Id), first);
        var reads = first.ToDictionary(id => id, _ => new DiscordFavorites.RoomRead([], 1000));
        Assert.Equal(known.Skip(20).Take(20).Select(c => c.Id), ToRead(cfg, known, ["10"], reads));
        // once all were read, the oldest reads come next
        var all = known.Select((c, i) => (c.Id, At: i < 20 ? 3000L : 2000L)).ToDictionary(x => x.Id, x => new DiscordFavorites.RoomRead([], x.At));
        Assert.Equal(known.Skip(20).Take(20).Select(c => c.Id), ToRead(cfg, known, ["10"], all));
    }

    [Fact]
    public void Without_an_open_server_the_favourites_are_read_as_before()
    {
        var cfg = Config(options: new { favChannels = new[] { "20003" } });
        var known = Server("10", 5).Concat(Server("20", 5)).ToArray();
        Assert.Equal(["20003"], ToRead(cfg, known, []));
    }

    [Fact]
    public void An_open_server_is_not_read_when_no_widget_shows_channels()
    {
        Assert.Empty(ToRead(Config(options: new { channels = false }), Server("10", 3), ["10"]));
        Assert.Empty(ToRead(Config(pageEnabled: false), Server("10", 3), ["10"]));
        Assert.Empty(DiscordFavorites.RoomsShown(Config(options: new { channels = false }).Get(), Server("10", 3), ["10"]));
    }

    // ---- what a pass leaves for the phone ----

    [Fact]
    public void A_channel_read_empty_shows_nobody_and_one_not_read_this_pass_keeps_its_people()
    {
        var before = new Dictionary<string, DiscordFavorites.RoomRead>
        {
            ["a"] = new([Person("Ada")], 1000),
            ["b"] = new([Person("Linus")], 1000),
        };
        var found = new Dictionary<string, IReadOnlyList<DiscordMember>> { ["c"] = [Person("Grace")] };
        var after = DiscordFavorites.MergeRooms(before, found, new Dictionary<string, long> { ["a"] = 2000, ["c"] = 2000 }, new HashSet<string> { "a", "b", "c" }, 2000);
        Assert.Empty(after["a"].People);
        Assert.Equal(2000, after["a"].At);
        Assert.Equal("Linus", Assert.Single(after["b"].People).Name);
        Assert.Equal("Grace", Assert.Single(after["c"].People).Name);
    }

    [Fact]
    public void Channels_no_longer_shown_and_stale_reads_are_forgotten()
    {
        var before = new Dictionary<string, DiscordFavorites.RoomRead>
        {
            ["closed"] = new([Person("Ada")], 1000),
            ["old"] = new([Person("Linus")], 1000),
            ["fresh"] = new([Person("Grace")], 1000 + DiscordFavorites.RoomStaleMs),
        };
        var after = DiscordFavorites.MergeRooms(before, new Dictionary<string, IReadOnlyList<DiscordMember>>(), new Dictionary<string, long>(),
            new HashSet<string> { "old", "fresh" }, 1001 + DiscordFavorites.RoomStaleMs);
        Assert.Equal(["fresh"], after.Keys);
    }

    [Fact]
    public void A_read_counts_from_when_its_answer_came_not_from_when_a_slow_pass_ended()
    {
        // a pass that took 40 s: "a" answered at its start, "b" at its end
        var found = new Dictionary<string, IReadOnlyList<DiscordMember>> { ["a"] = [Person("Ada")], ["b"] = [Person("Linus")] };
        var answered = new Dictionary<string, long> { ["a"] = 1000, ["b"] = 41_000 };
        var shown = new HashSet<string> { "a", "b" };
        var after = DiscordFavorites.MergeRooms(NoReads, found, answered, shown, 41_000);
        Assert.Equal(1000, after["a"].At);
        // a minute after its answer, not after the pass, "a" is dropped
        Assert.Equal(["b"], DiscordFavorites.MergeRooms(after, new Dictionary<string, IReadOnlyList<DiscordMember>>(), new Dictionary<string, long>(), shown, 1001 + DiscordFavorites.RoomStaleMs).Keys);
        // an answer older than one already kept does not replace it
        Assert.Equal(41_000, DiscordFavorites.MergeRooms(after, new Dictionary<string, IReadOnlyList<DiscordMember>> { ["b"] = [] }, new Dictionary<string, long> { ["b"] = 500 }, shown, 41_000)["b"].At);
    }

    [Fact]
    public void A_channel_that_never_answers_goes_to_the_back_and_the_others_are_still_read()
    {
        var cfg = Config(options: new { favChannels = new[] { "20001" } });
        var known = Server("10", 25).Concat(Server("20", 1)).ToArray();
        // the first pass asked 10001..10020; 10001 timed out (asked, never answered), so nothing was read
        var asked = known.Take(20).ToDictionary(c => c.Id, _ => 1000L);
        var next = DiscordFavorites.RoomsToRead(cfg.Get(), known, ["10"], asked).Select(c => c.Id).ToArray();
        Assert.Equal(DiscordFavorites.MaxRooms, next.Length);
        Assert.Equal(Server("10", 5, from: 21).Select(c => c.Id), next.Take(5)); // never asked: first
        Assert.DoesNotContain("10001", next.Take(5));
        // and with only the one that times out asked, it is last of the open server, behind every other channel
        var once = DiscordFavorites.RoomsToRead(cfg.Get(), known, ["10"], new Dictionary<string, long> { ["10001"] = 1000 }).Select(c => c.Id).ToArray();
        Assert.Equal("10002", once[0]);
        Assert.DoesNotContain("10001", once); // 24 others and the cap of 20: it waits a turn
    }

    [Fact]
    public void A_favourite_that_never_answers_goes_to_the_back_too()
    {
        // no server watched: only the favourites are read, and 20001 timed out on the last pass
        var cfg = Config(options: new { favChannels = new[] { "20001", "20002" } });
        var known = Server("20", 2);
        var next = DiscordFavorites.RoomsToRead(cfg.Get(), known, [], new Dictionary<string, long> { ["20001"] = 1000 }).Select(c => c.Id).ToArray();
        Assert.Equal(["20002", "20001"], next);
    }

    // ---- what the phone may ask for ----

    private static DiscordMonitor Monitor(ConfigStore cfg, params DiscordChannel[] listed)
    {
        var monitor = new DiscordMonitor(cfg, NullLogger<DiscordMonitor>.Instance);
        monitor.PublishPoll(0, false, false, new(true, null, "me", false, false, null, null, null, [], listed, []));
        return monitor;
    }

    [Fact]
    public void Only_servers_the_agent_listed_are_watched()
    {
        var monitor = Monitor(Config(), Room("1", "10"), Room("2", "20"));
        Assert.Equal(["10"], monitor.Watch(["10", "30", "x9", "", null, "10"], now: 0));
        Assert.Equal(["10"], monitor.WatchedGuilds(now: 0));
    }

    [Fact]
    public void Nothing_is_watched_without_a_widget_that_shows_channels_or_with_Discord_off()
    {
        Assert.Empty(Monitor(Config(options: new { channels = false }), Room("1", "10")).Watch(["10"], now: 0));
        Assert.Empty(Monitor(Config(pageEnabled: false), Room("1", "10")).Watch(["10"], now: 0));
        Assert.Empty(Monitor(Config(discord: false), Room("1", "10")).Watch(["10"], now: 0));
    }

    [Fact]
    public void A_server_stops_being_watched_when_the_phone_stops_renewing_it()
    {
        var monitor = Monitor(Config(), Room("1", "10"), Room("2", "20"));
        var span = (long)DiscordMonitor.WatchFor.TotalMilliseconds;
        monitor.Watch(["10", "20"], now: 0);
        monitor.Watch(["20"], now: span - 1); // renewed: still open
        Assert.Equal(["10", "20"], monitor.WatchedGuilds(now: span).Order());
        Assert.Equal(["20"], monitor.WatchedGuilds(now: span + 1));
        Assert.Empty(monitor.WatchedGuilds(now: 2 * span));
    }

    [Fact]
    public async Task Phones_asking_at_the_same_time_cannot_watch_more_than_the_cap()
    {
        var listed = Enumerable.Range(1, DiscordMonitor.MaxWatched * 4).Select(i => Room("c" + i, i.ToString())).ToArray();
        var monitor = Monitor(Config(), listed);
        using var go = new ManualResetEventSlim();
        var phones = Enumerable.Range(0, 8).Select(p => Task.Run(() =>
        {
            go.Wait();
            for (var i = 0; i < 50; i++) monitor.Watch([listed[(p * 5 + i) % listed.Length].GuildId], now: 0);
        })).ToArray();
        go.Set();
        await Task.WhenAll(phones);
        Assert.Equal(DiscordMonitor.MaxWatched, monitor.WatchedGuilds(now: 0).Count);
    }

    [Fact]
    public void At_most_a_few_servers_are_watched_at_once()
    {
        var listed = Enumerable.Range(1, DiscordMonitor.MaxWatched + 5).Select(i => Room("c" + i, i.ToString())).ToArray();
        var monitor = Monitor(Config(), listed);
        monitor.Watch(listed.Select(c => c.GuildId), now: 0);
        Assert.Equal(DiscordMonitor.MaxWatched, monitor.WatchedGuilds(now: 0).Count);
    }

    // ---- what the phone gets ----

    [Fact]
    public void An_open_server_that_is_not_a_favourite_shows_only_how_many_are_in_a_channel()
    {
        var cfg = Config(options: new { favChannels = new[] { "20001" } });
        var known = Server("10", 2).Concat(Server("20", 1)).ToArray();
        var reads = new Dictionary<string, DiscordFavorites.RoomRead>
        {
            ["10001"] = new([Person("Ada"), Person("Linus")], 1000),
            ["10002"] = new([], 1000),
            ["20001"] = new([Person("Grace")], 1000),
        };
        var shown = DiscordFavorites.Shown(cfg.Get(), known, reads).ToDictionary(c => c.Id);
        Assert.Equal(2, shown["10001"].Count);
        Assert.Null(shown["10001"].People); // no names or avatars for a server that is only open
        Assert.Null(shown["10002"].Count);  // nobody in it: neither
        Assert.Null(shown["10002"].People);
        Assert.Equal(["Grace"], shown["20001"].People!.Select(m => m.Name)); // a favourite keeps its people
        Assert.Null(shown["20001"].Count);
        // the JSON the phone reads carries no name for the open server
        Assert.DoesNotContain("Ada", JsonSerializer.Serialize(shown["10001"]));
    }

    [Fact]
    public void A_watch_request_keeps_only_snowflakes_each_once_and_at_most_the_cap()
    {
        Assert.Equal(["830281897535471676"], DiscordFavorites.WatchIds("830281897535471676,830281897535471676, x, 12,../a,-1,99999999999999999999999", 10));
        var many = string.Join(',', Enumerable.Range(0, 50).Select(i => (100000000000000000L + i).ToString()));
        Assert.Equal(DiscordMonitor.MaxWatched, DiscordFavorites.WatchIds(many, DiscordMonitor.MaxWatched).Count);
        Assert.Empty(DiscordFavorites.WatchIds(null, 10));
        Assert.Empty(DiscordFavorites.WatchIds("", 10));
    }
}
