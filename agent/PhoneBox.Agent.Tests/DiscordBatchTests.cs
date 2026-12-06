using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// The voice channel list is read a few servers at a time: every server Discord reports is read eventually, however many
/// there are, without one long pass holding up the connection's loop.
/// </summary>
public sealed class DiscordBatchTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("phonebox-discord-batch-").FullName;

    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch { } }

    private static string[] Ids(int n) => [.. Enumerable.Range(1, n).Select(i => i.ToString())];

    // ---- picking the batch ----

    private static readonly long Minute = (long)DiscordMonitor.GuildReadEvery.TotalMilliseconds;
    private const long Now = 10_000_000;

    private static List<string> Next(IEnumerable<string> reported, Dictionary<string, long> askedAt, Dictionary<string, long> readAt, int size) =>
        DiscordMonitor.NextGuildBatch(reported, askedAt, readAt, Now, size);

    [Fact]
    public void Servers_never_asked_come_first_in_the_order_Discord_listed_them()
    {
        var at = new Dictionary<string, long> { ["1"] = Now - 2 * Minute, ["2"] = Now - 3 * Minute };
        Assert.Equal(["3", "4", "2"], Next(["1", "2", "3", "4"], at, new(at), 3));
    }

    [Fact]
    public void Once_all_are_asked_the_ones_asked_longest_ago_come_next()
    {
        var at = new Dictionary<string, long> { ["a"] = Now - 3 * Minute, ["b"] = Now - 5 * Minute, ["c"] = Now - 4 * Minute };
        Assert.Equal(["b", "c"], Next(["a", "b", "c"], at, new(at), 2));
    }

    [Fact]
    public void A_server_listed_twice_is_read_once()
    {
        Assert.Equal(["1", "2"], Next(["1", "1", "2"], [], [], 5));
    }

    [Fact]
    public void A_server_read_less_than_a_minute_ago_is_not_read_again()
    {
        var at = new Dictionary<string, long> { ["fresh"] = Now - Minute + 1, ["stale"] = Now - Minute };
        Assert.Equal(["stale"], Next(["fresh", "stale"], at, new(at), 5));
    }

    [Fact]
    public void Servers_that_keep_failing_take_turns_with_the_rest()
    {
        // 1-20 never answer (asked, never read); 21 was not asked yet: they do not keep it out
        var ids = Ids(21);
        var askedAt = ids.Take(20).ToDictionary(id => id, _ => Now - 1000);
        Assert.Equal("21", Next(ids, askedAt, [], 20)[0]);
        // once every server was asked, a failing one waits for those asked before it
        askedAt["21"] = Now - 2000;
        Assert.Equal(["21", "1"], Next(ids, askedAt, [], 2));
    }

    [Fact]
    public void Batches_cover_every_server_once_and_none_again_within_the_minute()
    {
        var ids = Ids(150);
        var at = new Dictionary<string, long>();
        var picked = new List<string>();
        for (var pass = 0; ; pass++)
        {
            var now = Now + pass * 2000; // a pass every couple of seconds while some server was never asked
            var batch = DiscordMonitor.NextGuildBatch(ids, at, at, now, DiscordMonitor.GuildBatch);
            if (batch.Count == 0) break;
            Assert.True(batch.Count <= DiscordMonitor.GuildBatch);
            picked.AddRange(batch);
            foreach (var id in batch) at[id] = now;
        }
        Assert.Equal(ids, picked); // each once, in Discord's order
    }

    // ---- over a pipe that stands in for Discord ----

    private DiscordMonitor Monitor()
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { discord = new { enabled = true, clientId = "1", clientSecret = "s" } }));
        return new(new ConfigStore(path), NullLogger<DiscordMonitor>.Instance);
    }

    /// <summary>Answers GET_GUILDS with <paramref name="guilds"/> servers, each with one voice channel; GET_CHANNELS of the <paramref name="refuse"/> servers answers with an error.</summary>
    private static async Task Serve(Stream s, int guilds, ISet<string> refuse, List<string> asked, CancellationToken ct)
    {
        var head = new byte[8];
        while (!ct.IsCancellationRequested)
        {
            await s.ReadExactlyAsync(head, ct);
            var body = new byte[BitConverter.ToInt32(head, 4)];
            await s.ReadExactlyAsync(body, ct);
            var r = JsonNode.Parse(Encoding.UTF8.GetString(body))!.AsObject();
            var cmd = (string)r["cmd"]!;
            var gid = (string?)r["args"]?["guild_id"];
            if (cmd == "GET_CHANNELS") lock (asked) asked.Add(gid!);
            JsonNode data = cmd switch
            {
                "GET_GUILDS" => new JsonObject { ["guilds"] = new JsonArray([.. Ids(guilds).Select(i => (JsonNode)new JsonObject { ["id"] = i, ["name"] = "Server " + i })]) },
                "GET_GUILD" => new JsonObject { ["id"] = gid },
                "GET_CHANNELS" => new JsonObject { ["channels"] = new JsonArray(new JsonObject { ["id"] = "v" + gid, ["name"] = "Voice", ["type"] = 2 }) },
                _ => new JsonObject(),
            };
            var error = cmd == "GET_CHANNELS" && refuse.Contains(gid!);
            var answer = new JsonObject { ["cmd"] = cmd, ["evt"] = error ? "ERROR" : null, ["nonce"] = (string?)r["nonce"], ["data"] = error ? new JsonObject { ["message"] = "no" } : data };
            var bytes = Encoding.UTF8.GetBytes(answer.ToJsonString());
            var frame = new byte[8 + bytes.Length];
            BitConverter.TryWriteBytes(frame.AsSpan(0, 4), 1);
            BitConverter.TryWriteBytes(frame.AsSpan(4, 4), bytes.Length);
            bytes.CopyTo(frame, 8);
            await s.WriteAsync(frame, ct);
        }
    }

    private static async Task WithDiscord(DiscordMonitor monitor, int guilds, ISet<string> refuse, List<string> asked, Func<CancellationToken, Task> test)
    {
        var name = "pbb-" + Guid.NewGuid().ToString("N")[..12]; // short: macOS puts the socket under $TMPDIR
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await Task.WhenAll(server.WaitForConnectionAsync(cts.Token), client.ConnectAsync(cts.Token));
        monitor._io = client;
        var loop = monitor.ReadLoop(client, cts.Token);
        var discord = Serve(server, guilds, refuse, asked, cts.Token);
        await test(cts.Token);
        cts.Cancel();
        try { await loop; } catch (OperationCanceledException) { }
        try { await discord; } catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
    }

    [Fact]
    public Task More_than_sixty_servers_are_all_read_in_quick_batches_then_the_pace_slows()
    {
        var monitor = Monitor();
        var asked = new List<string>();
        return WithDiscord(monitor, 75, new HashSet<string>(), asked, async ct =>
        {
            var waits = new List<TimeSpan>();
            for (var i = 0; i < 4; i++) waits.Add(await monitor.RefreshVoiceChannels(ct));
            Assert.Equal(75, monitor.LoadedGuilds.Count);
            Assert.Equal(Ids(75), asked); // a batch per pass, each server once: none is read again within the minute
            Assert.Equal([TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, DiscordMonitor.GuildBatchEvery], waits);
        });
    }

    [Fact]
    public Task A_server_that_does_not_answer_is_asked_again_first_without_holding_the_quick_pass_open()
    {
        var monitor = Monitor();
        var asked = new List<string>();
        return WithDiscord(monitor, 25, new HashSet<string> { "3" }, asked, async ct =>
        {
            Assert.Equal(TimeSpan.Zero, await monitor.RefreshVoiceChannels(ct));          // servers 1-20
            Assert.Equal(DiscordMonitor.GuildBatchEvery, await monitor.RefreshVoiceChannels(ct)); // 21-25 and the refused 3: every server asked
            Assert.DoesNotContain("3", monitor.LoadedGuilds);
            Assert.Equal(24, monitor.LoadedGuilds.Count);
            asked.Clear();
            await monitor.RefreshVoiceChannels(ct);
            Assert.Equal(["3"], asked); // only the one not read yet: the rest were read less than a minute ago
        });
    }

    [Fact]
    public Task Servers_that_keep_failing_do_not_keep_the_next_one_out()
    {
        var monitor = Monitor();
        var asked = new List<string>();
        return WithDiscord(monitor, 21, new HashSet<string>(Ids(20)), asked, async ct =>
        {
            Assert.Equal(TimeSpan.Zero, await monitor.RefreshVoiceChannels(ct)); // 1-20, all refused
            Assert.Equal(DiscordMonitor.GuildBatchEvery, await monitor.RefreshVoiceChannels(ct));
            Assert.Equal("21", asked[20]);
            Assert.Equal(["21"], monitor.LoadedGuilds);
        });
    }
}
