using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>One unread item as the phone gets it: no ids, permalinks, avatars or files. Text: null unless a widget asks for it.</summary>
public sealed record SlackMessage(string Kind, string Sender, string Conversation, long At, string? Text);

/// <summary>
/// Count: every unread item found. Capped: a search returned its 50-match cap and the oldest of them is unread, so older
/// unread items may be missing and the count is a lower bound. Checked: when the last poll attempt ended, success or not
/// (ms since the epoch); null before the first one. A tap on the widget's refresh button waits for it to change.
/// </summary>
public sealed record SlackSnapshot(bool Connected, string? Error, long? Updated, int Count, bool Capped, IReadOnlyList<SlackMessage> Items,
    long? Checked = null);

internal sealed class SlackErrorException(string message, string? code = null, bool rateLimited = false, TimeSpan? retryAfter = null)
    : Exception(message)
{
    /// <summary>Slack's error code from an "ok": false answer (only letters and "_"), null for other failures.</summary>
    public string? Code { get; } = code;
    public bool RateLimited { get; } = rateLimited;
    public TimeSpan? RetryAfter { get; } = retryAfter;
    /// <summary>The token no longer works: the list is cleared, so private text leaves the phone.</summary>
    public bool Auth => IsAuth(Code);
    internal static bool IsAuth(string? code) => code is "invalid_auth" or "not_authed" or "token_revoked" or "token_expired" or "account_inactive";
}

/// <summary>
/// Reads the user's unread Slack mentions and direct messages with the user token of their own Slack app, while Slack is
/// on and an enabled page has a Slack widget. Each minute: two searches, at most 10 name lookups and 20 read marks.
/// Everything stays in memory; the phone reads the last snapshot through /api/slack, with the text only when a widget's
/// "Show message text" is on. With a widget's toast option on, each new unread item also sends a toast to the phones, with
/// names only.
/// </summary>
public sealed class SlackMonitor : BackgroundService
{
    internal const string Api = "https://slack.com/api/";
    internal const int SearchCount = 50;
    internal const int MaxItems = 150;
    internal const int MaxPeoplePerPoll = 10;
    internal const int MaxMarksPerPoll = 20;
    internal const int MaxPhoneItems = 50;
    internal const int MaxText = 140;
    internal const int MaxName = 60;
    private static readonly TimeSpan PollEvery = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MarkGrace = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromHours(1);
    /// <summary>A tap polls no sooner than this after the end of the last attempt.</summary>
    internal static readonly TimeSpan MinGap = TimeSpan.FromSeconds(30);
    /// <summary>A list older than this (the polls keep failing) reaches the phone without its text.</summary>
    private static readonly TimeSpan TextFor = TimeSpan.FromHours(1);

    /// <summary>The user scopes of the manifest in docs/SLACK.md: a token with others gets a warning in Settings.</summary>
    internal static readonly string[] Scopes = ["search:read", "users:read", "channels:read", "groups:read", "im:read", "mpim:read",
        "channels:history", "groups:history", "im:history", "mpim:history"];

    /// <summary>The lookup errors that mean the thing is not there for the user: skipped. Any other error fails the poll.</summary>
    private static bool Unavailable(SlackErrorException e) =>
        e.Code is "channel_not_found" or "thread_not_found" or "not_in_channel" or "user_not_found" or "user_not_visible";

    /// <summary>
    /// A search match. Conversation: null for a direct message, whose conversation is the sender. SeenAt: the poll that
    /// first found it; its read mark must be fetched after that (see Unread).
    /// </summary>
    internal sealed record Item(string Id, string Channel, string? Thread, decimal Ts, string Kind, string? UserId, string? Username,
        string? Conversation, string Text, DateTimeOffset SeenAt = default, bool InMentions = false, bool InDirect = false)
    {
        /// <summary>A thread reply's read mark is its thread's; any other item's is its conversation's.</summary>
        public string MarkKey => Thread is null ? Channel : Channel + ":" + Thread;
        public long At => (long)(Ts * 1000);
    }

    private sealed record Published(SlackSnapshot Value, string? Token);

    private readonly ConfigStore _config;
    private readonly PushStore _push;
    private readonly ILogger<SlackMonitor> _log;
    private readonly HttpClient _http;
    private readonly TimeProvider _time;

    private volatile Published _published = new(Empty(null), null);
    private string? _token;
    private string? _me;
    private string? _meName;
    private volatile string[]? _extraScopes;
    private volatile bool _rejected; // Slack refused this token: no call until the token changes or Slack or the widget is off and on
    private readonly Dictionary<string, Item> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _people = new(StringComparer.Ordinal);
    private readonly Dictionary<string, decimal> _lastRead = new(StringComparer.Ordinal);
    private readonly HashSet<string> _noMark = new(StringComparer.Ordinal); // fetched, and Slack has no read mark
    private readonly Dictionary<string, DateTimeOffset> _checked = new(StringComparer.Ordinal);
    private DateTimeOffset _nextPoll = DateTimeOffset.MinValue;
    private int _failures;
    private long _floor; // UTC ticks: no tap polls before it (the end of the last attempt + MinGap, or the rate-limit wait)
    private int _asked; // 1: a tap was accepted since the last Tick
    private TaskCompletionSource _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private decimal? _toastBaseline; // when the toasts started: the first successful poll with the option on
    private readonly HashSet<string> _toasted = new(StringComparer.Ordinal); // items present then, or toasted since
    internal int ToastedCount => _toasted.Count;

    public SlackMonitor(ConfigStore config, PushStore push, ILogger<SlackMonitor> log)
        : this(config, push, log, CreateHandler(), TimeProvider.System) { }

    internal SlackMonitor(ConfigStore config, PushStore push, ILogger<SlackMonitor> log, HttpMessageHandler handler, TimeProvider time)
    {
        _config = config;
        _push = push;
        _log = log;
        _time = time;
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
    }

    /// <summary>No redirects: the token goes to slack.com and nowhere else.</summary>
    internal static HttpClientHandler CreateHandler() => new() { AllowAutoRedirect = false };

    internal static SlackSnapshot Empty(string? error) => new(false, error, null, 0, false, []);

    internal static bool WidgetWanted(AgentConfig cfg) => cfg.Widgets(enabledPagesOnly: true).Any(w => w.Type == "slack");

    /// <summary>An enabled Slack widget has "Show message text" on (off by default).</summary>
    internal static bool TextWanted(AgentConfig cfg) =>
        cfg.Widgets(enabledPagesOnly: true).Any(w => w.Type == "slack" && w.Bool("text") == true);

    internal static bool ToastWanted(AgentConfig cfg) =>
        cfg.Widgets(enabledPagesOnly: true).Any(w => w.Type == "slack" && w.Bool("toast") == true);

    private static string TokenOf(AgentConfig cfg) => cfg.Slack.Token?.Trim() ?? "";

    /// <summary>The token's scopes outside the manifest in docs/SLACK.md, for the settings page's warning; never in the snapshot.</summary>
    public IReadOnlyList<string> ExtraScopes() => _extraScopes ?? [];

    /// <summary>
    /// The cached snapshot for the phone; never calls Slack. The text only with includeText while this config read still
    /// has the option on (a save between the caller's read and this one can only remove it), and only while the list is at
    /// most an hour old: when the polls keep failing, the kept list loses its text.
    /// </summary>
    public SlackSnapshot Snapshot(bool includeText)
    {
        var cfg = _config.Get();
        var published = _published;
        if (!cfg.Slack.Enabled || !WidgetWanted(cfg) || published.Token != TokenOf(cfg)) return Empty(null);
        var s = published.Value;
        var fresh = s.Updated is { } updated && _time.GetUtcNow() - DateTimeOffset.FromUnixTimeMilliseconds(updated) <= TextFor;
        return includeText && TextWanted(cfg) && fresh ? s : s with { Items = s.Items.Select(m => m with { Text = null }).ToArray() };
    }

    private DateTimeOffset Floor
    {
        get => new(Volatile.Read(ref _floor), TimeSpan.Zero);
        set => Volatile.Write(ref _floor, value.UtcTicks);
    }

    /// <summary>
    /// A tap on the widget's refresh button, from any thread: only wakes the loop. RetryIn 0: no poll could run (also while
    /// Slack refuses the token); otherwise the seconds left. Accepted: Checked is the baseline the phone waits to see change.
    /// </summary>
    public (bool Accepted, int RetryIn, long? Checked) Refresh()
    {
        var cfg = _config.Get();
        if (!cfg.Slack.Enabled || !WidgetWanted(cfg) || !TokenOf(cfg).StartsWith("xoxp-", StringComparison.Ordinal) || _rejected)
            return (false, 0, null);
        // the baseline before the floor: an attempt sets its floor before it publishes its Checked, so a tap that sees the
        // new Checked sees the new floor too and is refused
        var baseline = Snapshot(false).Checked;
        var left = Floor - _time.GetUtcNow();
        if (left > TimeSpan.Zero) return (false, (int)Math.Ceiling(left.TotalSeconds), null);
        Interlocked.Exchange(ref _asked, 1);
        Interlocked.Exchange(ref _wake, new(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
        return (true, 0, baseline);
    }

    private bool IsActive(string token) => IsActive(_config.Get(), token);

    private static bool IsActive(AgentConfig cfg, string token) => cfg.Slack.Enabled && WidgetWanted(cfg) && TokenOf(cfg) == token;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var wake = Volatile.Read(ref _wake).Task; // before Tick: a tap during it still ends the wait
            await Tick(ct);
            await Wake.Delay(TimeSpan.FromSeconds(5), ct, wake);
        }
    }

    /// <summary>One turn of the loop: start, stop or switch token, and poll when a poll is due or a tap asked for one.</summary>
    internal async Task Tick(CancellationToken ct)
    {
        var asked = Interlocked.Exchange(ref _asked, 0) == 1; // taken first, so no early return leaves it set
        var cfg = _config.Get();
        if (!cfg.Slack.Enabled || !WidgetWanted(cfg))
        {
            Reset(null);
            return;
        }
        var token = TokenOf(cfg);
        if (token != _token) Reset(token);
        if (token.Length == 0)
        {
            _published = new(Empty("Paste your Slack user token in Settings › General › Slack."), token);
            return;
        }
        if (!token.StartsWith("xoxp-", StringComparison.Ordinal))
        {
            _published = new(Empty("The Slack token must be a user token that starts with xoxp-. See docs/SLACK.md."), token);
            return;
        }
        if (!ToastWanted(cfg))
        {
            // seen off at any turn, not only after a poll: turning it on again then starts a new baseline
            _toastBaseline = null;
            _toasted.Clear();
        }
        var now = _time.GetUtcNow();
        if (_rejected || (now < _nextPoll && !(asked && now >= Floor))) return;
        try
        {
            await Poll(token, ct);
            _failures = 0;
            _nextPoll = _time.GetUtcNow() + PollEvery;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            var current = _config.Get();
            if (!IsActive(current, token)) return; // an answer for an old token or a removed widget: the next turn starts over
            if (!ToastWanted(current))
            {
                // turned off while this poll waited: as in Tick, so turning it on again before the next turn starts a new baseline
                _toastBaseline = null;
                _toasted.Clear();
            }
            var message = Redact(UserError(ex), token);
            var end = _time.GetUtcNow();
            if (ex is SlackErrorException { Auth: true })
            {
                Reset(token); // clears the list, so private text leaves the phone
                _rejected = true;
            }
            _failures++;
            _nextPoll = end + RateLimitWait(_failures, (ex as SlackErrorException)?.RetryAfter);
            // a tap never shortens a rate-limit wait; after any other failure it may retry sooner than the back-off
            Floor = ex is SlackErrorException { RateLimited: true } ? _nextPoll : end + MinGap;
            // published after the floor (see Refresh)
            var previous = _published;
            var kept = previous.Token == token ? previous.Value : Empty(null);
            _published = new(kept with { Connected = false, Error = message, Checked = end.ToUnixTimeMilliseconds() }, token);
            _log.LogInformation("slack: {Msg}", message);
        }
    }

    private void Reset(string? token)
    {
        _token = token;
        _me = _meName = null;
        _extraScopes = null;
        _rejected = false;
        _items.Clear();
        _people.Clear();
        _lastRead.Clear();
        _noMark.Clear();
        _checked.Clear();
        _nextPoll = DateTimeOffset.MinValue;
        Floor = DateTimeOffset.MinValue;
        _failures = 0;
        _toastBaseline = null;
        _toasted.Clear();
        _published = new(Empty(null), token);
    }

    private async Task Poll(string token, CancellationToken ct)
    {
        if (_me is null)
        {
            string[] granted = [];
            var auth = await Call("auth.test", [], token, ct, headers => granted = headers.TryGetValues("X-OAuth-Scopes", out var values)
                ? values.SelectMany(v => v.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).ToArray() : []);
            if (!IsActive(token)) return;
            _me = Text(auth["user_id"]) ?? throw new SlackErrorException("Slack did not say whose token this is.");
            _meName = CleanName(Text(auth["user"]));
            var extra = granted.Except(Scopes, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            _extraScopes = extra.Length > 0 ? extra : null;
        }
        var slackNow = DateTimeOffset.MinValue; // Slack's time at this poll: the Date of this answer, else the computer's clock then
        var mentions = await Search($"<@{_me}>", token, ct, h => slackNow = h.Date ?? _time.GetUtcNow());
        if (!IsActive(token)) return;
        var direct = await Search("to:me", token, ct);
        if (!IsActive(token)) return;
        var matches = mentions.Concat(direct).ToList();

        // a person Slack does not know or show is remembered without a name; any other error fails the poll
        foreach (var id in PeopleIn(matches).Where(id => !_people.ContainsKey(id)).Take(MaxPeoplePerPoll).ToList())
        {
            var user = (await Optional("users.info", [("user", id)], token, ct))?["user"];
            if (!IsActive(token)) return;
            _people[id] = CleanName(Text(user?["profile"]?["display_name"])) ?? CleanName(Text(user?["real_name"])) ?? CleanName(Text(user?["name"]));
        }

        var now = _time.GetUtcNow();
        var found = matches.Select(ToItem).OfType<Item>().ToList();
        // an item neither search returns any more was deleted in Slack when it is newer than the oldest match on the page
        // of each search that last found it (a capped page proves nothing about older times). A DM always matches to:me,
        // so the DM page must cover it too
        static decimal Oldest(List<JsonNode> page) => page.Count < SearchCount ? decimal.MinValue
            : page.Min(m => ParseTs(Text(m["ts"]))) ?? decimal.MaxValue;
        var inMentions = mentions.Select(ToItem).OfType<Item>().Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var inDirect = direct.Select(ToItem).OfType<Item>().Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var (m, d) = (Oldest(mentions), Oldest(direct));
        foreach (var gone in _items.Values.Where(i => !inMentions.Contains(i.Id) && !inDirect.Contains(i.Id)
            && (!i.InMentions || i.Ts > m) && (!(i.InDirect || i.Kind == "dm") || i.Ts > d)).ToList()) _items.Remove(gone.Id);
        foreach (var item in found)
            _items[item.Id] = item with
            {
                SeenAt = _items.TryGetValue(item.Id, out var known) ? known.SeenAt : now,
                InMentions = inMentions.Contains(item.Id), InDirect = inDirect.Contains(item.Id),
            };
        foreach (var old in _items.Values.OrderByDescending(i => i.Ts).Skip(MaxItems).ToList()) _items.Remove(old.Id);

        // read marks: never fetched first, then the least recently checked; a mark with nothing unread waits 10 minutes more
        // in the order, but is still fetched when the poll has room (a "Mark unread" in Slack shows at the next poll).
        // Among marks due at the same time, the one with the newest item goes first. Only a mark Slack does not keep really
        // waits its 10 minutes. A thread with no mark also needs its conversation's mark (see Unread).
        // A mark whose conversation or thread has an item first found after its last check goes before all the others. Such
        // an item waits until its mark is fetched (see Unread), so a new message you already read elsewhere is never
        // listed or toasted on a stale mark; it usually shows by the next poll.
        var due = _items.Values.SelectMany(MarksOf, (i, key) => (i, key)).GroupBy(p => p.key, p => p.i)
            .Select(g =>
            {
                var checkedAt = _checked.TryGetValue(g.Key, out var at) ? at : DateTimeOffset.MinValue;
                return (Key: g.Key, At: checkedAt + (g.Any(i => Unread(i) != false) ? TimeSpan.Zero : MarkGrace), Newest: g.Max(i => i.Ts),
                    NewSinceCheck: g.Any(i => i.SeenAt > checkedAt));
            })
            .Where(d => !_noMark.Contains(d.Key) || d.At <= now)
            .OrderByDescending(d => d.NewSinceCheck).ThenBy(d => d.At).ThenByDescending(d => d.Newest)
            .Take(MaxMarksPerPoll).Select(d => d.Key).ToList();
        foreach (var key in due)
        {
            var colon = key.IndexOf(':');
            var channel = colon < 0 ? key : key[..colon];
            JsonNode? holder; // what carries last_read: the conversation, or the thread's parent message
            if (colon < 0)
            {
                holder = (await Optional("conversations.info", [("channel", channel)], token, ct))?["channel"];
            }
            else
            {
                var thread = key[(colon + 1)..];
                var replies = await Optional("conversations.replies", [("channel", channel), ("ts", thread), ("limit", "1")], token, ct);
                holder = replies?["messages"] is JsonArray messages
                    ? messages.FirstOrDefault(m => Text(m?["ts"]) == thread) ?? new JsonObject() : null;
            }
            if (!IsActive(token)) return;
            _checked[key] = now;
            // an unavailable lookup (holder null: not_in_channel, channel_not_found, …) is no mark, never the cached one,
            // so an item found since is not judged on a stale mark
            if (holder is not null && ParseTs(Text(holder["last_read"])) is { } mark)
            {
                _lastRead[key] = mark;
                _noMark.Remove(key);
            }
            else
            {
                _lastRead.Remove(key);
                _noMark.Add(key); // e.g. a thread you do not follow, a channel you have not joined or can no longer see
            }
        }

        var keys = _items.Values.SelectMany(MarksOf).ToHashSet(StringComparer.Ordinal);
        foreach (var k in _lastRead.Keys.Where(k => !keys.Contains(k)).ToList()) _lastRead.Remove(k);
        foreach (var k in _checked.Keys.Where(k => !keys.Contains(k)).ToList()) _checked.Remove(k);
        _noMark.RemoveWhere(k => !keys.Contains(k));

        var unread = _items.Values.Where(i => Unread(i) == true).OrderByDescending(i => i.Ts).ToList();
        // "N+": a search stopped at its cap and its oldest match is itself unread (not your own, not trimmed, mark known)
        bool CapReached(List<JsonNode> found) => found.Count >= SearchCount
            && _items.TryGetValue(Text(found[^1]["channel"]?["id"]) + ":" + Text(found[^1]["ts"]), out var oldest) && Unread(oldest) == true;
        var capped = CapReached(mentions) || CapReached(direct);
        if (!IsActive(token)) return;
        var end = _time.GetUtcNow();
        Floor = end + MinGap; // before the new Checked (see Refresh)
        _published = new(new(true, null, now.ToUnixTimeMilliseconds(), unread.Count, capped,
            unread.Take(MaxPhoneItems).Select(Project).ToArray(), end.ToUnixTimeMilliseconds()), token);
        Toast(unread, slackNow, token);
    }

    /// <summary>
    /// One toast for each unread item that is newer than the baseline and not toasted yet. Only items whose Unread is true
    /// count, so an item still waiting for its read mark causes none until the mark says it is unread. The baseline is the
    /// first successful poll after a start, a token change or turning the option on; the items found then never cause one,
    /// nor does an older item found later. A restart can miss a toast but never repeats one. The toast names the sender and
    /// the conversation, never the text, whatever "Show message text" says: the phone keeps its last toasts. The phone
    /// shows one toast at a time, so a poll sends one at most: two or more new items make a summary titled with their
    /// number ("Slack (5)") that names up to two senders and the number of the other senders ("Ann, Bob +1").
    /// Slack's time at a poll is the Date of its mention search's answer, or the computer's clock when Slack sent none; the
    /// baseline is Slack's time at that poll. An item is remembered as toasted while the list holds it, unless it is at or
    /// before the baseline (it can never toast). Any other item is forgotten once it is more than a day older than
    /// <paramref name="slackNow"/>, Slack's time at this poll. Slack, the widget, the poll's token and the option are checked
    /// on one config read, so a save that turns Slack off or swaps the token at the end of a poll sends no old names.
    /// </summary>
    internal void Toast(List<Item> unread, DateTimeOffset slackNow, string token)
    {
        var cfg = _config.Get();
        if (!IsActive(cfg, token)) return; // Slack off or a new token since the poll's last check: the next turn resets
        if (!ToastWanted(cfg))
        {
            // turned off while this poll waited: as in Tick, so turning it on again before the next turn starts a new baseline
            _toastBaseline = null;
            _toasted.Clear();
            return;
        }
        if (_toastBaseline is not { } baseline)
        {
            // Slack's time, not the computer's: a clock that runs fast would hide new items
            _toastBaseline = slackNow.ToUnixTimeMilliseconds() / 1000m;
            _toasted.UnionWith(_items.Keys);
            return;
        }
        var fresh = unread.Where(i => i.Ts > baseline && !_toasted.Contains(i.Id)).OrderBy(i => i.Ts).Select(Project).ToList();
        _toasted.UnionWith(unread.Where(i => i.Ts > baseline).Select(i => i.Id)); // the summarised ones too
        var dayAgo = slackNow.AddDays(-1).ToUnixTimeMilliseconds() / 1000m;
        _toasted.RemoveWhere(id => ParseTs(id[(id.LastIndexOf(':') + 1)..]) is not { } ts || ts <= baseline
            || (ts < dayAgo && !_items.ContainsKey(id)));
        void Notify(string title, string text) => _push.Emit("notify", JsonSerializer.SerializeToElement(new { title, text }));
        if (fresh.Count == 0) return;
        if (fresh.Count == 1)
        {
            var m = fresh[0];
            Notify("Slack", m.Conversation == m.Sender ? m.Sender : $"{m.Sender} · {m.Conversation}");
            return;
        }
        var senders = fresh.Select(m => m.Sender).Distinct().ToList();
        Notify($"Slack ({fresh.Count})", string.Join(", ", senders.Take(2)) + (senders.Count > 2 ? $" +{senders.Count - 2}" : ""));
    }

    /// <summary>
    /// True after its read mark. A reply in a thread with no mark uses its conversation's mark; with no mark at all, the
    /// item counts as read (e.g. a channel you have not joined). Null while a mark it needs was not fetched since the item
    /// was first found (the item waits).
    /// </summary>
    private bool? Unread(Item i) =>
        !FetchedSince(i.MarkKey, i) ? null
        : _lastRead.TryGetValue(i.MarkKey, out var mark) ? i.Ts > mark
        : !_noMark.Contains(i.MarkKey) ? null
        : i.Thread is null ? false
        : !FetchedSince(i.Channel, i) ? null
        : _lastRead.TryGetValue(i.Channel, out var conversationMark) ? i.Ts > conversationMark
        : _noMark.Contains(i.Channel) ? false
        : null;

    private bool FetchedSince(string key, Item i) => _checked.TryGetValue(key, out var at) && at >= i.SeenAt;

    /// <summary>The read marks an item needs: its own and, for a thread with no mark, its conversation's.</summary>
    private IEnumerable<string> MarksOf(Item i) => i.Thread is not null && _noMark.Contains(i.MarkKey) ? [i.MarkKey, i.Channel] : [i.MarkKey];

    /// <summary>Names only: an unknown sender is the Slack handle, then "…"; never a user id.</summary>
    private SlackMessage Project(Item i)
    {
        var sender = NameOf(i.UserId) ?? i.Username ?? "…";
        return new(i.Kind, sender, i.Conversation ?? sender, i.At, i.Text);
    }

    private string? NameOf(string? id) =>
        id is null ? null : id == _me && _meName is not null ? _meName : _people.GetValueOrDefault(id);

    private Item? ToItem(JsonNode? m)
    {
        var ch = m?["channel"];
        var channel = Text(ch?["id"]);
        var ts = Text(m?["ts"]);
        if (channel is null || ParseTs(ts) is not { } value) return null;
        var user = Text(m?["user"]);
        if (user is not null && user == _me) return null; // your own message
        var im = Bool(ch?["is_im"]) || Text(m?["type"]) == "im"; // Slack documents a DM match as type "im"
        var mpim = Bool(ch?["is_mpim"]);
        var name = Text(ch?["name"]);
        var thread = ThreadOf(Text(m?["permalink"]));
        return new(channel + ":" + ts, channel, thread == ts ? null : thread, value, im || mpim ? "dm" : "mention",
            user, CleanName(Text(m?["username"])),
            im ? null : mpim ? CleanName(name is null ? null : GroupName(name)) ?? "…" : "#" + (CleanName(name) ?? "…"),
            Plain(MessageText(m), NameOf));
    }

    /// <summary>Senders, then people mentioned in the text: the ones to name.</summary>
    private static IEnumerable<string> PeopleIn(List<JsonNode> matches) =>
        matches.Select(m => Text(m["user"]))
            .Concat(matches.SelectMany(m => MentionedUser.Matches(Text(m["text"]) ?? "").Select(x => x.Groups[1].Value)))
            .OfType<string>().Distinct(StringComparer.Ordinal);

    private async Task<List<JsonNode>> Search(string query, string token, CancellationToken ct, Action<HttpResponseHeaders>? headers = null)
    {
        var r = await Call("search.messages", [("query", query), ("sort", "timestamp"), ("sort_dir", "desc"), ("count", SearchCount.ToString(CultureInfo.InvariantCulture))], token, ct, headers);
        return (r["messages"]?["matches"] as JsonArray ?? []).OfType<JsonNode>().ToList();
    }

    /// <summary>A lookup of something not there for the user (see Unavailable) is null; any other error fails the poll.</summary>
    private async Task<JsonNode?> Optional(string method, (string Key, string Value)[] args, string token, CancellationToken ct)
    {
        try { return await Call(method, args, token, ct); }
        catch (SlackErrorException e) when (Unavailable(e)) { return null; }
    }

    private async Task<JsonNode> Call(string method, (string Key, string Value)[] args, string token, CancellationToken ct,
        Action<HttpResponseHeaders>? headers = null)
    {
        if (!token.StartsWith("xoxp-", StringComparison.Ordinal))
            throw new SlackErrorException("The Slack token must be a user token that starts with xoxp-. See docs/SLACK.md.");
        var query = string.Join('&', args.Select(a => a.Key + "=" + Uri.EscapeDataString(a.Value)));
        using var request = new HttpRequestMessage(HttpMethod.Get, Api + method + (query.Length > 0 ? "?" + query : ""));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new SlackErrorException(RateLimitMessage, "ratelimited", true, RetryAfter(response.Headers.RetryAfter, _time.GetUtcNow()));
        if (!response.IsSuccessStatusCode)
            throw new SlackErrorException($"Slack is temporarily unavailable (HTTP {(int)response.StatusCode}).");
        JsonNode? body;
        try { body = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct)); }
        catch (JsonException) { throw new SlackErrorException("Slack returned an unreadable response."); }
        if (body is not null && Bool(body["ok"]))
        {
            headers?.Invoke(response.Headers);
            return body;
        }
        var code = Text(body?["error"]) is { Length: > 0 and <= 64 } c && c.All(ch => char.IsAsciiLetterLower(ch) || ch == '_') ? c : "unknown_error";
        if (code == "ratelimited") throw new SlackErrorException(RateLimitMessage, code, true);
        throw new SlackErrorException(SlackErrorException.IsAuth(code)
            ? $"Slack refused the token ({code}). Paste a new user token in Settings › General › Slack."
            : code == "missing_scope"
                ? "The Slack app is missing a permission (missing_scope). Create it from the manifest in docs/SLACK.md and paste its new token."
                : $"Slack returned an error ({code}). The agent will try again.", code);
    }

    /// <summary>Slack's Retry-After as given (a delay or a date), without the 15-minute cap of Steam's helper.</summary>
    private static TimeSpan? RetryAfter(RetryConditionHeaderValue? value, DateTimeOffset now) =>
        value?.Delta ?? (value?.Date is { } date ? date - now : null);

    /// <summary>After a failure: the longer of the back-off (1, 2, 4, 8, 15 minutes) and Slack's Retry-After, at most an hour.</summary>
    internal static TimeSpan RateLimitWait(int failures, TimeSpan? retryAfter)
    {
        var backoff = SteamMonitor.RateLimitDelay(failures, null);
        return retryAfter is { } asked && asked > backoff ? (asked < MaxRetryAfter ? asked : MaxRetryAfter) : backoff;
    }

    private const string RateLimitMessage = "Slack is rate limiting requests. The agent will retry automatically.";

    internal static string UserError(Exception ex) => ex switch
    {
        SlackErrorException safe => safe.Message,
        HttpRequestException => "Could not reach Slack. Check the internet connection and try again.",
        OperationCanceledException => "Slack did not respond in time. Try again later.",
        _ => "Could not refresh Slack. Check the Slack settings and try again.",
    };

    internal static string Redact(string message, string token) => string.IsNullOrEmpty(token)
        ? message : message.Replace(token, "[redacted]", StringComparison.Ordinal);

    // ---------------------------------------------------------------- Slack's text

    private static readonly Regex Token = new(@"<((?:[@#!]|[a-z][a-z0-9+.-]*:)[^<>]*)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex MentionedUser = new(@"<@([UW][A-Z0-9]+)", RegexOptions.CultureInvariant);
    private static readonly Regex Spaces = new(@"[\s\p{Cc}]+", RegexOptions.CultureInvariant);
    /// <summary>A label that is itself a URL (it has a scheme) or a host followed by a path, query or fragment.</summary>
    private static readonly Regex UrlLabel = new(@"^\s*(?:[a-z][a-z0-9+.-]*:\S+|[^\s/?#]+\.[^\s/?#]+[/?#]\S*)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Slack's markup as one line of plain text, at most 140 characters: &lt;@U1|ann&gt; is @ann, &lt;url|label&gt; is the label.
    /// A link without a label, or with a label that is itself a URL, is its host (http and https) or "[link]", never its path;
    /// a label of words stays as written. A person or channel without a known
    /// name is "@…" or "#…", never its id.
    /// Only &lt;@…&gt;, &lt;#…&gt;, &lt;!…&gt; and &lt;scheme:…&gt; are tokens; entities are decoded last, so the result is text, never markup.
    /// </summary>
    internal static string Plain(string? text, Func<string, string?> nameOf)
    {
        var linked = Token.Replace(text ?? "", match =>
        {
            var inner = match.Groups[1].Value;
            var bar = inner.IndexOf('|');
            var target = bar < 0 ? inner : inner[..bar];
            var label = bar < 0 ? "" : inner[(bar + 1)..];
            var id = target[1..];
            return target[0] switch
            {
                '@' => "@" + (label.Length > 0 ? label : nameOf(id) ?? "…"),
                '#' => "#" + (label.Length > 0 ? label : "…"),
                '!' => label.Length > 0 ? label : "@" + id.Split('^')[0],
                _ => label.Length > 0 && !UrlLabel.IsMatch(label) ? label
                    : Uri.TryCreate(target, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                        ? uri.Host : "[link]",
            };
        });
        return Fold(linked.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&"), MaxText);
    }

    /// <summary>Whitespace and control characters folded to single spaces and trimmed; cut at max, never inside a surrogate pair.</summary>
    private static string Fold(string text, int max)
    {
        var folded = Spaces.Replace(text, " ").Trim();
        return folded.Length <= max ? folded : folded[..(char.IsHighSurrogate(folded[max - 1]) ? max - 1 : max)];
    }

    /// <summary>A name (display name, real name, handle, conversation) as the phone gets it: one line, at most 60 characters.</summary>
    private static string? CleanName(string? name) => NonEmpty(name) is { } n ? NonEmpty(Fold(n, MaxName)) : null;

    /// <summary>Bot messages often carry their text in attachments.</summary>
    private static string? MessageText(JsonNode? m) => NonEmpty(Text(m?["text"]))
        ?? string.Join(" · ", (m?["attachments"] as JsonArray ?? []).Select(a => NonEmpty(Text(a?["text"])) ?? NonEmpty(Text(a?["fallback"]))).OfType<string>());

    /// <summary>A reply's permalink carries its thread's ts; a top-level message's does not.</summary>
    internal static string? ThreadOf(string? permalink) => permalink is null ? null
        : Regex.Match(permalink, @"[?&]thread_ts=(\d+\.\d+)", RegexOptions.CultureInvariant) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>A group DM's name ("mpdm-ann--bob--me-1") as "ann, bob, me".</summary>
    internal static string GroupName(string name) =>
        string.Join(", ", Regex.Replace(Regex.Replace(name, "^mpdm-", ""), @"-\d+$", "").Split("--", StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Slack's ts ("1700000000.123456") as an exact decimal.</summary>
    internal static decimal? ParseTs(string? ts) =>
        decimal.TryParse(ts, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : null;

    private static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static bool Bool(JsonNode? value) => value is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    private static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
