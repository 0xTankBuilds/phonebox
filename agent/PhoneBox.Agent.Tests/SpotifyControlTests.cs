using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using PhoneBox.Agent;
using Xunit;

public sealed class SpotifyControlTests
{
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request);
    }
    private sealed class Fixture : IDisposable
    {
        public readonly string DirectoryPath = Path.Combine(Path.GetTempPath(), "phonebox-spotify-" + Guid.NewGuid().ToString("N"));
        public ConfigStore Config { get; }
        public Fixture(bool manual = false, bool library = false)
        {
            Directory.CreateDirectory(DirectoryPath);
            var path = Path.Combine(DirectoryPath,"config.json");
            var json = JsonSerializer.SerializeToNode(new { controls = new { spotifyClientId = "test-client", spotifyToken = manual ? "manual-token" : null } })!;
            if (library) json["pages"] = LibraryPage();
            File.WriteAllText(path, json.ToJsonString());
            Config = new ConfigStore(path);
        }
        public SpotifyControl Create(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler) => new(Config,new AgentEndpoint(19885),new HttpClient(new Handler(handler))) { PlayCheckDelay = TimeSpan.Zero };
        public void Dispose() => Directory.Delete(DirectoryPath, true);
    }
    private static JsonNode LibraryPage(bool enabled = true) => JsonSerializer.SerializeToNode(new[] { new { id = "p1", enabled,
        widgets = new[] { new { id = "w1", type = "spotify-library", x = 0, y = 0, w = 6, h = 4 } } } })!;
    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) => new(status) {Content=new StringContent(json,Encoding.UTF8,"application/json")};

    [Fact]
    public void TracksCarryTheSmallestUsableCoverFromSpotifysImageServer()
    {
        var track = SpotifyControl.TrackOf(JsonNode.Parse("""
            {"uri":"spotify:track:0000000000000000000001","name":"Song","artists":[{"name":"A"},{"name":"B"}],
             "album":{"images":[{"url":"https://i.scdn.co/image/big640","width":640},{"url":"https://i.scdn.co/image/mid300","width":300},
                                {"url":"https://i.scdn.co/image/tiny32","width":32}]},"external_urls":{"spotify":"https://open.spotify.com/x"}}
            """))!;
        Assert.Equal("A, B", track["artist"]!.GetValue<string>());
        Assert.Equal("https://i.scdn.co/image/mid300", track["image"]!.GetValue<string>());
        Assert.Null(track["external_urls"]); // only id, name, artist and cover reach the phone
    }

    [Fact]
    public async Task ThePlayingEpisodeAndQueuedEpisodesAreAskedFor()
    {
        using var fixture = new Fixture(manual: true);
        var asked = new List<string>();
        using var spotify = fixture.Create(r =>
        {
            asked.Add(r.RequestUri!.PathAndQuery);
            return Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/queue")
                ? Json("""{"queue":[]}""")
                : Json("""{"is_playing":true,"item":{"uri":"spotify:episode:0000000000000000000002","name":"Ep","show":{"name":"Show"},"images":[]}}"""));
        });
        var snap = await spotify.Snapshot(default);
        Assert.Equal("Ep", snap["current"]!["name"]!.GetValue<string>());
        Assert.All(asked, path => Assert.Contains("additional_types=track,episode", path));
    }

    [Fact]
    public void CoversFromAnyOtherHostAreDropped()
    {
        var track = SpotifyControl.TrackOf(JsonNode.Parse("""
            {"uri":"spotify:track:0000000000000000000001","name":"Song","artists":[],
             "album":{"images":[{"url":"https://evil.example/i.scdn.co/image/x","width":300},{"url":"http://i.scdn.co/image/abc","width":300},
                                {"url":"https://i.scdn.co/image/abc?x=1","width":300}]}}
            """))!;
        Assert.Null(track["image"]);
    }

    [Fact]
    public void EpisodesUseTheShowNameAndTheirOwnImages()
    {
        var episode = SpotifyControl.TrackOf(JsonNode.Parse("""
            {"uri":"spotify:episode:0000000000000000000002","name":"Ep 1","show":{"name":"The Show"},
             "images":[{"url":"https://i.scdn.co/image/ep64","width":64}]}
            """))!;
        Assert.Equal("The Show", episode["artist"]!.GetValue<string>());
        Assert.Equal("https://i.scdn.co/image/ep64", episode["image"]!.GetValue<string>());
    }

    [Fact]
    public async Task PkceUsesSingleUseStateAndDoesNotWriteTokensIntoSettings()
    {
        using var fixture = new Fixture(); var calls = 0; string? tokenBody = null;
        using var spotify = fixture.Create(async r=> { calls++; Assert.Equal("accounts.spotify.com",r.RequestUri!.Host); tokenBody=await r.Content!.ReadAsStringAsync();return Json("""{"access_token":"secret-access","refresh_token":"secret-refresh","expires_in":3600}"""); });
        var query = QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query);
        Assert.Equal("S256",query["code_challenge_method"]); Assert.Equal(43,query["code_challenge"].ToString().Length);
        Assert.Equal("http://127.0.0.1:19885/api/controls/spotify/callback",query["redirect_uri"]);
        var state=query["state"].ToString();
        Assert.False(await spotify.Complete("wrong-state","code",default)); Assert.Equal(0,calls);
        Assert.True(await spotify.Complete(state,"code",default));
        Assert.Contains("code_verifier=",tokenBody); Assert.False(spotify.HasPendingState(state));
        Assert.False(await spotify.Complete(state,"code",default)); Assert.Equal(1,calls);
        Assert.DoesNotContain("secret-access",File.ReadAllText(fixture.Config.Path));
        Assert.DoesNotContain("secret-refresh",JsonSerializer.Serialize(fixture.Config.Get().ToPublic()));
    }

    [Fact]
    public async Task StartingAnotherSignInInvalidatesThePreviousState()
    {
        using var fixture=new Fixture();using var spotify=fixture.Create(_=>throw new Exception("No token exchange expected"));
        var first=QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString();
        var second=QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString();
        Assert.False(spotify.HasPendingState(first));Assert.True(spotify.HasPendingState(second));
        await spotify.Disconnect(default);Assert.False(spotify.HasPendingState(second));
    }

    [Fact]
    public async Task DisconnectPersistsAcrossRestartAndDisablesManualTokenFallback()
    {
        using var fixture=new Fixture(manual:true);var calls=0;
        Task<HttpResponseMessage> Handler(HttpRequestMessage r){calls++;return Task.FromResult(Json("{}"));}
        using(var spotify=fixture.Create(Handler))await spotify.Disconnect(default);
        using(var restarted=fixture.Create(Handler))Assert.False((await restarted.Snapshot(default))["connected"]!.GetValue<bool>());
        Assert.Equal(0,calls);
    }

    [Fact]
    public async Task QueueCommandsRejectUnobservedItemsAndSaveUsesCurrentItem()
    {
        using var fixture=new Fixture(manual:true);var paths=new List<string>();
        using var spotify=fixture.Create(r=>{
            paths.Add(r.Method+" "+r.RequestUri!.PathAndQuery);
            return Task.FromResult(r.Method==HttpMethod.Put?new HttpResponseMessage(HttpStatusCode.NoContent):Json(r.RequestUri.AbsolutePath.EndsWith("queue")
                ? """{"queue":[{"uri":"spotify:track:abcdefghijklmnopqrstuv","name":"Queued","artists":[]}]}"""
                : """{"item":{"uri":"spotify:track:1234567890123456789012","name":"Current","artists":[]},"is_playing":true}"""));
        });
        Assert.False((await spotify.Act("play-queued","spotify:track:0000000000000000000000",default)).Ok);
        Assert.DoesNotContain(paths,p=>p.StartsWith("PUT"));
        Assert.True((await spotify.Act("favorite",null,default)).Ok);
        Assert.Contains(paths,p=>p.StartsWith("PUT /v1/me/library?uris=spotify%3Atrack%3A1234567890123456789012"));
    }

    [Theory]
    [InlineData("spotify:playlist:37i9dQZF1DXcBWIGoYBM5M", 204, true, true)]   // inside the playlist: the rest of it follows
    [InlineData("spotify:playlist:37i9dQZF1DXcBWIGoYBM5M", 204, false, false)] // accepted, but nothing plays (a suggested or
                                                                               // hand-queued track, #441): on its own
    [InlineData("spotify:album:4aawyAB9vmqN3uQ7FjRGTy", 404, false, false)]    // refused (queued by hand): on its own
    [InlineData("spotify:artist:0OdUWJ0sBjDrqHygGUXeCF", 204, true, false)]    // no offset in an artist context: on its own
    [InlineData(null, 204, true, false)]                                       // nothing playing from a context
    public async Task A_queued_track_plays_inside_the_playlist_or_album_playing(string? context, int contextAnswer, bool contextPlays, bool inContext)
    {
        const string queued = "spotify:track:abcdefghijklmnopqrstuv";
        using var fixture = new Fixture(manual: true); var plays = new List<string>();
        var current = "spotify:track:1234567890123456789012";
        using var spotify = fixture.Create(async r =>
        {
            if (r.Method == HttpMethod.Put)
            {
                var body = await r.Content!.ReadAsStringAsync();
                plays.Add(body);
                var viaContext = body.Contains("context_uri");
                if (viaContext && contextAnswer != 204) return new HttpResponseMessage((HttpStatusCode)contextAnswer);
                // Spotify answers 204 to a context offset it can't find, and then plays nothing
                current = !viaContext || contextPlays ? queued : "";
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            return Json(r.RequestUri!.AbsolutePath.EndsWith("queue")
                ? "{\"queue\":[{\"uri\":\"" + queued + "\",\"name\":\"Queued\",\"artists\":[]}]}"
                : current.Length == 0 ? "{\"item\":null,\"is_playing\":false}"
                : "{\"item\":{\"uri\":\"" + current + "\",\"name\":\"Current\",\"artists\":[]},\"is_playing\":true"
                  + (context is null ? "" : ",\"context\":{\"type\":\"x\",\"uri\":\"" + context + "\"}") + "}");
        });
        Assert.True((await spotify.Act("play-queued", queued, default)).Ok);
        var last = JsonNode.Parse(plays[^1])!;
        if (inContext)
        {
            Assert.Single(plays);
            Assert.Equal(context, (string?)last["context_uri"]);
            Assert.Equal(queued, (string?)last["offset"]!["uri"]);
        }
        else Assert.Equal(queued, (string?)last["uris"]![0]);
        Assert.Equal(queued, current);
        // the context stays on the computer
        Assert.DoesNotContain("context", (await spotify.Snapshot(default)).ToJsonString());
    }

    // #1283: idle Spotify gives 204 on currently-playing and 404 on the queue
    [Fact]
    public async Task AnIdleSpotifyIsConnectedWithNothingPlayingAndAnEmptyQueue()
    {
        using var fixture = new Fixture(manual: true);
        using var spotify = fixture.Create(r => Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/queue")
            ? Json("""{"error":{"status":404,"message":"No active device found"}}""", HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.NoContent)));
        var snap = await spotify.Snapshot(default);
        Assert.True(snap["connected"]!.GetValue<bool>());
        Assert.Null(snap["current"]);
        Assert.Empty(snap["queue"]!.AsArray());
        Assert.Null(snap["error"]);
    }

    [Theory]
    [InlineData(true, 404)]  // playing, so a real error
    [InlineData(false, 403)] // idle but refused
    [InlineData(false, 500)]
    public async Task AnyOtherQueueFailureStaysAnError(bool somethingPlaying, int queueStatus)
    {
        using var fixture = new Fixture(manual: true);
        using var spotify = fixture.Create(r => Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/queue")
            ? Json("{}", (HttpStatusCode)queueStatus)
            : somethingPlaying
                ? Json("""{"is_playing":true,"item":{"uri":"spotify:track:1111111111111111111111","name":"Song","artists":[]}}""")
                : new HttpResponseMessage(HttpStatusCode.NoContent)));
        var snap = await spotify.Snapshot(default);
        Assert.False(snap["connected"]!.GetValue<bool>());
        Assert.Contains("HTTP " + queueStatus, snap["error"]!.GetValue<string>());
    }

    // #1283: slow switch shouldn't fall back to plain uris (drops the playlist, #441)
    [Theory]
    [InlineData(5, false, false, false)]  // switches after 1.5 s
    [InlineData(99, false, false, false)] // never switches
    [InlineData(99, true, false, true)]   // paused = stopped, fall back
    [InlineData(5, false, true, false)]   // was paused, switches after 1.5 s
    [InlineData(99, false, true, true)]   // was paused and stays paused on the old track
    [InlineData(99, false, false, false, 9)] // one pause on the last look isn't a stop
    public async Task A_slow_switch_inside_the_playlist_keeps_the_playlist(int looksBeforeSwitch, bool pausesInstead, bool pausedBefore, bool playsAlone, int pauseOnLook = -1)
    {
        const string queued = "spotify:track:abcdefghijklmnopqrstuv", previous = "spotify:track:1234567890123456789012";
        using var fixture = new Fixture(manual: true); var plays = new List<string>();
        var looks = -1; // don't count the snapshot before the play
        using var spotify = fixture.Create(async r =>
        {
            if (r.Method == HttpMethod.Put)
            {
                plays.Add(await r.Content!.ReadAsStringAsync());
                if (plays.Count == 1) looks = 0; else looksBeforeSwitch = 0; // fallback plays right away
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            if (r.RequestUri!.AbsolutePath.EndsWith("queue"))
                return Json("{\"queue\":[{\"uri\":\"" + queued + "\",\"name\":\"Queued\",\"artists\":[]}]}");
            var switched = looks >= 0 && looks++ >= looksBeforeSwitch;
            return Json("{\"item\":{\"uri\":\"" + (switched ? queued : previous) + "\",\"name\":\"Song\",\"artists\":[]},"
                + "\"is_playing\":" + (!switched && (pausedBefore || (looks > 0 && pausesInstead) || looks == pauseOnLook + 1) ? "false" : "true")
                + ",\"context\":{\"type\":\"playlist\",\"uri\":\"spotify:playlist:37i9dQZF1DXcBWIGoYBM5M\"}}");
        });
        Assert.True((await spotify.Act("play-queued", queued, default)).Ok);
        Assert.Contains("context_uri", plays[0]);
        Assert.Equal(playsAlone ? 2 : 1, plays.Count);
        if (playsAlone) Assert.Equal(queued, (string?)JsonNode.Parse(plays[1])!["uris"]![0]);
    }

    [Fact]
    public async Task RateLimitSuppressesRepeatedHttpRequests()
    {
        using var fixture=new Fixture(manual:true);var calls=0;
        using var spotify=fixture.Create(_=>{calls++;var r=Json("{}",HttpStatusCode.TooManyRequests);r.Headers.RetryAfter=new(TimeSpan.FromSeconds(30));return Task.FromResult(r);});
        Assert.False((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());
        Assert.False((await spotify.Act("favorite",null,default)).Ok);
        Assert.Equal(1,calls);
    }

    // #1238: a refusal says Spotify's own reason, and for 403 what usually causes it
    [Theory]
    [InlineData(403, "{\"error\":{\"status\":403,\"message\":\"Premium required\"}}", "HTTP 403 (Premium required)", "owner needs Spotify Premium")]
    [InlineData(403, "User not registered in the Developer Dashboard", "HTTP 403;", "User Management")]
    [InlineData(404, "{\"error\":{\"status\":404,\"message\":\"Player command failed: No active device found\"}}", "(Player command failed: No active device found)", "active player")]
    [InlineData(400, "{\"error\":\"invalid_request\"}", "HTTP 400 (invalid_request)", "active player")]
    [InlineData(500, null, "HTTP 500;", "active player")]
    public void ARefusalNamesSpotifysReason(int status, string? body, string has, string hint)
    {
        var message = SpotifyControl.Refusal(status, body);
        Assert.Contains(has, message);
        Assert.Contains(hint, message);
    }

    [Fact]
    public void ALongOrMultilineReasonIsCutToOneShortLine()
    {
        // a JSON "\n" in the message: Spotify's text must not reach the screen as two lines
        var message = SpotifyControl.Refusal(403, "{\"error\":{\"message\":\"line\\nbreak " + new string('x', 300) + "\"}}");
        Assert.DoesNotContain('\n', message);
        // JSON "\u2028" (line separator) is not a control character but would break the line all the same
        Assert.Contains("(Premium required)", SpotifyControl.Refusal(403, "{\"error\":{\"message\":\"Premium\\u2028required\"}}"));
        // cut at 120 characters, but never between the two halves of an emoji
        var emoji = SpotifyControl.Refusal(403, "{\"error\":{\"message\":\"" + new string('x', 119) + "\\ud83c\\udfb5 more\"}}");
        Assert.DoesNotContain("x\ud83c…", emoji);
        Assert.Contains(new string('x', 119) + "…", emoji);
        Assert.Contains("…", message);
    }

    [Theory]
    [InlineData("spotify:track:1234567890123456789012",true)]
    [InlineData("https://example.com/",false)]
    [InlineData("spotify:playlist:../../token",false)]
    public void PlaybackTargetsAreSpotifyUrisOnly(string uri,bool valid)=>Assert.Equal(valid,SpotifyControl.PlaybackUri(uri));

    [Fact]
    public async Task ClientChangesInvalidateSnapshotReconnectClearsRateLimitAndEmptyRefreshPreservesToken()
    {
        using var fixture = new Fixture(manual: true);
        var rateLimit = false;
        var tokenCalls = 0;
        using var spotify = fixture.Create(req =>
        {
            if (req.RequestUri!.Host == "accounts.spotify.com")
            {
                tokenCalls++;
                return Task.FromResult(tokenCalls == 1
                    ? Json("""{"access_token":"a1","refresh_token":"keep-refresh","expires_in":30}""")
                    : Json("""{"access_token":"a2","refresh_token":"","expires_in":30}"""));
            }
            if (rateLimit)
            {
                var r429 = Json("{}", HttpStatusCode.TooManyRequests);
                r429.Headers.RetryAfter = new(TimeSpan.FromSeconds(120));
                return Task.FromResult(r429);
            }
            return Task.FromResult(req.RequestUri.AbsolutePath.EndsWith("/queue")
                ? Json("""{"queue":[]}""")
                : Json("""{"is_playing":true,"item":{"uri":"spotify:track:1111111111111111111111","name":"Song","artists":[]}}"""));
        });

        Assert.True((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());

        // Changing clientId invalidates cached snapshot immediately
        File.WriteAllText(fixture.Config.Path, JsonSerializer.Serialize(new { controls = new { spotifyClientId = "other-client" } }));
        File.SetLastWriteTimeUtc(fixture.Config.Path, DateTime.UtcNow.AddMinutes(1));
        Assert.False((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());

        // Rate limit lockout is cleared on PKCE Complete, and empty refresh_token="" preserves keep-refresh across refreshes
        File.WriteAllText(fixture.Config.Path, JsonSerializer.Serialize(new { controls = new { spotifyClientId = "pkce-client", spotifyToken = "temp-tok" } }));
        File.SetLastWriteTimeUtc(fixture.Config.Path, DateTime.UtcNow.AddMinutes(2));
        rateLimit = true;
        Assert.False((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());
        rateLimit = false;
        await spotify.Disconnect(default);
        File.WriteAllText(fixture.Config.Path, JsonSerializer.Serialize(new { controls = new { spotifyClientId = "pkce-client" } }));
        File.SetLastWriteTimeUtc(fixture.Config.Path, DateTime.UtcNow.AddMinutes(3));
        var state = QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString();
        Assert.True(await spotify.Complete(state, "code", default));
        Assert.True((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());
        Assert.Equal(3, tokenCalls); // 1 Complete + 2 refreshes (proving second refresh kept "keep-refresh")
    }

    // #1283: the Spotify library widget

    private const string Mine = "spotify:playlist:000000000000000000mine", Theirs = "spotify:playlist:00000000000000000their";
    private static string Track(int n) => "spotify:track:" + n.ToString().PadLeft(22, '0');
    private static string Items(IEnumerable<string> entries, bool next) =>
        "{\"items\":[" + string.Join(",", entries) + "],\"next\":" + (next ? "\"https://api.spotify.com/v1/next\"" : "null") + "}";
    private static string TrackJson(string uri) => "{\"uri\":\"" + uri + "\",\"name\":\"N\",\"artists\":[{\"name\":\"A\"}],\"popularity\":5,\"album\":{\"images\":[]}}";

    // fake Spotify: two playlists (one not ours, 403s on items), 120 liked songs, 10 tracks per playlist
    private static Func<HttpRequestMessage, Task<HttpResponseMessage>> FakeLibrary(List<string> asked, List<string>? plays = null) => async r =>
    {
        asked.Add(r.Method + " " + r.RequestUri!.PathAndQuery);
        if (r.Method == HttpMethod.Put) { plays?.Add(await r.Content!.ReadAsStringAsync()); return new HttpResponseMessage(HttpStatusCode.NoContent); }
        var path = r.RequestUri.AbsolutePath;
        var offset = int.Parse(QueryHelpers.ParseQuery(r.RequestUri.Query)["offset"].ToString());
        if (path.EndsWith("/me/playlists"))
            return Json(Items([
                "{\"uri\":\"" + Mine + "\",\"name\":\"Mine\",\"owner\":{\"display_name\":\"Me\",\"email\":\"x@y\"},\"images\":[{\"url\":\"https://i.scdn.co/image/pl\",\"width\":null}]}",
                "{\"uri\":\"" + Theirs + "\",\"name\":\"Theirs\",\"owner\":{\"display_name\":\"Spotify\"},\"images\":[]}"], false));
        if (path.EndsWith("/playlists/00000000000000000their/items")) return Json("{\"error\":{\"status\":403,\"message\":\"Forbidden\"}}", HttpStatusCode.Forbidden);
        if (path.EndsWith("/playlists/000000000000000000mine/items"))
            return Json(Items(Enumerable.Range(1, 10).Select(n => "{\"item\":" + TrackJson(Track(n)) + "}")
                .Append("{\"item\":{\"uri\":\"spotify:local:Artist:Album:Song:180\",\"name\":\"Local\",\"artists\":[]}}"), false));
        if (path.EndsWith("/me/tracks"))
            return Json(Items(Enumerable.Range(offset + 1, Math.Min(50, 120 - offset)).Select(n => "{\"track\":" + TrackJson(Track(1000 + n)) + "}"), offset + 50 < 120));
        return Json("{}", HttpStatusCode.NotFound);
    };

    [Fact]
    public async Task TheLibraryIsClosedUntilTheWidgetIsOnAnEnabledPage()
    {
        using var fixture = new Fixture(manual: true); var asked = new List<string>();
        using var spotify = fixture.Create(FakeLibrary(asked));
        Assert.Equal(SpotifyControl.NoLibraryWidget, (await spotify.Library("playlists", null, 0, default))["error"]!.GetValue<string>());
        Assert.False((await spotify.Act("play-playlist", Mine, default)).Ok);
        Assert.Empty(asked);
        // scopes only requested with the widget
        Assert.DoesNotContain("playlist-read-private", Uri.UnescapeDataString(spotify.Begin()));
        var json = JsonNode.Parse(File.ReadAllText(fixture.Config.Path))!; json["pages"] = LibraryPage();
        File.WriteAllText(fixture.Config.Path, json.ToJsonString()); File.SetLastWriteTimeUtc(fixture.Config.Path, DateTime.UtcNow.AddMinutes(1));
        var scopes = QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["scope"].ToString().Split(' ');
        Assert.Contains("playlist-read-private", scopes); Assert.Contains("playlist-read-collaborative", scopes); Assert.Contains("user-library-read", scopes);
        Assert.Contains("user-modify-playback-state", scopes);
    }

    [Fact]
    public async Task AnAccountConnectedWithoutTheScopesIsAskedToReconnectNotRefusedEachRead()
    {
        using var fixture = new Fixture(library: true); var asked = new List<string>(); var scope = "user-read-playback-state user-modify-playback-state";
        using var spotify = fixture.Create(r => r.RequestUri!.Host == "accounts.spotify.com"
            ? Task.FromResult(Json("{\"access_token\":\"a\",\"refresh_token\":\"r\",\"expires_in\":3600,\"scope\":\"" + scope + "\"}"))
            : r.RequestUri.AbsolutePath.Contains("/me/player") ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent)) : FakeLibrary(asked)(r));
        Assert.True(await spotify.Complete(QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString(), "code", default));
        var page = await spotify.Library("playlists", null, 0, default);
        Assert.True(page["connected"]!.GetValue<bool>()); Assert.True(page["reconnect"]!.GetValue<bool>());
        Assert.Equal(SpotifyControl.LibraryReconnect, page["error"]!.GetValue<string>());
        Assert.Empty(asked);
        // settings note comes from state
        Assert.True((await spotify.Snapshot(default))["libraryReconnect"]!.GetValue<bool>());
        // after reconnect it reads and the note is gone
        scope += " " + SpotifyControl.LibraryScopes;
        Assert.True(await spotify.Complete(QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString(), "code", default));
        Assert.Equal(2, (await spotify.Library("playlists", null, 0, default))["items"]!.AsArray().Count);
        Assert.Null((await spotify.Snapshot(default))["libraryReconnect"]);
    }

    [Fact]
    public async Task TheReconnectNoteShowsWhileSpotifyIsRateLimited()
    {
        using var fixture = new Fixture(library: true);
        using var spotify = fixture.Create(r => Task.FromResult(r.RequestUri!.Host == "accounts.spotify.com"
            ? Json("{\"access_token\":\"a\",\"refresh_token\":\"r\",\"expires_in\":3600,\"scope\":\"user-modify-playback-state\"}")
            : new HttpResponseMessage((HttpStatusCode)429)));
        Assert.True(await spotify.Complete(QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString(), "code", default));
        var state = await spotify.Snapshot(default);
        Assert.False(state["connected"]!.GetValue<bool>());
        Assert.True(state["libraryReconnect"]!.GetValue<bool>());
    }

    [Fact]
    public async Task PagesAreCappedAndCarryOnlyIdsNamesArtistsAndCovers()
    {
        using var fixture = new Fixture(manual: true, library: true); var asked = new List<string>();
        using var spotify = fixture.Create(FakeLibrary(asked));
        var playlists = await spotify.Library("playlists", null, 0, default);
        var mine = playlists["items"]![0]!.AsObject();
        Assert.Equal(["id", "name", "artist", "image"], mine.Select(p => p.Key));
        Assert.Equal("Me", mine["artist"]!.GetValue<string>()); // owner name only
        Assert.Equal("https://i.scdn.co/image/pl", mine["image"]!.GetValue<string>());
        var liked = await spotify.Library("liked", null, 0, default);
        Assert.Equal(SpotifyControl.LibraryPageSize, liked["items"]!.AsArray().Count);
        Assert.True(liked["more"]!.GetValue<bool>());
        Assert.False((await spotify.Library("liked", null, 2, default))["more"]!.GetValue<bool>());
        Assert.Contains(asked, a => a.Contains("/me/tracks?limit=50&offset=100"));
        Assert.DoesNotContain("popularity", liked.ToJsonString());
        // past the cap
        var count = asked.Count;
        Assert.False((await spotify.Library("liked", null, SpotifyControl.TrackPages, default))["connected"]!.GetValue<bool>());
        Assert.False((await spotify.Library("playlists", null, SpotifyControl.PlaylistPages, default))["connected"]!.GetValue<bool>());
        // cached
        await spotify.Library("liked", null, 0, default);
        Assert.Equal(count, asked.Count);
        // local files are skipped
        var tracks = await spotify.Library("playlist", Mine, 0, default);
        Assert.Equal(10, tracks["items"]!.AsArray().Count);
        Assert.Contains(asked, a => a.StartsWith("GET /v1/playlists/000000000000000000mine/items?"));
    }

    [Fact]
    public async Task OnlyAPlaylistOrTrackTheAgentHandedOutIsPlayed()
    {
        using var fixture = new Fixture(manual: true, library: true); var asked = new List<string>(); var plays = new List<string>();
        using var spotify = fixture.Create(FakeLibrary(asked, plays));
        // nothing listed yet
        Assert.False((await spotify.Library("playlist", Mine, 0, default))["connected"]!.GetValue<bool>());
        Assert.False((await spotify.Act("play-playlist", Mine, default)).Ok);
        Assert.False((await spotify.Act("play-track", Track(1), default, Mine)).Ok);
        Assert.False((await spotify.Act("play-track", Track(1001), default)).Ok);
        Assert.Empty(asked);

        await spotify.Library("playlists", null, 0, default);
        Assert.True((await spotify.Act("play-playlist", Mine, default)).Ok);
        Assert.Equal(Mine, (string?)JsonNode.Parse(plays[^1])!["context_uri"]);
        // track must come from that playlist
        await spotify.Library("playlist", Mine, 0, default);
        Assert.False((await spotify.Act("play-track", Track(1), default, Theirs)).Ok);
        Assert.False((await spotify.Act("play-track", Track(99), default, Mine)).Ok);
        Assert.True((await spotify.Act("play-track", Track(3), default, Mine)).Ok);
        var inPlaylist = JsonNode.Parse(plays[^1])!;
        Assert.Equal(Mine, (string?)inPlaylist["context_uri"]); Assert.Equal(Track(3), (string?)inPlaylist["offset"]!["uri"]);
        // liked song plays with the rest of the page
        await spotify.Library("liked", null, 0, default);
        Assert.True((await spotify.Act("play-track", Track(1048), default)).Ok);
        Assert.Equal([Track(1048), Track(1049), Track(1050)], JsonNode.Parse(plays[^1])!["uris"]!.AsArray().Select(u => (string?)u));
        Assert.Equal(3, plays.Count);
        // disconnect clears the cache
        Assert.NotEqual(0, spotify.LibraryCached);
        await spotify.Disconnect(default);
        Assert.Equal(0, spotify.LibraryCached);
        Assert.False((await spotify.Act("play-playlist", Mine, default)).Ok);
        Assert.Equal(3, plays.Count);
    }

    [Fact]
    public async Task APlayWaitingOnAReconnectIsNotSentToTheNewAccount()
    {
        using var fixture = new Fixture(library: true); var asked = new List<string>(); var plays = new List<string>();
        var fake = FakeLibrary(asked, plays); TaskCompletionSource? hold = null;
        using var spotify = fixture.Create(async r =>
        {
            if (r.RequestUri!.Host != "accounts.spotify.com") return await fake(r);
            if (hold is { } wait) await wait.Task;
            return Json("{\"access_token\":\"a\",\"refresh_token\":\"r\",\"expires_in\":3600,\"scope\":\"user-modify-playback-state " + SpotifyControl.LibraryScopes + "\"}");
        });
        Assert.True(await spotify.Complete(QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString(), "code", default));
        await spotify.Library("playlists", null, 0, default);
        // the reconnect holds the token gate, the play waits behind it
        hold = new();
        var reconnect = spotify.Complete(QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString(), "code", default);
        var play = spotify.Act("play-playlist", Mine, default);
        hold.SetResult();
        Assert.True(await reconnect);
        Assert.False((await play).Ok);
        Assert.Empty(plays);
    }

    private static void Rewrite(Fixture fixture, Action<JsonNode> change, int minutes)
    {
        var json = JsonNode.Parse(File.ReadAllText(fixture.Config.Path))!; change(json);
        File.WriteAllText(fixture.Config.Path, json.ToJsonString()); File.SetLastWriteTimeUtc(fixture.Config.Path, DateTime.UtcNow.AddMinutes(minutes));
    }

    [Fact]
    public async Task LibraryPagesLeaveMemoryWithoutAnotherRead()
    {
        using var fixture = new Fixture(manual: true, library: true); var asked = new List<string>();
        using var spotify = fixture.Create(FakeLibrary(asked));
        // gone before 15 min
        await spotify.Library("playlists", null, 0, default);
        spotify.ClockSkew = 15 * 60_000 - SpotifyControl.LibrarySweep + 1;
        spotify.SweepLibrary();
        Assert.Equal(0, spotify.LibraryCached);
        // another manual token
        await spotify.Library("playlists", null, 0, default);
        Assert.NotEqual(0, spotify.LibraryCached);
        Rewrite(fixture, j => j["controls"]!["spotifyToken"] = "other-token", 1);
        spotify.SweepLibrary();
        Assert.Equal(0, spotify.LibraryCached);
        // widget taken off its page
        await spotify.Library("playlists", null, 0, default);
        Assert.NotEqual(0, spotify.LibraryCached);
        Rewrite(fixture, j => j["pages"]![0]!["widgets"] = new JsonArray(), 2);
        spotify.SweepLibrary();
        Assert.Equal(0, spotify.LibraryCached);
    }

    [Fact]
    public async Task AReadStillOnItsWayWhenSpotifyDisconnectsIsNotKept()
    {
        using var fixture = new Fixture(manual: true, library: true); var asked = new List<string>();
        var fake = FakeLibrary(asked); var hold = new TaskCompletionSource();
        using var spotify = fixture.Create(async r => { await hold.Task; return await fake(r); });
        var read = spotify.Library("playlists", null, 0, default);
        await spotify.Disconnect(default);
        hold.SetResult();
        Assert.False((await read)["connected"]!.GetValue<bool>());
        Assert.Equal(0, spotify.LibraryCached);
    }

    [Fact]
    public async Task AnOpenPlaylistStaysPlayableAfterThePlaylistsPageExpires()
    {
        using var fixture = new Fixture(manual: true, library: true); var asked = new List<string>(); var plays = new List<string>();
        using var spotify = fixture.Create(FakeLibrary(asked, plays));
        await spotify.Library("playlists", null, 0, default);
        await spotify.Library("playlist", Mine, 0, default);
        // the widget rereads the open playlist at 10 min; the playlists page expires at 15
        spotify.ClockSkew = 10 * 60_000;
        Assert.True((await spotify.Library("playlist", Mine, 0, default))["connected"]!.GetValue<bool>());
        spotify.ClockSkew = 20 * 60_000;
        Assert.True((await spotify.Library("playlist", Mine, 0, default))["connected"]!.GetValue<bool>());
        Assert.True((await spotify.Act("play-track", Track(3), default, Mine)).Ok);
        Assert.True((await spotify.Act("play-playlist", Mine, default)).Ok);
        // nothing read for 15 min: gone
        spotify.ClockSkew = 40 * 60_000;
        Assert.False((await spotify.Act("play-playlist", Mine, default)).Ok);
        Assert.Equal(2, plays.Count);
    }

    [Fact]
    public async Task SomeoneElsesPlaylistSaysWhyItHasNoTracksAndCanStillBePlayed()
    {
        using var fixture = new Fixture(library: true); var asked = new List<string>(); var plays = new List<string>();
        var fake = FakeLibrary(asked, plays);
        using var spotify = fixture.Create(r => r.RequestUri!.Host == "accounts.spotify.com"
            ? Task.FromResult(Json("{\"access_token\":\"a\",\"refresh_token\":\"r\",\"expires_in\":3600,\"scope\":\"user-modify-playback-state " + SpotifyControl.LibraryScopes + "\"}"))
            : fake(r));
        Assert.True(await spotify.Complete(QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString(), "code", default));
        await spotify.Library("playlists", null, 0, default);
        var theirs = await spotify.Library("playlist", Theirs, 0, default);
        Assert.True(theirs["connected"]!.GetValue<bool>());
        Assert.Equal(SpotifyControl.NotOwnPlaylist, theirs["note"]!.GetValue<string>());
        Assert.Empty(theirs["items"]!.AsArray());
        Assert.True((await spotify.Act("play-playlist", Theirs, default)).Ok);
    }
}
