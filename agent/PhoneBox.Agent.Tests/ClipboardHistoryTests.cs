using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

// Clipboard history: off until the widget allows it, the last ten texts, no duplicates, and the phone picks by id only.
[Collection("Macro recorders")] // sets the shared Clipboard.TestBackend
public sealed class ClipboardHistoryTests
{
    [Fact]
    public void KeepsTheLastTenWithoutDuplicates()
    {
        var items = new List<ClipItem>();
        for (int i = 1; i <= 12; i++) items = ClipboardHistory.Add(items, "text " + i, i, i);
        Assert.Equal(ClipboardHistory.MaxItems, items.Count);
        Assert.Equal("text 12", items[0].Text);
        items = ClipboardHistory.Add(items, "text 5", 13, 13);
        Assert.Equal("text 5", items[0].Text);
        Assert.Single(items, i => i.Text == "text 5");
        Assert.Same(items, ClipboardHistory.Add(items, "   ", 14, 14));
        Assert.Same(items, ClipboardHistory.Add(items, new string('x', ClipboardHistory.MaxChars + 1), 15, 15));
    }

    private static ClipboardHistory With(Dictionary<string, object>? options)
    {
        var dir = Directory.CreateTempSubdirectory("pb-clip-").FullName;
        var path = Path.Combine(dir, "config.json");
        var widget = options is null ? "" : JsonSerializer.Serialize(new { id = "c", type = "clipboard", x = 0, y = 0, w = 4, h = 4, options });
        File.WriteAllText(path, "{\"pages\":[{\"id\":\"p\",\"title\":\"p\",\"enabled\":true,\"widgets\":[" + widget + "]}]}");
        return new ClipboardHistory(new ConfigStore(path), Microsoft.Extensions.Logging.Abstractions.NullLogger<ClipboardHistory>.Instance);
    }

    [Fact]
    public void NothingIsRecordedOrPastedUntilTheWidgetAllowsIt()
    {
        Assert.False(With(null).Recording);                                      // no widget
        Assert.False(With(new() { ["title"] = "Clipboard" }).Recording);         // the default: off
        if (OperatingSystem.IsWindows()) Assert.True(With(new() { ["record"] = true }).Recording);
    }

    [Fact]
    public void OnlyTheTappedWidgetsOwnOptionsAllowPuttingBackAndPasting()
    {
        var dir = Directory.CreateTempSubdirectory("pb-clip-").FullName;
        var path = Path.Combine(dir, "config.json");
        object W(string id, Dictionary<string, object> options) => new { id, type = "clipboard", x = 0, y = 0, w = 4, h = 4, options };
        var widgets = new[]
        {
            W("plain", new() { ["record"] = true }),                         // records, never pastes
            W("paste", new() { ["record"] = true, ["paste"] = true }),       // records and pastes
            W("off", new() { ["record"] = false, ["paste"] = true }),        // paste without record: nothing
        };
        File.WriteAllText(path, JsonSerializer.Serialize(new { pages = new[] { new { id = "p", title = "p", enabled = true, widgets } } }));
        var cfg = new ConfigStore(path).Get();
        var plain = Assert.IsType<WidgetConfig>(ClipboardHistory.Tapped(cfg, null, "p/plain"));
        Assert.False(ClipboardHistory.Pastes(plain)); // another widget pasting decides nothing for this one
        Assert.True(ClipboardHistory.Pastes(Assert.IsType<WidgetConfig>(ClipboardHistory.Tapped(cfg, null, "p/paste"))));
        Assert.Null(ClipboardHistory.Tapped(cfg, null, "p/off"));
        Assert.Null(ClipboardHistory.Tapped(cfg, null, "p/missing"));
        Assert.Null(ClipboardHistory.Tapped(cfg, null, null));
    }

    [Fact]
    public void ACopyReadBeforeAClearIsNotAddedAfterIt()
    {
        var c = With(new() { ["record"] = true });
        var before = c.Generation;
        c.Clear();
        c.Remember("read while clearing", before);
        Assert.Empty(c.Snapshot());
        c.Remember("copied after the clear", c.Generation);
        Assert.Single(c.Snapshot());
    }

    [Fact]
    public void ThePhoneGetsTheStartOfALongText()
    {
        var c = With(new() { ["record"] = true });
        c.Remember(new string('a', 1000));
        var shown = Assert.Single(c.Snapshot());
        Assert.Equal(ClipboardHistory.ShownChars + 1, shown.Text.Length); // the start and an ellipsis
        Assert.Equal(1000, shown.Chars);
        // an id that was never given out (recording, and so putting back, is Windows only)
        Assert.Equal(OperatingSystem.IsWindows() ? ClipboardHistory.UseResult.Gone : ClipboardHistory.UseResult.Refused,
            c.Use(99, new WidgetConfig { Id = "c", Type = "clipboard" }));
    }

    private sealed class MemoryClipboard : Clipboard.IBackend
    {
        private volatile string _text = "";
        public string? Get() => _text;
        public void Set(string text, bool sensitive) => _text = text;
    }

    [Fact]
    public async Task TwoTapsAtOnceEachPasteTheirOwnText()
    {
        if (!OperatingSystem.IsWindows()) return; // recording is Windows only
        var clip = new MemoryClipboard();
        Clipboard.TestBackend = clip;
        try
        {
            var c = With(new() { ["record"] = true, ["paste"] = true });
            c.Remember("first");
            c.Remember("second");
            var ids = c.Snapshot().ToDictionary(i => i.Text, i => i.Id);
            var pasted = new System.Collections.Concurrent.ConcurrentBag<string>();
            // the paste waits a moment, as the real one does; a second tap that may put its text back in the meantime
            // must not change what this one pastes
            c.Paste = () => { Thread.Sleep(150); pasted.Add(clip.Get()!); };
            var tapped = new WidgetConfig { Id = "c", Type = "clipboard", Options = new() { ["record"] = JsonSerializer.SerializeToElement(true), ["paste"] = JsonSerializer.SerializeToElement(true) } };
            var a = Task.Run(() => c.Use(ids["first"], tapped));
            await Task.Delay(30);
            var b = Task.Run(() => c.Use(ids["second"], tapped));
            Assert.Equal(ClipboardHistory.UseResult.Done, await a);
            Assert.Equal(ClipboardHistory.UseResult.Done, await b);
            Assert.Equal(new[] { "first", "second" }, pasted.OrderBy(x => x));
        }
        finally { Clipboard.TestBackend = null; }
    }

    [Fact]
    public async Task ATapWaitingBehindAnotherIsDroppedWhenItsWidgetStoppedRemembering()
    {
        if (!OperatingSystem.IsWindows()) return; // recording is Windows only
        var clip = new MemoryClipboard();
        Clipboard.TestBackend = clip;
        try
        {
            var c = With(new() { ["record"] = true, ["paste"] = true });
            c.Remember("first");
            c.Remember("second");
            var ids = c.Snapshot().ToDictionary(i => i.Text, i => i.Id);
            var pasted = new System.Collections.Concurrent.ConcurrentBag<string>();
            using var pasting = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            // the first tap holds the clipboard (inside its paste) until the test lets it go
            c.Paste = () => { pasting.Set(); release.Wait(); pasted.Add(clip.Get()!); };
            var on = new WidgetConfig { Id = "c", Type = "clipboard", Options = new() { ["record"] = JsonSerializer.SerializeToElement(true), ["paste"] = JsonSerializer.SerializeToElement(true) } };
            WidgetConfig? second = on; // the second tap's widget, as the route would look it up again
            var a = Task.Run(() => c.Use(ids["first"], on));
            Assert.True(pasting.Wait(5000));
            var b = Task.Run(() => c.Use(ids["second"], () => second));
            second = null; // its widget stops remembering while the tap waits
            release.Set();
            Assert.Equal(ClipboardHistory.UseResult.Done, await a);
            Assert.Equal(ClipboardHistory.UseResult.Refused, await b);
            Assert.Equal(new[] { "first" }, pasted);
            Assert.Equal("first", clip.Get());
        }
        finally { Clipboard.TestBackend = null; }
    }

    [Fact]
    public void OnlyAPhoneShowingARecordingWidgetGetsTheList()
    {
        var dir = Directory.CreateTempSubdirectory("pb-clip-").FullName;
        var path = Path.Combine(dir, "config.json");
        object W(string id, Dictionary<string, object> options) => new { id, type = "clipboard", x = 0, y = 0, w = 4, h = 4, options };
        var pages = new object[]
        {
            new { id = "desk", title = "desk", enabled = true, widgets = new[] { W("c", new() { ["record"] = true }) } },
            new { id = "other", title = "other", enabled = true, widgets = Array.Empty<object>() },
            new { id = "off", title = "off", enabled = false, widgets = new[] { W("c", new() { ["record"] = true }) } },
        };
        var phones = new object[] { new { id = "a", name = "a", pages = new[] { "desk" } }, new { id = "b", name = "b", pages = new[] { "other", "off" } } };
        File.WriteAllText(path, JsonSerializer.Serialize(new { pages, phones }));
        var cfg = new ConfigStore(path).Get();
        Assert.True(ClipboardHistory.Shows(cfg, "a"));
        Assert.False(ClipboardHistory.Shows(cfg, "b")); // its pages: none with the widget, and the one with it is off
        Assert.True(ClipboardHistory.Shows(cfg, null)); // a phone without its own selection shows every page
    }
}
