using System.Globalization;
using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

public class ChecklistEditTests
{
    private const string Layout = """
        {"pages":[{"id":"p","title":"P","widgets":[
          {"id":"cl","type":"checklist","options":{"title":"Today","items":["Milk","Eggs","Bread"],"daily":false}},
          {"id":"bare","type":"checklist"},
          {"id":"text","type":"checklist","options":{"items":"A\n\n B \r\nC"}},
          {"id":"n","type":"note","options":{"text":"keep"}},
          {"id":"c","type":"clock"}]}]}
        """;

    private static (ConfigStore Store, string Path) Make(string json = Layout)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"phonebox-checklist-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        return (new ConfigStore(path), path);
    }

    private static void Cleanup(string path)
    {
        File.Delete(path);
        File.Delete(path + ".bak");
    }

    private static WidgetConfig Widget(ConfigStore cfg, string id) => cfg.Get().Pages!.First(p => p.Id == "p").Widgets!.First(w => w.Id == id);

    private static string[] Saved(ConfigStore cfg, string id) =>
        [.. Widget(cfg, id).Options!["items"].EnumerateArray().Select(e => e.GetString()!)];

    private static ChecklistEdit.Result Apply(ConfigStore cfg, string widget, string? op, int? index = null, string? text = null, string? expect = null, long? version = null) =>
        ChecklistEdit.Apply(cfg, "p", widget, op, index?.ToString(CultureInfo.InvariantCulture), text, expect, version ?? cfg.Version);

    [Fact]
    public void AddsAnItemAtTheEnd()
    {
        var (cfg, path) = Make();
        try
        {
            var r = Apply(cfg, "cl", "add", text: "  Butter  ");
            Assert.Equal(200, r.Status);
            Assert.Equal(["Milk", "Eggs", "Bread", "Butter"], Saved(cfg, "cl"));
            Assert.Equal(["Milk", "Eggs", "Bread", "Butter"], r.Items);
            Assert.Equal(cfg.Version.ToString(CultureInfo.InvariantCulture), r.Version);
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void RenamesTheItemAtTheIndex()
    {
        var (cfg, path) = Make();
        try
        {
            var r = Apply(cfg, "cl", "rename", 1, "Free-range eggs", "Eggs");
            Assert.Equal(200, r.Status);
            Assert.Equal(["Milk", "Free-range eggs", "Bread"], Saved(cfg, "cl"));
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void RemovesTheItemAtTheIndex()
    {
        var (cfg, path) = Make();
        try
        {
            var r = Apply(cfg, "cl", "remove", 0, expect: "Milk");
            Assert.Equal(200, r.Status);
            Assert.Equal(["Eggs", "Bread"], Saved(cfg, "cl"));
            Assert.Equal(["Eggs", "Bread"], r.Items);
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void TheLastItemCanBeRemoved()
    {
        var (cfg, path) = Make("""{"pages":[{"id":"p","title":"P","widgets":[{"id":"cl","type":"checklist","options":{"items":["Only"]}}]}]}""");
        try
        {
            Assert.Equal(200, Apply(cfg, "cl", "remove", 0, expect: "Only").Status);
            Assert.Empty(Saved(cfg, "cl"));
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void AWidgetWithoutItemsStartsFromTheCatalogDefault()
    {
        var (cfg, path) = Make();
        try
        {
            Assert.Equal(200, Apply(cfg, "bare", "remove", 1, expect: "Stretch").Status);
            Assert.Equal(["Water the plants", "Inbox zero"], Saved(cfg, "bare"));
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void ItemsSavedAsTextAreReadLineByLineAsThePanelShowsThem()
    {
        var (cfg, path) = Make();
        try
        {
            // "A", "", " B ", "C": the empty line is not a row, so index 1 is "B"
            Assert.Equal(["A", "B", "C"], ChecklistEdit.Read(Widget(cfg, "text")));
            Assert.Equal(200, Apply(cfg, "text", "rename", 1, "Bee", "B").Status);
            Assert.Equal(["A", "Bee", "C"], Saved(cfg, "text"));
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void AMissingVersionIsRefused()
    {
        var (cfg, path) = Make();
        try
        {
            var r = ChecklistEdit.Apply(cfg, "p", "cl", "add", null, "x", null, expectedVersion: null);
            Assert.Equal(400, r.Status);
            Assert.Equal("version is missing", r.Error);
            Assert.Equal(["Milk", "Eggs", "Bread"], Saved(cfg, "cl"));
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void AVersionTheAgentNeverHadIsAConflict()
    {
        var (cfg, path) = Make();
        try { Assert.Equal(409, Apply(cfg, "cl", "add", text: "x", version: -1).Status); }
        finally { Cleanup(path); }
    }

    [Fact]
    public void AStaleVersionIsAConflictAndChangesNothing()
    {
        var (cfg, path) = Make();
        try
        {
            var stale = cfg.Version;
            Assert.Equal(200, Apply(cfg, "cl", "add", text: "Butter").Status);
            Assert.Equal(409, Apply(cfg, "cl", "remove", 0, expect: "Milk", version: stale).Status);
            Assert.Equal(["Milk", "Eggs", "Bread", "Butter"], Saved(cfg, "cl"));
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void AnotherTextAtTheIndexIsAConflict()
    {
        var (cfg, path) = Make();
        try
        {
            Assert.Equal(409, Apply(cfg, "cl", "remove", 1, expect: "Milk").Status);
            Assert.Equal(409, Apply(cfg, "cl", "rename", 0, "Oat milk", "Eggs").Status);
            Assert.Equal(["Milk", "Eggs", "Bread"], Saved(cfg, "cl"));
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void AnIndexOutOfRangeIsAConflict()
    {
        var (cfg, path) = Make();
        try
        {
            Assert.Equal(409, Apply(cfg, "cl", "remove", 3, expect: "Bread").Status);
            Assert.Equal(409, Apply(cfg, "cl", "rename", 7, "x", "x").Status);
        }
        finally { Cleanup(path); }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("one")]
    public void ABadIndexIsRefused(string? index)
    {
        var (cfg, path) = Make();
        try { Assert.Equal(400, ChecklistEdit.Apply(cfg, "p", "cl", "remove", index, null, "Milk", cfg.Version).Status); }
        finally { Cleanup(path); }
    }

    [Fact]
    public void ARenameOrRemoveWithoutExpectIsRefused()
    {
        var (cfg, path) = Make();
        try { Assert.Equal(400, Apply(cfg, "cl", "remove", 0).Status); }
        finally { Cleanup(path); }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("move")]
    [InlineData("")]
    public void AnUnknownOperationIsRefused(string? op)
    {
        var (cfg, path) = Make();
        try { Assert.Equal(400, Apply(cfg, "cl", op, text: "x").Status); }
        finally { Cleanup(path); }
    }

    [Fact]
    public void OtherWidgetTypesAreRefused()
    {
        var (cfg, path) = Make();
        try
        {
            Assert.Equal(400, Apply(cfg, "n", "add", text: "x").Status);
            Assert.Equal(400, Apply(cfg, "c", "add", text: "x").Status);
            Assert.Equal("keep", Widget(cfg, "n").Options!["text"].GetString());
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void UnknownWidgetIsNotFound()
    {
        var (cfg, path) = Make();
        try
        {
            Assert.Equal(404, Apply(cfg, "missing", "add", text: "x").Status);
            Assert.Equal(404, ChecklistEdit.Apply(cfg, "nope", "cl", "add", null, "x", null, cfg.Version).Status);
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void TextOverTheLimitIsRefused()
    {
        var (cfg, path) = Make();
        try
        {
            Assert.Equal(400, Apply(cfg, "cl", "add", text: new string('x', ChecklistEdit.MaxLength + 1)).Status);
            Assert.Equal(200, Apply(cfg, "cl", "add", text: new string('x', ChecklistEdit.MaxLength)).Status);
        }
        finally { Cleanup(path); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two\nlines")]
    [InlineData("trailing\n")]
    [InlineData("tab\there")]
    [InlineData("bell\u0007")]
    [InlineData("line\u2028separator")]
    [InlineData("para\u2029separator")]
    public void EmptyTextAndControlCharactersAreRefused(string text)
    {
        var (cfg, path) = Make();
        try
        {
            Assert.Equal(400, Apply(cfg, "cl", "add", text: text).Status);
            Assert.Equal(400, Apply(cfg, "cl", "rename", 0, text, "Milk").Status);
            Assert.Equal(["Milk", "Eggs", "Bread"], Saved(cfg, "cl"));
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void AMissingTextIsRefused()
    {
        var (cfg, path) = Make();
        try { Assert.Equal(400, Apply(cfg, "cl", "add").Status); }
        finally { Cleanup(path); }
    }

    [Fact]
    public void AListStopsAtFiftyItems()
    {
        var items = JsonSerializer.Serialize(Enumerable.Range(1, ChecklistEdit.MaxItems - 1).Select(i => $"Item {i}"));
        var (cfg, path) = Make("""{"pages":[{"id":"p","title":"P","widgets":[{"id":"cl","type":"checklist","options":{"items":""" + items + "}}]}]}");
        try
        {
            Assert.Equal(200, Apply(cfg, "cl", "add", text: "Fiftieth").Status);
            var r = Apply(cfg, "cl", "add", text: "One too many");
            Assert.Equal(400, r.Status);
            Assert.Equal("too many items", r.Error);
            Assert.Equal(ChecklistEdit.MaxItems, Saved(cfg, "cl").Length);
            // a rename still works on a full list
            Assert.Equal(200, Apply(cfg, "cl", "rename", 0, "First", "Item 1").Status);
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void OtherWidgetsAndOptionsAreUntouched()
    {
        var (cfg, path) = Make();
        try
        {
            Assert.Equal(200, Apply(cfg, "cl", "add", text: "Butter").Status);
            var w = Widget(cfg, "cl");
            Assert.Equal("Today", w.Options!["title"].GetString());
            Assert.Equal(JsonValueKind.False, w.Options!["daily"].ValueKind);
            Assert.Null(Widget(cfg, "bare").Options);
            Assert.Equal(JsonValueKind.String, Widget(cfg, "text").Options!["items"].ValueKind);
            Assert.Equal("keep", Widget(cfg, "n").Options!["text"].GetString());
            Assert.Null(Widget(cfg, "c").Options);
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void EntriesThePanelSkipsAreSkippedHereToo()
    {
        // null, a list and an object are left out on both sides (clItems in widgets/time.js), so an index means one row
        var (cfg, path) = Make("""
            {"pages":[{"id":"p","title":"P","widgets":[{"id":"cl","type":"checklist","options":{"items":[null,"Milk",["x"],{"a":1},"Eggs",3]}}]}]}
            """);
        try
        {
            Assert.Equal(["Milk", "Eggs", "3"], ChecklistEdit.Read(Widget(cfg, "cl")));
            var r = Apply(cfg, "cl", "remove", index: 1, expect: "Eggs");
            Assert.Equal(200, r.Status);
            Assert.Equal(["Milk", "3"], Saved(cfg, "cl"));
        }
        finally { Cleanup(path); }
    }
}
