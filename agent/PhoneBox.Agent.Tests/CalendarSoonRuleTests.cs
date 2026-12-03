using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>The "a calendar event starts in N minutes" condition (#982).</summary>
public sealed class CalendarSoonRuleTests
{
    private const long Now = 1_800_000_000_000;
    private const long Minute = 60_000;

    private static CalendarEvent Event(string title, long startsIn, bool allDay = false) =>
        new(title, Now + startsIn, Now + startsIn + 30 * Minute, allDay, null, "Work", "#60a5fa");

    [Theory]
    [InlineData(10 * Minute, true)]      // exactly N minutes before: the window opens
    [InlineData(10 * Minute + 1, false)] // a millisecond earlier: not yet
    [InlineData(1, true)]                // until the start
    [InlineData(0, false)]               // it has started: "a calendar event is on" takes over
    [InlineData(-5 * Minute, false)]     // already running
    public void HoldsFromNMinutesBeforeTheStartUntilTheStart(long startsIn, bool holds)
    {
        var ev = CalendarMonitor.StartingSoon([Event("Standup", startsIn)], [], 10, Now);
        Assert.Equal(holds, ev is not null);
    }

    [Fact]
    public void AllDayEventsDoNotCount()
    {
        Assert.Null(CalendarMonitor.StartingSoon([Event("Holiday", 5 * Minute, allDay: true)], [], 10, Now));
    }

    [Fact]
    public void TheSoonestMatchingEventIsTheDetail()
    {
        var events = new[] { Event("Lunch", 8 * Minute), Event("Design review", 9 * Minute), Event("1:1 call", 3 * Minute) };
        Assert.Equal("1:1 call", CalendarMonitor.StartingSoon(events, [], 10, Now)?.Title);
        Assert.Equal("Design review", CalendarMonitor.StartingSoon(events, ["REVIEW", "standup"], 10, Now)?.Title);
        Assert.Null(CalendarMonitor.StartingSoon(events, ["retro"], 10, Now));
    }

    [Fact]
    public void ARecurringEventCountsForEachOccurrence()
    {
        // weekly at 09:00 UTC from Monday 5 January 2026; the occurrence of 12 January is the one coming up
        var feed = "BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:standup\nDTSTART:20260105T090000Z\nDTEND:20260105T091500Z\nRRULE:FREQ=WEEKLY\nSUMMARY:Standup\nEND:VEVENT\nEND:VCALENDAR\n";
        var from = new DateTime(2026, 1, 11, 0, 0, 0, DateTimeKind.Utc);
        var events = Ics.Parse(feed, from, from.AddDays(14)).ToList();
        long At(int day, int hour, int minute) => new DateTimeOffset(2026, 1, day, hour, minute, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        Assert.Equal(At(12, 9, 0), CalendarMonitor.StartingSoon(events, [], 15, At(12, 8, 50))?.Start);
        Assert.Null(CalendarMonitor.StartingSoon(events, [], 15, At(12, 9, 5)));  // that one started
        Assert.Equal(At(19, 9, 0), CalendarMonitor.StartingSoon(events, [], 15, At(19, 8, 45))?.Start);
        Assert.Null(CalendarMonitor.StartingSoon(events, [], 15, At(15, 8, 50))); // no occurrence that Thursday
    }

    [Theory]
    [InlineData(null, 10)] // the default
    [InlineData(0.0, 1)]
    [InlineData(7.6, 8)]
    [InlineData(500.0, 120)]
    public void TheMinutesAreOneToTwoHours(double? value, int expected) =>
        Assert.Equal(expected, RuleEngine.CalendarSoonMinutes(value));

    [Fact]
    public void TheSavedMinutesAreClampedAndTheTriggerIsKnown()
    {
        Assert.Contains("calendar-soon", RuleConfig.Triggers);
        var path = Path.Combine(Path.GetTempPath(), $"phonebox-cfg-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """{ "rules": [ { "when": "calendar-soon", "value": 600, "then": "notify" }, { "when": "calendar-soon", "value": 0, "then": "notify" }, { "when": "calendar-soon", "then": "notify" } ] }""");
        try
        {
            var rules = new ConfigStore(path).Get().Rules;
            Assert.Equal(3, rules.Count); // not dropped as an unknown trigger
            Assert.Equal(120, rules[0].Value);
            Assert.Equal(1, rules[1].Value);
            Assert.Null(rules[2].Value); // no value: 10 minutes when checked
        }
        finally { File.Delete(path); }
    }
    /// <summary>A rule engine with one calendar-soon rule (N = 60) and a calendar whose events the test sets.</summary>
    private sealed class Engine : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), $"phonebox-soon-{Guid.NewGuid():N}");
        private readonly CalendarMonitor _calendar;
        public readonly PushStore Push;
        public readonly RuleEngine Rules;
        public readonly long Now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public Engine(int forSec = 0)
        {
            Directory.CreateDirectory(_dir);
            var path = Path.Combine(_dir, "config.json");
            File.WriteAllText(path, $$"""{ "rules": [ { "id": "soon", "name": "Soon", "when": "calendar-soon", "value": 60, "forSec": {{forSec}}, "then": "notify", "text": "{detail}" } ] }""");
            var cfg = new ConfigStore(path);
            Push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "push.json"));
            _calendar = new CalendarMonitor(cfg, NullLogger<CalendarMonitor>.Instance);
            Rules = new RuleEngine(cfg, Push, new SessionMonitor(NullLogger<SessionMonitor>.Instance), new MediaMonitor(NullLogger<MediaMonitor>.Instance),
                new SystemMonitor(NullLogger<SystemMonitor>.Instance), new PrivacyMonitor(NullLogger<PrivacyMonitor>.Instance), _calendar,
                new ObsMonitor(cfg, NullLogger<ObsMonitor>.Instance), new QuotaMonitor(NullLogger<QuotaMonitor>.Instance), new GitHubMonitor(NullLogger<GitHubMonitor>.Instance),
                new BatteryMonitor(NullLogger<BatteryMonitor>.Instance), new PingMonitor(), new AudioControl(), NullLogger<RuleEngine>.Instance);
        }

        public CalendarEvent At(string title, long startsIn, string feed = "https://example.test/work.ics", string calendar = "Calendar") =>
            new(title, Now + startsIn, Now + startsIn + 30 * Minute, false, null, calendar, "#60a5fa") { Source = CalendarEvent.SourceOf(feed) };

        public void Feed(params CalendarEvent[] events) =>
            typeof(CalendarMonitor).GetField("_snap", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(_calendar, new CalendarSnapshot(events.OrderBy(e => e.Start).ThenBy(e => e.Title).ToList(), Now, []));

        /// <summary>Runs one pass and returns the notification texts it sent.</summary>
        public List<string?> Pass()
        {
            var seq = Push.Seq;
            Rules.Evaluate();
            return Push.Since(seq).Where(e => e.Kind == "notify").Select(e => e.Data!.Value.GetProperty("text").GetString()).ToList();
        }

        public void Dispose() { Push.Dispose(); Directory.Delete(_dir, true); }
    }

    [Fact]
    public void OverlappingWindowsActOncePerEvent()
    {
        // N = 60 with meetings at +5 and +35 minutes: both windows are open, so the condition never lets go between them
        using var e = new Engine();
        e.Feed(e.At("Standup", 5 * Minute), e.At("Design review", 35 * Minute));
        Assert.Equal(["Standup"], e.Pass());
        Assert.Empty(e.Pass()); // the same event: no second action
        Assert.Contains("soon", e.Rules.Active());

        e.Feed(e.At("Standup", -Minute), e.At("Design review", 29 * Minute)); // the standup began
        Assert.Equal(["Design review"], e.Pass());
        Assert.Empty(e.Pass());

        e.Feed(e.At("Standup", -Minute), e.At("Design review", 29 * Minute), e.At("Standup", 40 * Minute)); // same title, later start
        Assert.Empty(e.Pass()); // still the review coming up first
    }

    [Fact]
    public void EventsStartingTogetherEachGetTheAction()
    {
        using var e = new Engine();
        e.Feed(e.At("Standup", 5 * Minute), e.At("Design review", 5 * Minute));
        Assert.Equal(["Design review · Standup"], e.Pass()); // one window for both, both named
        Assert.Empty(e.Pass());

        e.Feed(e.At("Standup", 5 * Minute), e.At("Design review", 5 * Minute), e.At("1:1", 5 * Minute)); // added later at the same time
        Assert.Equal(["1:1"], e.Pass()); // only the new one

        // the same title and time in another feed is another event, also when both feeds have the same (default) name
        e.Feed(e.At("Standup", 5 * Minute), e.At("Design review", 5 * Minute), e.At("1:1", 5 * Minute), e.At("1:1", 5 * Minute, "https://example.test/home.ics"));
        Assert.Equal(["1:1"], e.Pass());
        Assert.Empty(e.Pass());
    }

    [Fact]
    public void ARepeatWaitsForTheRulesOwnDurationAfterAnInterruption()
    {
        using var e = new Engine(forSec: 1);
        e.Feed(e.At("Standup", 5 * Minute));
        Assert.Empty(e.Pass()); // has to hold for a second first
        Thread.Sleep(1100);
        Assert.Equal(["Standup"], e.Pass());

        e.Feed(); // a moment without an event (shorter than the rule's rest time, so it stays active)
        Assert.Empty(e.Pass());
        Assert.Contains("soon", e.Rules.Active());

        e.Feed(e.At("Design review", 6 * Minute));
        Assert.Empty(e.Pass()); // a new event, but the condition is back only now
        Thread.Sleep(1100);
        Assert.Equal(["Design review"], e.Pass());
    }

    [Fact]
    public void TheFeedIdentityStaysOffThePhoneAndOutOfTheAddress()
    {
        var url = "https://calendar.example.test/private/secret-token/basic.ics";
        var ev = new CalendarEvent("Standup", Now, Now + Minute, false, null, "Calendar", "#60a5fa") { Source = CalendarEvent.SourceOf(url) };
        Assert.Equal(CalendarEvent.SourceOf(" " + url + " "), ev.Source); // stable for the same feed
        Assert.NotEqual(CalendarEvent.SourceOf("https://calendar.example.test/other.ics"), ev.Source);
        Assert.DoesNotContain("secret-token", ev.Source);
        var json = System.Text.Json.JsonSerializer.Serialize(ev);
        Assert.DoesNotContain(ev.Source, json); // not sent to the phone
    }
}
