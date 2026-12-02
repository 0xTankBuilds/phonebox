using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>The GitHub stars widget's reads: which repositories, when, what GitHub's answers do, and the kept history.</summary>
public sealed class GitHubStarsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"phonebox-stars-{Guid.NewGuid():N}");
    private string ConfigPath => Path.Combine(_dir, "config.json");
    private string HistoryPath => Path.Combine(_dir, "github-stars.json");
    private DateTimeOffset _now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private readonly List<HttpRequestMessage> _asked = [];
    private Func<HttpRequestMessage, HttpResponseMessage> _answer = _ => Stars(100);
    private int _tokenAsks;
    private string? _token;

    public GitHubStarsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(respond(request));
    }

    private static HttpResponseMessage Stars(int n) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($$"""{ "full_name": "x/y", "stargazers_count": {{n}}, "private": false }""", Encoding.UTF8, "application/json"),
    };

    private (GitHubStars Stars, ConfigStore Store) Make(string widgets)
    {
        var store = new ConfigStore(ConfigPath);
        Assert.Null(store.Save(Config(widgets)));
        var stars = new GitHubStars(store, NullLogger.Instance, new Handler(r => { _asked.Add(r); return _answer(r); }),
            _ => { _tokenAsks++; return Task.FromResult(_token); }, () => _now, HistoryPath);
        return (stars, store);
    }

    private static string Config(string widgets, bool enabled = true) => $$"""
        { "pages": [ { "id": "p", "title": "P", "enabled": {{(enabled ? "true" : "false")}}, "widgets": [ {{widgets}} ] },
                     { "id": "q", "title": "Q", "widgets": [ { "type": "clock", "x": 0, "y": 0, "w": 4, "h": 3 } ] } ] }
        """;

    private static string Widget(params string[] repos) =>
        $$"""{ "type": "github-stars", "x": 0, "y": 0, "w": 4, "h": 3, "options": { "repos": [ {{string.Join(", ", repos.Select(r => "\"" + r + "\""))}} ] } }""";

    private IEnumerable<string> AskedPaths => _asked.Select(r => r.RequestUri!.AbsolutePath);

    [Theory]
    [InlineData("ersinkoc/phonebox", "ersinkoc/phonebox")]
    [InlineData(" https://github.com/ersinkoc/phonebox/ ", "ersinkoc/phonebox")]
    [InlineData("github.com/dotnet/runtime.git", "dotnet/runtime")]
    [InlineData("a-b/c.d_e-f", "a-b/c.d_e-f")]
    [InlineData("-bad/repo", null)]
    [InlineData("bad-/repo", null)]
    [InlineData("a--b/repo", null)]
    [InlineData("owner/..", null)]
    [InlineData("owner/.", null)]
    [InlineData("owner/repo/extra", null)]
    [InlineData("../etc/passwd", null)]
    [InlineData("owner/re po", null)]
    [InlineData("owner", null)]
    [InlineData("https://evil.example/owner/repo", null)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/r", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/r")] // 39
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/r", null)] // 40
    public void ARepositoryIsOwnerAndNameByGitHubsRules(string text, string? expected) =>
        Assert.Equal(expected, GitHubStars.Normalize(text));

    [Fact]
    public async Task OnlyARepositoryThatPassesThePatternIsAsked()
    {
        var (stars, store) = Make(Widget("../../user", "owner/re po", "ersinkoc/phonebox"));
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(["/repos/ersinkoc/phonebox"], AskedPaths);
        Assert.All(_asked, r => Assert.Equal("api.github.com", r.RequestUri!.Host));
        Assert.Equal(["ersinkoc/phonebox"], stars.Snapshot(store.Get()).Select(r => r.Repo));
    }

    [Fact]
    public async Task ARepositoryIsAskedOnlyWhileAWidgetOnAnEnabledPageListsIt()
    {
        var (stars, store) = Make("""{ "type": "clock", "x": 0, "y": 0, "w": 4, "h": 3 }""");
        await stars.PollAsync(CancellationToken.None);
        Assert.Empty(_asked);
        Assert.Null(store.Save(Config(Widget("ersinkoc/phonebox"), enabled: false)));
        await stars.PollAsync(CancellationToken.None);
        Assert.Empty(_asked);
        Assert.Null(store.Save(Config(Widget("ersinkoc/phonebox"))));
        await stars.PollAsync(CancellationToken.None);
        Assert.Single(_asked);
        // read: not asked again before the interval, then asked again after it
        await stars.PollAsync(CancellationToken.None);
        Assert.Single(_asked);
        _now += GitHubStars.Interval;
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(2, _asked.Count);
        // the widget goes: nothing more is asked, and the phone gets nothing for it
        Assert.Null(store.Save(Config("""{ "type": "clock", "x": 0, "y": 0, "w": 4, "h": 3 }""")));
        _now += GitHubStars.Interval;
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(2, _asked.Count);
        Assert.Empty(stars.Snapshot(store.Get()));
    }

    [Fact]
    public async Task ARepositoryInASmartStackCounts()
    {
        var (stars, _) = Make($$"""{ "type": "stack", "x": 0, "y": 0, "w": 4, "h": 3, "options": { "widgets": [ { "id": "c1", "type": "github-stars", "options": { "repos": [ "ersinkoc/phonebox" ] } } ] } }""");
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(["/repos/ersinkoc/phonebox"], AskedPaths);
    }

    [Fact]
    public async Task AMissingRepositoryIsNotFoundAndNeverAskedWithTheToken()
    {
        _token = "gho_secret";
        _answer = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        var (stars, store) = Make(Widget("someone/private-repo"));
        await stars.PollAsync(CancellationToken.None);
        Assert.Single(_asked);
        Assert.Null(_asked[0].Headers.Authorization);
        Assert.Equal(0, _tokenAsks);
        var repo = Assert.Single(stars.Snapshot(store.Get()));
        Assert.Equal("notFound", repo.Error);
        Assert.Null(repo.Stars);
    }

    [Fact]
    public async Task AServerErrorIsAskedAgainWithTheGhToken()
    {
        _token = "gho_secret";
        _answer = r => r.Headers.Authorization is null ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Stars(42);
        var (stars, store) = Make(Widget("ersinkoc/phonebox"));
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(2, _asked.Count);
        Assert.Equal("Bearer gho_secret", _asked[1].Headers.Authorization!.ToString());
        Assert.Equal(42, Assert.Single(stars.Snapshot(store.Get())).Stars);
    }

    [Fact]
    public async Task GitHubsRateLimitStopsEveryReadUntilItsReset()
    {
        var reset = _now.AddMinutes(10);
        _answer = _ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.Forbidden);
            r.Headers.Add("x-ratelimit-remaining", "0");
            r.Headers.Add("x-ratelimit-reset", reset.ToUnixTimeSeconds().ToString());
            return r;
        };
        var (stars, store) = Make(Widget("a/one", "b/two"));
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(["/repos/a/one"], AskedPaths); // the limit is per address: the second one waits too
        Assert.Equal("rateLimited", stars.Snapshot(store.Get())[0].Error);
        _now = reset.AddSeconds(-1);
        await stars.PollAsync(CancellationToken.None);
        Assert.Single(_asked);
        _answer = _ => Stars(7);
        _now = reset.AddSeconds(1);
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(["/repos/a/one", "/repos/a/one", "/repos/b/two"], AskedPaths);
        Assert.All(stars.Snapshot(store.Get()), r => Assert.Equal(7, r.Stars));
    }

    [Fact]
    public async Task ARetryAfterIsWaitedOut()
    {
        _answer = _ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
            return r;
        };
        var (stars, _) = Make(Widget("a/one"));
        await stars.PollAsync(CancellationToken.None);
        _now = _now.AddSeconds(119);
        await stars.PollAsync(CancellationToken.None);
        Assert.Single(_asked);
        _now = _now.AddSeconds(2);
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public void AForbiddenAnswerWithoutLimitHeadersIsNotARateLimit()
    {
        var now = DateTimeOffset.UnixEpoch;
        Assert.Null(GitHubStars.RateLimitedUntil(new(403, null, 12, 0, null), now));
        Assert.Equal(now + GitHubStars.RateLimitedWait, GitHubStars.RateLimitedUntil(new(403, null, 0, null, null), now));
        Assert.Equal(now.AddHours(1), GitHubStars.RateLimitedUntil(new(429, null, null, null, 99999), now)); // never past an hour
    }

    [Fact]
    public async Task AnAnswerOverTheLimitIsRefused()
    {
        _answer = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"stargazers_count\": 5, \"private\": false, \"pad\": \"" + new string('x', GitHubStars.MaxBytes) + "\"}"),
        };
        var (stars, store) = Make(Widget("a/one"));
        await stars.PollAsync(CancellationToken.None);
        var repo = Assert.Single(stars.Snapshot(store.Get()));
        Assert.Null(repo.Stars);
        Assert.Equal("other", repo.Error);
        // an answer just under it is read
        _answer = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"stargazers_count\": 5, \"private\": false, \"pad\": \"" + new string('x', GitHubStars.MaxBytes - 64) + "\"}"),
        };
        _now += GitHubStars.Interval;
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(5, Assert.Single(stars.Snapshot(store.Get())).Stars);
    }

    /// <summary>A stream that can't tell its length, so the answer comes without a Content-Length.</summary>
    private sealed class Unsized(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    [Fact]
    public async Task AnAnswerWithoutALengthIsCutOffAtTheLimitToo()
    {
        var big = Encoding.UTF8.GetBytes("{\"stargazers_count\": 5, \"private\": false, \"pad\": \"" + new string('x', GitHubStars.MaxBytes) + "\"}");
        _answer = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Unsized(big)) };
        var (stars, store) = Make(Widget("a/one"));
        await stars.PollAsync(CancellationToken.None);
        Assert.Single(_asked);
        var repo = Assert.Single(stars.Snapshot(store.Get()));
        Assert.Null(repo.Stars);
        Assert.Equal("other", repo.Error);
    }

    [Fact]
    public async Task ANetworkFailureBacksOff()
    {
        _answer = _ => throw new HttpRequestException("down");
        var (stars, store) = Make(Widget("a/one"));
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal("network", Assert.Single(stars.Snapshot(store.Get())).Error);
        _now += GitHubStars.FirstRetry - TimeSpan.FromSeconds(1);
        await stars.PollAsync(CancellationToken.None);
        Assert.Single(_asked);
        _now += TimeSpan.FromSeconds(2);
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task OnlyTheFirstEightRepositoriesAreRead()
    {
        var repos = Enumerable.Range(1, 10).Select(i => $"owner/repo{i}").ToArray();
        var (stars, store) = Make(Widget(repos[..6]) + ", " + Widget([.. repos[4..], "OWNER/REPO1"]).Replace("\"x\": 0", "\"x\": 4"));
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(GitHubStars.MaxRepos, _asked.Count);
        var snap = stars.Snapshot(store.Get());
        Assert.Equal(10, snap.Count); // each once in any letter case
        Assert.Equal(["tooMany", "tooMany"], snap.Skip(8).Select(r => r.Error));
    }

    [Fact]
    public async Task TheChangesComeFromYesterdaysAndAWeekOldCount()
    {
        var (stars, store) = Make(Widget("ersinkoc/phonebox"));
        _answer = _ => Stars(9000);
        await stars.PollAsync(CancellationToken.None);
        var first = Assert.Single(stars.Snapshot(store.Get()));
        Assert.Equal((9000, null, null), (first.Stars!.Value, first.Today, first.Week)); // no baseline: no change shown
        // a later read the same day replaces that day's count
        _answer = _ => Stars(9050);
        _now += GitHubStars.Interval;
        await stars.PollAsync(CancellationToken.None);
        Assert.Null(stars.Snapshot(store.Get())[0].Today);
        // the next day: the change since yesterday's last count
        _answer = _ => Stars(9100);
        _now = _now.AddDays(1);
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(50, stars.Snapshot(store.Get())[0].Today);
        // 7 days after the first: the week's change and how many days it covers; stars can also go down
        _answer = _ => Stars(9020);
        _now = _now.AddDays(6);
        await stars.PollAsync(CancellationToken.None);
        var week = stars.Snapshot(store.Get())[0];
        Assert.Equal((null, -30, 7), (week.Today, week.Week, week.WeekDays)); // no count yesterday: no day change
    }

    [Fact]
    public async Task TheHistoryOutlivesARestartAndAnUnreadableOneStartsOver()
    {
        var (stars, store) = Make(Widget("ersinkoc/phonebox"));
        await stars.PollAsync(CancellationToken.None);
        Assert.True(File.Exists(HistoryPath));
        // a new agent the next day reads the saved count
        _answer = _ => Stars(130);
        _now = _now.AddDays(1);
        var (again, _) = Make(Widget("ersinkoc/phonebox"));
        await again.PollAsync(CancellationToken.None);
        Assert.Equal(30, again.Snapshot(store.Get())[0].Today);
        // a corrupt file: no changes, the read still works, and the file is written again in good order
        File.WriteAllText(HistoryPath, "{ not json");
        _now = _now.AddDays(1);
        var (fresh, _) = Make(Widget("ersinkoc/phonebox"));
        await fresh.PollAsync(CancellationToken.None);
        var repo = fresh.Snapshot(store.Get())[0];
        Assert.Equal((130, null), (repo.Stars!.Value, repo.Today));
        Assert.Contains("\"ersinkoc/phonebox\"", File.ReadAllText(HistoryPath));
    }

    [Fact]
    public async Task TheHistoryKeepsAFortnight()
    {
        var (stars, _) = Make(Widget("ersinkoc/phonebox"));
        for (var day = 0; day < 30; day++)
        {
            _answer = _ => Stars(100 + day);
            await stars.PollAsync(CancellationToken.None);
            _now = _now.AddDays(1);
        }
        var text = File.ReadAllText(HistoryPath);
        Assert.Equal(GitHubStars.HistoryDays, System.Text.RegularExpressions.Regex.Matches(text, "\\d{4}-\\d{2}-\\d{2}").Count);
    }

    [Fact]
    public async Task APrivateRepositoryReadThroughTheTokenIsNotFound()
    {
        _token = "gho_secret";
        _answer = r => r.Headers.Authorization is null ? new HttpResponseMessage(HttpStatusCode.BadGateway)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{ "stargazers_count": 3, "private": true }""") };
        var (stars, store) = Make(Widget("me/secret"));
        await stars.PollAsync(CancellationToken.None);
        var repo = Assert.Single(stars.Snapshot(store.Get()));
        Assert.Equal(("notFound", (int?)null), (repo.Error, repo.Stars));
        Assert.False(File.Exists(HistoryPath)); // nothing of it is kept
    }

    /// <summary>A body that never comes: the read waits until it is cancelled.</summary>
    private sealed class Stalled : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task AStalledAnswerEndsAtTheDeadlineAndTheNextRepositoryIsRead()
    {
        _answer = r => r.RequestUri!.AbsolutePath.EndsWith("/slow")
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Stalled()) }
            : Stars(4);
        var (stars, store) = Make(Widget("a/slow", "b/fast"));
        stars.RequestDeadline = TimeSpan.FromMilliseconds(200);
        var round = stars.PollAsync(CancellationToken.None);
        Assert.Same(round, await Task.WhenAny(round, Task.Delay(TimeSpan.FromSeconds(10))));
        await round;
        var snap = stars.Snapshot(store.Get());
        Assert.Equal("network", snap[0].Error);
        Assert.Equal(4, snap[1].Stars);
    }

    [Fact]
    public async Task ARepositoryTakenOffTheListDuringARoundIsNotAsked()
    {
        var (stars, store) = Make(Widget("a/one", "b/two"));
        var answer = _answer;
        _answer = r =>
        {
            if (r.RequestUri!.AbsolutePath.EndsWith("/one")) Assert.Null(store.Save(Config(Widget("a/one"))));
            return answer(r);
        };
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(["/repos/a/one"], AskedPaths);
    }

    [Fact]
    public async Task AHistoryWithAWrongValueKeepsItsGoodCounts()
    {
        File.WriteAllText(HistoryPath, """{ "repos": { "ersinkoc/phonebox": { "2026-12-01": 90, "2026-11-30": "bad", "2026-11-29": null } } }""");
        var (stars, store) = Make(Widget("ersinkoc/phonebox"));
        await stars.PollAsync(CancellationToken.None);
        Assert.Equal(10, stars.Snapshot(store.Get())[0].Today); // 100 now, 90 yesterday
        File.WriteAllText(HistoryPath, "[1, 2, 3]");
        var (again, _) = Make(Widget("ersinkoc/phonebox"));
        await again.PollAsync(CancellationToken.None);
        Assert.Null(again.Snapshot(store.Get())[0].Today);
    }

    [Fact]
    public async Task OldCountsGoForEveryRepositoryEvenWithNoWidgetLeft()
    {
        File.WriteAllText(HistoryPath, """{ "repos": { "gone/repo": { "2026-11-01": 5, "2026-11-30": 6 }, "old/repo": { "2026-10-01": 1 } } }""");
        var (stars, _) = Make("""{ "type": "clock", "x": 0, "y": 0, "w": 4, "h": 3 }""");
        await stars.PollAsync(CancellationToken.None);
        Assert.Empty(_asked);
        var text = File.ReadAllText(HistoryPath);
        Assert.DoesNotContain("2026-11-01", text);
        Assert.DoesNotContain("old/repo", text);
        Assert.Contains("2026-11-30", text);
    }

    [Fact]
    public void TheWidgetsPathIsReadableOverWiFi() => Assert.True(Lan.AllowedOverLan(new PathString("/api/github-stars")));
}
