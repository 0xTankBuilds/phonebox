using Microsoft.AspNetCore.Http;
using PhoneBox.Agent;
using Xunit;

/// <summary>Settings › Updates › See changelog: the CHANGELOG.md sections between the installed version and the latest one.</summary>
public class UpdateChangelogTests
{
    private const string Repo = "ersinkoc/phonebox";

    private const string Text = """
# Changelog

## Unreleased

- not out yet

## 0.10.8 — 2026-12-02

- eight

## 0.10.7

- seven

## Notes on versions

- not a version

## 0.10.6 — 2026-12-01
- six
  - nested

## 0.10.5 — 2026-11-30

- five
""";

    private static UpdateService.Changelog Between(string from, string latest, string text = Text, string repo = Repo) =>
        UpdateService.ChangelogBetween(text, repo, from, latest);

    [Fact]
    public void ReadsTheVersionSectionsAndSkipsTheOthers()
    {
        var log = Between("0.10.0", "0.10.8");
        Assert.Equal(["0.10.8", "0.10.7", "0.10.6", "0.10.5"], log.Releases.Select(r => r.Version));
        var eight = log.Releases[0];
        Assert.Equal("2026-12-02", eight.Date);
        Assert.Equal("https://github.com/ersinkoc/phonebox/releases/tag/v0.10.8", eight.Url);
        Assert.Equal("- eight", eight.Notes); // blank lines around it trimmed, Unreleased not in it
        Assert.Null(log.Releases[1].Date);    // a heading without a date
        Assert.Equal("- seven", log.Releases[1].Notes); // a heading that is no version ends the section
        Assert.Equal("- six\n  - nested", log.Releases[2].Notes);
    }

    [Fact]
    public void KeepsTheVersionsAfterFromUpToLatestNewestFirst()
    {
        var log = Between("0.10.5", "0.10.7");
        Assert.Equal("0.10.5", log.From);
        Assert.Equal("0.10.7", log.Latest);
        Assert.Equal(["0.10.7", "0.10.6"], log.Releases.Select(r => r.Version));
    }

    [Fact]
    public void UpToDateGivesOnlyTheLatestSection()
    {
        Assert.Equal(["0.10.8"], Between("0.10.8", "0.10.8").Releases.Select(r => r.Version));
        Assert.Empty(Between("0.10.9", "0.10.9").Releases); // no section for the latest one
    }

    [Theory]
    [InlineData("ersinkoc/phonebox", true)]
    [InlineData("some-user/my.fork_2", true)]
    [InlineData("ersinkoc/phonebox/../x", false)]
    [InlineData("evil.com?/x", false)]
    [InlineData("phonebox", false)]
    public void TheLinkIsMadeOnlyFromAPlainRepo(string repo, bool link) =>
        Assert.Equal(link, Between("0.10.7", "0.10.8", repo: repo).Releases[0].Url is not null);

    [Theory]
    [InlineData("0.10.8", "0.10.4", "0.10.4")] // the phone app is older: its versions count too
    [InlineData("0.10.4", "0.10.8", "0.10.4")]
    [InlineData("0.10.8", null, "0.10.8")]     // no phone app known (or an iOS request)
    [InlineData("0.10.8-dev", "0.10.4", "0.10.4")]
    public void FromIsTheOlderOfAgentAndApp(string agent, string? app, string from) =>
        Assert.Equal(from, UpdateService.ChangelogFrom(agent, app));

    [Fact]
    public void LongNotesAreCutWithoutSplittingACharacter()
    {
        var max = UpdateService.MaxNotes;
        var body = new string('a', max - 1) + "😀" + "tail"; // the emoji is two chars across the limit
        var notes = Between("0.10.7", "0.10.8", $"## 0.10.8 — 2026-12-02\n{body}\n").Releases[0].Notes;
        Assert.True(notes.Length <= max + 1);
        Assert.StartsWith(new string('a', max - 1), notes);
        Assert.DoesNotContain("tail", notes);
        Assert.False(char.IsHighSurrogate(notes[^2]));
    }

    [Fact]
    public void KeepsAtMostThirtySectionsAndSaysSo()
    {
        var many = string.Concat(Enumerable.Range(1, 40).Select(i => $"## 1.0.{i} — 2026-01-01\n- n\n"));
        var log = Between("0.9.0", "1.0.40", many);
        Assert.Equal(30, log.Releases.Length);
        Assert.Equal("1.0.40", log.Releases[0].Version);
        Assert.True(log.More);
        Assert.Equal("https://github.com/ersinkoc/phonebox/releases", log.ReleasesUrl);
        Assert.False(Between("1.0.10", "1.0.40", many).More); // exactly 30
        Assert.False(Between("1.0.40", "1.0.40", many).More); // up to date: only the latest, nothing left out
        Assert.Null(Between("0.9.0", "1.0.40", many, "evil.com?/x").ReleasesUrl);
    }

    [Fact]
    public void RelativeLinksPointAtTheFileAtTheTag()
    {
        const string text = "## 0.10.8 — 2026-12-02\n- see [QNAP](docs/QNAP.md), [here](./docs/A.md), [up](#0108--2026-12-02),"
            + " [root](/SECURITY.md), [web](https://example.com/x), [mail](mailto:a@b.c) and [proto](//evil.example/x)\n";
        var notes = Between("0.10.7", "0.10.8", text).Releases[0].Notes;
        const string blob = "https://github.com/ersinkoc/phonebox/blob/v0.10.8/";
        Assert.Contains($"[QNAP]({blob}docs/QNAP.md)", notes);
        Assert.Contains($"[here]({blob}docs/A.md)", notes);
        Assert.Contains($"[up]({blob}CHANGELOG.md#0108--2026-12-02)", notes);
        Assert.Contains($"[root]({blob}SECURITY.md)", notes);
        Assert.Contains("[web](https://example.com/x)", notes);
        Assert.Contains("[mail](mailto:a@b.c)", notes);
        Assert.Contains("[proto](//evil.example/x)", notes); // left as it is; the dialog makes no link of it
        // a repo that is not a plain owner/name gets no links made from it
        Assert.Contains("[QNAP](docs/QNAP.md)", Between("0.10.7", "0.10.8", text, "evil.com?/x").Releases[0].Notes);
    }

    private sealed class Answer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Seen = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private static HttpClient Client(Answer handler)
    {
        var http = new HttpClient(handler);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    [Fact]
    public async Task TheChangelogIsAskedForInItsRawFormInPlaceOfTheJsonOne()
    {
        var handler = new Answer(_ => new(System.Net.HttpStatusCode.OK) { Content = new StringContent("## 0.10.8\n- é") });
        using var http = Client(handler);
        var text = await UpdateService.GetStringAsync(http, "https://api.github.com/repos/o/r/contents/CHANGELOG.md?ref=v0.10.8",
            UpdateService.RawMediaType, null, UpdateService.MaxChangelogBytes, CancellationToken.None);
        Assert.Equal("## 0.10.8\n- é", text);
        var accept = Assert.Single(handler.Seen).Headers.Accept;
        Assert.Equal(["application/vnd.github.raw"], accept.Select(a => a.MediaType));
        Assert.Null(handler.Seen[0].Headers.Authorization);
    }

    [Fact]
    public async Task WithoutAMediaTypeTheClientsDefaultIsSent()
    {
        var handler = new Answer(_ => new(System.Net.HttpStatusCode.OK) { Content = new StringContent("{}") });
        using var http = Client(handler);
        Assert.Equal("{}", await UpdateService.GetStringAsync(http, "https://api.github.com/x", null, null, long.MaxValue, CancellationToken.None));
        Assert.Equal(["application/vnd.github+json"], handler.Seen[0].Headers.Accept.Select(a => a.MediaType)); // the latest-release check
    }

    [Theory]
    [InlineData(true)]  // with a Content-Length
    [InlineData(false)] // streamed without one
    public async Task ALongerAnswerThanTheBoundIsRefused(bool length)
    {
        var body = new byte[5000];
        var handler = new Answer(_ => new(System.Net.HttpStatusCode.OK)
        {
            Content = length ? new ByteArrayContent(body) : new StreamContent(new UnknownLength(body)),
        });
        using var http = Client(handler);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            UpdateService.GetStringAsync(http, "https://api.github.com/x", UpdateService.RawMediaType, null, 4096, CancellationToken.None));
        Assert.Equal(5000, (await UpdateService.GetStringAsync(http, "https://api.github.com/x", UpdateService.RawMediaType, null, 5000, CancellationToken.None)).Length);
    }

    [Fact]
    public async Task TheTokenGoesOnlyToTheGitHubApiWithTheMediaTypeKept()
    {
        var handler = new Answer(_ => new(System.Net.HttpStatusCode.OK) { Content = new StringContent("x") });
        using var http = Client(handler);
        await UpdateService.GetStringAsync(http, "https://api.github.com/x", UpdateService.RawMediaType, "tok", 100, CancellationToken.None);
        await UpdateService.GetStringAsync(http, "https://example.com/x", UpdateService.RawMediaType, "tok", 100, CancellationToken.None);
        Assert.Equal("Bearer tok", handler.Seen[0].Headers.Authorization?.ToString());
        Assert.Equal("application/vnd.github.raw", handler.Seen[0].Headers.Accept.Single().MediaType);
        Assert.Null(handler.Seen[1].Headers.Authorization);
    }

    [Fact]
    public async Task AFailedAnswerStillThrowsAnHttpErrorSoTheTokenRetryRuns()
    {
        var handler = new Answer(_ => new(System.Net.HttpStatusCode.ServiceUnavailable));
        using var http = Client(handler);
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            UpdateService.GetStringAsync(http, "https://api.github.com/x", UpdateService.RawMediaType, null, 100, CancellationToken.None));
        Assert.True(UpdateService.Transient(ex, CancellationToken.None));
    }

    /// <summary>A stream that does not say how long it is, so the content has no Content-Length.</summary>
    private sealed class UnknownLength(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    [Fact]
    public void ThePhoneCannotReachTheChangelog()
    {
        Assert.False(Lan.AllowedOverLan(new PathString("/api/update/changelog")));
        Assert.False(UsbLink.Allowed("GET", new PathString("/api/update/changelog")));
    }
}
