using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>
/// One repository of a GitHub stars widget, as the phone gets it. <paramref name="Today"/> is the change since the last
/// count of yesterday, <paramref name="Week"/> the change since a count at least 7 days old (<paramref name="WeekDays"/>
/// days ago); each is null without such a count. <paramref name="Error"/>: notFound, rateLimited, network, tooMany, other.
/// </summary>
public sealed record GitHubStarsRepo(string Repo, int? Stars, int? Today, int? Week, int? WeekDays, string? Error, long? Updated);

/// <summary>
/// The star counts of the public repositories that GitHub stars widgets on enabled pages list (up to <see cref="MaxRepos"/>
/// in all), read from api.github.com only while such a widget lists them. One count per repository and local day is kept
/// for <see cref="HistoryDays"/> days in github-stars.json, next to the config, for the changes the widget shows.
/// </summary>
public sealed partial class GitHubStars : BackgroundService
{
    internal const string WidgetType = "github-stars";

    // GitHub allows 60 requests an hour per IP address without a token (docs.github.com, "Rate limits for the REST API"),
    // and the update check and Settings › Updates › See changelog spend from the same budget. At most 8 repositories,
    // each asked every 20 minutes, is 24 requests an hour: under half of it, whatever else on this computer asks GitHub.
    internal const int MaxRepos = 8;
    internal static readonly TimeSpan Interval = TimeSpan.FromMinutes(20);
    /// <summary>The first wait after a failure (network, GitHub's own error); it doubles up to <see cref="Interval"/>.</summary>
    internal static readonly TimeSpan FirstRetry = TimeSpan.FromMinutes(1);
    /// <summary>A rate limit answered without a reset time is waited out this long.</summary>
    internal static readonly TimeSpan RateLimitedWait = TimeSpan.FromMinutes(15);
    /// <summary>The longest answer read: a repository's JSON is a few kilobytes.</summary>
    internal const int MaxBytes = 256 * 1024;
    internal const int HistoryDays = 15;
    /// <summary>The most repositories the history keeps (current and recently listed ones).</summary>
    internal const int HistoryRepos = 64;
    internal TimeSpan ConfigCheck = TimeSpan.FromSeconds(15); // internal: tests poll by hand

    private readonly ConfigStore _config;
    private readonly ILogger _log;
    private readonly HttpClient _http;
    private readonly Func<CancellationToken, Task<string?>> _token;
    private readonly Func<DateTimeOffset> _now;
    private readonly string _historyPath;
    private readonly ConcurrentDictionary<string, Entry> _repos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _historyLock = new();
    private Dictionary<string, SortedDictionary<DateOnly, int>>? _history;
    private DateTimeOffset _blockedUntil = DateTimeOffset.MinValue;

    public GitHubStars(ConfigStore config, ILogger<GitHubStars> log)
        : this(config, log, new HttpClientHandler(), UpdateService.GhTokenAsync, () => DateTimeOffset.Now,
            Path.Combine(config.DataDir, "github-stars.json")) { }

    internal GitHubStars(ConfigStore config, ILogger log, HttpMessageHandler handler, Func<CancellationToken, Task<string?>> token,
        Func<DateTimeOffset> now, string historyPath)
    {
        _config = config;
        _log = log;
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneBox/" + AppPaths.Version); // GitHub refuses requests without one
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        _token = token;
        _now = now;
        _historyPath = historyPath;
    }

    private sealed class Entry(string repo)
    {
        public string Repo { get; } = repo;
        public int? Stars;
        public string? Error;
        public long? Updated;
        public DateTimeOffset NextAt = DateTimeOffset.MinValue;
        public int Failures;
    }

    // ---------------------------------------------------------------- which repositories

    /// <summary>
    /// owner/name from what the widget lists, also as a github.com address or with .git; null when it is not one. Owner and
    /// name follow GitHub's rules (an owner of letters, digits and single hyphens, up to 39; a name of letters, digits,
    /// '.', '-' and '_', up to 100, not '.' or '..'), so only api.github.com/repos/owner/name is ever asked.
    /// </summary>
    internal static string? Normalize(string? text)
    {
        var s = (text ?? "").Trim();
        foreach (var prefix in (string[])["https://github.com/", "http://github.com/", "github.com/"])
            if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { s = s[prefix.Length..]; break; }
        s = s.TrimEnd('/');
        if (s.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        if (!RepoPattern().IsMatch(s)) return null;
        var name = s[(s.IndexOf('/') + 1)..];
        return name is "." or ".." ? null : s;
    }

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9]|-(?=[A-Za-z0-9])){0,38}/[A-Za-z0-9._-]{1,100}$")]
    private static partial Regex RepoPattern();

    /// <summary>
    /// The repositories the GitHub stars widgets on enabled pages (Smart Stacks included) list, in order, each once in any
    /// letter case: the first <see cref="MaxRepos"/> are read, the rest only reported as too many.
    /// </summary>
    internal static (List<string> Read, List<string> TooMany) Wanted(AgentConfig c)
    {
        var all = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in c.Widgets(enabledPagesOnly: true).Where(w => w.Type == WidgetType))
        {
            if (w.Opt("repos") is not { ValueKind: JsonValueKind.Array } list) continue;
            foreach (var item in list.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String && Normalize(item.GetString()) is { } repo && seen.Add(repo))
                    all.Add(repo);
        }
        return ([.. all.Take(MaxRepos)], [.. all.Skip(MaxRepos)]);
    }

    // ---------------------------------------------------------------- polling

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await PollAsync(ct);
                await Task.Delay(ConfigCheck, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    /// <summary>One round: forget repositories no widget lists, then read each one that is due, unless GitHub's limit holds.</summary>
    internal async Task PollAsync(CancellationToken ct)
    {
        var (wanted, _) = Wanted(_config.Get());
        foreach (var key in _repos.Keys)
            if (!wanted.Contains(key, StringComparer.OrdinalIgnoreCase)) _repos.TryRemove(key, out _);
        PruneHistory(DateOnly.FromDateTime(_now().DateTime));
        foreach (var repo in wanted)
        {
            var e = _repos.GetOrAdd(repo, r => new Entry(r));
            if (_now() < _blockedUntil) return; // the limit is per address: nothing is asked until it resets
            if (_now() < e.NextAt) continue;
            // a read before this one can take seconds: a repository taken off the list meanwhile is not asked
            if (!Listed(repo)) { _repos.TryRemove(repo, out _); continue; }
            await ReadAsync(e, ct);
        }
    }

    /// <summary>Whether a widget on an enabled page still lists the repository, among the ones read.</summary>
    private bool Listed(string repo) => Wanted(_config.Get()).Read.Contains(repo, StringComparer.OrdinalIgnoreCase);

    private async Task ReadAsync(Entry e, CancellationToken ct)
    {
        var url = $"https://api.github.com/repos/{e.Repo}";
        string? error;
        try
        {
            var answer = await SendAsync(url, null, ct);
            // as for the update check: GitHub sometimes turns away an anonymous request with a 5xx while it serves a
            // signed-in one, so only that is asked again with the gh CLI's token. A 404 is never retried with it: a private
            // or mistyped repository stays "not found", so the widget only ever shows public repositories
            // (the list is checked once the token is in hand, right before that request goes out)
            if (answer.Status >= 500 && await _token(ct) is { } token && Listed(e.Repo)) answer = await SendAsync(url, token, ct);
            error = Handle(e, answer);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { error = "network"; } // a deadline too
        catch (Exception ex) when (ex is InvalidDataException or JsonException) { error = "other"; }
        if (error is null) return;
        e.Error = error;
        if (error is "notFound" or "rateLimited") return; // their waits are set
        e.Failures++;
        var wait = TimeSpan.FromTicks(Math.Min(Interval.Ticks, FirstRetry.Ticks << Math.Min(e.Failures - 1, 10)));
        e.NextAt = _now() + wait;
        if (e.Failures == 1) _log.LogInformation("github stars: {Repo} could not be read ({Error})", e.Repo, error);
    }

    /// <summary>Applies one answer; null when the count was read, else the error.</summary>
    private string? Handle(Entry e, Answer a)
    {
        var now = _now();
        if (a.Status == 200)
        {
            using var doc = JsonDocument.Parse(a.Body!);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("stargazers_count", out var s)
                || s.ValueKind != JsonValueKind.Number || !s.TryGetInt32(out var stars) || stars < 0)
                throw new InvalidDataException("no star count in the answer");
            // public repositories only: a private one read through the token (after a 5xx) is not found, as without it
            if (!root.TryGetProperty("private", out var priv) || priv.ValueKind != JsonValueKind.False)
            {
                e.Stars = null;
                e.NextAt = now + Interval;
                return "notFound";
            }
            e.Stars = stars;
            e.Error = null;
            e.Updated = now.ToUnixTimeMilliseconds();
            e.Failures = 0;
            e.NextAt = now + Interval;
            Record(e.Repo, DateOnly.FromDateTime(now.DateTime), stars);
            return null;
        }
        if (a.Status == 404)
        {
            e.Stars = null;
            e.NextAt = now + Interval; // asked again later: a repository can be made public or created
            return "notFound";
        }
        if (a.Status is 403 or 429 && RateLimitedUntil(a, now) is { } until)
        {
            _blockedUntil = until;
            e.NextAt = until;
            _log.LogInformation("github stars: GitHub's rate limit is reached; next read at {Until:t}", until.ToLocalTime());
            return "rateLimited";
        }
        return a.Status >= 500 ? "network" : "other";
    }

    /// <summary>
    /// Until when GitHub asks to wait, from a 403 or 429 (docs.github.com): retry-after in seconds, else
    /// x-ratelimit-reset (UTC epoch seconds) when x-ratelimit-remaining is 0; null when it is not a rate limit. A
    /// rate limit without either waits <see cref="RateLimitedWait"/>; no wait is longer than an hour.
    /// </summary>
    internal static DateTimeOffset? RateLimitedUntil(Answer a, DateTimeOffset now)
    {
        DateTimeOffset? until = null;
        if (a.RetryAfterSec is { } after) until = now + TimeSpan.FromSeconds(Math.Max(1, after));
        else if (a.Remaining == 0) until = a.Reset is { } reset ? DateTimeOffset.FromUnixTimeSeconds(reset) : now + RateLimitedWait;
        else if (a.Status == 429) until = now + RateLimitedWait;
        if (until is not { } u) return null;
        return u < now ? now + TimeSpan.FromSeconds(1) : u > now + TimeSpan.FromHours(1) ? now + TimeSpan.FromHours(1) : u;
    }

    internal sealed record Answer(int Status, string? Body, long? Remaining, long? Reset, long? RetryAfterSec);

    /// <summary>How long one request may take, headers and body together.</summary>
    internal TimeSpan RequestDeadline = TimeSpan.FromSeconds(15); // internal: tests wait less

    private async Task<Answer> SendAsync(string url, string? token, CancellationToken stop)
    {
        // HttpClient's own timeout ends with the headers; this deadline covers the body too, so a stalled answer
        // can't hold up the other repositories
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(RequestDeadline);
        var ct = deadline.Token;
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null && UpdateService.IsGitHubApi(url)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        static long? Header(HttpResponseMessage r, string name) =>
            r.Headers.TryGetValues(name, out var v) && long.TryParse(v.FirstOrDefault(), out var n) ? n : null;
        var retryAfter = res.Headers.RetryAfter?.Delta is { } d ? (long)d.TotalSeconds
            : res.Headers.RetryAfter?.Date is { } date ? (long)(date - _now()).TotalSeconds : (long?)null;
        string? body = null;
        if (res.StatusCode == HttpStatusCode.OK) body = await ReadBoundedAsync(res, ct);
        return new Answer((int)res.StatusCode, body, Header(res, "x-ratelimit-remaining"), Header(res, "x-ratelimit-reset"), retryAfter);
    }

    private static async Task<string> ReadBoundedAsync(HttpResponseMessage res, CancellationToken ct)
    {
        if (res.Content.Headers.ContentLength > MaxBytes) throw new InvalidDataException($"the answer is over {MaxBytes} bytes");
        await using var src = await res.Content.ReadAsStreamAsync(ct);
        using var buf = new MemoryStream();
        var chunk = new byte[16384];
        int n;
        while ((n = await src.ReadAsync(chunk, ct)) > 0)
        {
            if (buf.Length + n > MaxBytes) throw new InvalidDataException($"the answer is over {MaxBytes} bytes");
            buf.Write(chunk, 0, n);
        }
        return System.Text.Encoding.UTF8.GetString(buf.GetBuffer(), 0, (int)buf.Length);
    }

    // ---------------------------------------------------------------- what the phone gets

    /// <summary>Every repository the widgets list, in order: read ones with their counts and changes, the rest with an error.</summary>
    public IReadOnlyList<GitHubStarsRepo> Snapshot(AgentConfig c)
    {
        var (read, tooMany) = Wanted(c);
        var today = DateOnly.FromDateTime(_now().DateTime);
        var list = new List<GitHubStarsRepo>();
        foreach (var repo in read)
        {
            if (!_repos.TryGetValue(repo, out var e)) { list.Add(new(repo, null, null, null, null, null, null)); continue; }
            var stars = e.Stars;
            var (dayDelta, week, weekDays) = stars is { } n ? Changes(repo, today, n) : (null, null, null);
            list.Add(new(repo, stars, dayDelta, week, weekDays, e.Error, e.Updated));
        }
        list.AddRange(tooMany.Select(r => new GitHubStarsRepo(r, null, null, null, null, "tooMany", null)));
        return list;
    }

    // ---------------------------------------------------------------- history: one count per repository and local day

    /// <summary>The change since yesterday's last count, and since the newest count at least 7 days old (with its age).</summary>
    internal (int? Today, int? Week, int? WeekDays) Changes(string repo, DateOnly today, int stars)
    {
        lock (_historyLock)
        {
            if (!History().TryGetValue(repo, out var days)) return (null, null, null);
            int? dayDelta = days.TryGetValue(today.AddDays(-1), out var y) ? stars - y : null;
            var old = days.Keys.Where(d => today.DayNumber - d.DayNumber >= 7).DefaultIfEmpty().Max();
            return old == default ? (dayDelta, null, null) : (dayDelta, stars - days[old], today.DayNumber - old.DayNumber);
        }
    }

    private void Record(string repo, DateOnly day, int stars)
    {
        lock (_historyLock)
        {
            var history = History();
            if (!history.TryGetValue(repo, out var days)) history[repo] = days = [];
            if (days.TryGetValue(day, out var had) && had == stars) return;
            days[day] = stars;
            Expire(history, day);
            while (history.Count > HistoryRepos) history.Remove(history.MinBy(kv => kv.Value.Keys.Max()).Key);
            Save(history);
        }
    }

    private DateOnly _pruned;

    /// <summary>Once a day, also with no widget left: counts older than <see cref="HistoryDays"/> go, for every repository.</summary>
    private void PruneHistory(DateOnly today)
    {
        if (_pruned == today) return;
        _pruned = today;
        lock (_historyLock)
        {
            var history = History();
            if (Expire(history, today)) Save(history);
        }
    }

    /// <summary>Removes each repository's counts older than <see cref="HistoryDays"/>, and a repository left with none.</summary>
    private static bool Expire(Dictionary<string, SortedDictionary<DateOnly, int>> history, DateOnly today)
    {
        var changed = false;
        foreach (var (repo, days) in history.ToList())
        {
            foreach (var d in days.Keys.Where(d => today.DayNumber - d.DayNumber >= HistoryDays).ToList()) changed |= days.Remove(d);
            if (days.Count == 0) changed |= history.Remove(repo);
        }
        return changed;
    }

    /// <summary>The history, read once; a missing, unreadable or malformed file starts over.</summary>
    private Dictionary<string, SortedDictionary<DateOnly, int>> History()
    {
        if (_history is not null) return _history;
        _history = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(_historyPath)) return _history;
            using var doc = JsonDocument.Parse(File.ReadAllText(_historyPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("repos", out var repos)
                || repos.ValueKind != JsonValueKind.Object) return _history;
            foreach (var repo in repos.EnumerateObject().Take(HistoryRepos))
            {
                if (Normalize(repo.Name) is not { } name || repo.Value.ValueKind != JsonValueKind.Object) continue;
                var days = new SortedDictionary<DateOnly, int>();
                foreach (var day in repo.Value.EnumerateObject().Take(HistoryDays))
                    if (DateOnly.TryParseExact(day.Name, "yyyy-MM-dd", out var d) && day.Value.ValueKind == JsonValueKind.Number
                        && day.Value.TryGetInt32(out var n) && n >= 0) days[d] = n;
                if (days.Count > 0) _history[name] = days;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _history.Clear();
            _log.LogInformation("github stars: {Path} could not be read; the changes start over", _historyPath);
        }
        return _history;
    }

    private void Save(Dictionary<string, SortedDictionary<DateOnly, int>> history)
    {
        try
        {
            var json = JsonSerializer.Serialize(new
            {
                repos = history.ToDictionary(kv => kv.Key, kv => kv.Value.ToDictionary(d => d.Key.ToString("yyyy-MM-dd"), d => d.Value)),
            });
            var tmp = _historyPath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, _historyPath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogDebug("github stars: could not save {Path}: {Msg}", _historyPath, ex.Message);
        }
    }

    public override void Dispose()
    {
        _http.Dispose();
        base.Dispose();
    }
}
