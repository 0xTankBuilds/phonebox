using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

// The GitHub widget lists the unread notifications themselves, not only their count.
public sealed class GitHubNotificationTests
{
    [Fact]
    public void NotificationsBecomeRows()
    {
        using var doc = JsonDocument.Parse("""
            [
              {"reason":"review_requested","updated_at":"2026-11-29T12:00:00Z","repository":{"full_name":"me/app"},
               "subject":{"title":"Fix login","url":"https://api.github.com/repos/me/app/pulls/42","type":"PullRequest"}},
              {"reason":"subscribed","updated_at":"2026-11-28T08:00:00Z","repository":{"full_name":"org/lib"},
               "subject":{"title":"v2.0","url":"https://api.github.com/repos/org/lib/releases/123","type":"Release"}},
              {"reason":"mention","repository":{"full_name":"org/lib"}},
              {"reason":"mention","repository":{"full_name":"org/lib"},
               "subject":{"title":"Crash on start","url":"https://api.github.com/repos/org/lib/issues/7","type":"Issue"}}
            ]
            """);
        var rows = GitHubMonitor.ParseNotifications(doc.RootElement, 12);
        Assert.Equal(3, rows.Count);
        Assert.Equal(new GhNote("me/app", "Fix login", "PullRequest", "review_requested", 42,
            DateTimeOffset.Parse("2026-11-29T12:00:00Z").ToUnixTimeMilliseconds()), rows[0]);
        Assert.Equal(0, rows[1].Number); // a release has no issue number
        Assert.Equal(("Issue", 7), (rows[2].Type, rows[2].Number));
        Assert.Single(GitHubMonitor.ParseNotifications(doc.RootElement, 1));
    }

    private static ConfigStore Config(bool? notifications)
    {
        var dir = Directory.CreateTempSubdirectory("pb-ghnotes-").FullName;
        var path = Path.Combine(dir, "config.json");
        var options = notifications is { } on ? new Dictionary<string, object> { ["notifications"] = on } : new Dictionary<string, object>();
        File.WriteAllText(path, JsonSerializer.Serialize(new { pages = new[] { new { id = "p", title = "p", enabled = true,
            widgets = new[] { new { id = "g", type = "github", x = 0, y = 0, w = 5, h = 6, options } } } } }));
        return new ConfigStore(path);
    }

    [Theory]
    [InlineData(null, false)]   // the default: off
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void NotificationTitlesReachThePhoneOnlyWhenAWidgetAsksForThem(bool? option, bool shared)
    {
        var gh = new GitHubMonitor(Microsoft.Extensions.Logging.Abstractions.NullLogger<GitHubMonitor>.Instance, Config(option));
        typeof(GitHubMonitor).GetField("_snap", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(gh, new GhSnapshot("me", 3, [], [], 0, null)
                { NotificationItems = [new GhNote("me/private", "Secret title", "Issue", "mention", 1, 0)] });
        var snap = gh.Snapshot()!;
        Assert.Equal(3, snap.Notifications); // the bell's count stays either way
        Assert.Equal(shared ? 1 : 0, snap.NotificationItems.Count);
        Assert.Equal(shared, gh.NotesWanted);
    }
}

// #1181: only a GitHub widget on an enabled page (or an enabled Smart Stack child) with the option set to true asks for
// the notification titles.
public sealed class GitHubNotificationOptInTests
{
    private static AgentConfig Load(string json)
    {
        var dir = Directory.CreateTempSubdirectory("pb-ghnotes-optin-").FullName;
        try
        {
            var path = Path.Combine(dir, "config.json");
            File.WriteAllText(path, json);
            return new ConfigStore(path).Get();
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Theory]
    [InlineData("""{"pages":[{"id":"h","enabled":true,"widgets":[]},{"id":"a","enabled":false,"widgets":[{"id":"g","type":"github","options":{"notifications":true}}]}]}""", false)]
    [InlineData("""{"pages":[{"id":"a","enabled":true,"widgets":[{"id":"g","type":"github","options":{"notifications":"yes"}}]}]}""", false)]
    [InlineData("""{"pages":[{"id":"a","enabled":true,"widgets":[{"id":"g","type":"github-stars","options":{"notifications":true}}]}]}""", false)]
    [InlineData("""{"pages":[{"id":"a","enabled":true,"widgets":[{"id":"s","type":"stack","options":{"widgets":[{"id":"g","type":"github","enabled":false,"options":{"notifications":true}}]}}]}]}""", false)]
    [InlineData("""{"pages":[{"id":"a","enabled":true,"widgets":[{"id":"s","type":"stack","options":{"widgets":[{"id":"g","type":"github","enabled":true,"options":{"notifications":true}}]}}]}]}""", true)]
    public void OnlyAnEnabledGitHubWidgetWithTheOptionAsks(string json, bool wanted) =>
        Assert.Equal(wanted, GitHubMonitor.NotesWantedBy(Load(json)));
}
