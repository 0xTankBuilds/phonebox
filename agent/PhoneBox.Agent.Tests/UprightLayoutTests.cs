using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

/// <summary>A page's own upright layout (Settings › Pages › Upright): what the agent keeps and what the phone gets.</summary>
public class UprightLayoutTests
{
    [Theory]
    [InlineData("landscape")]
    [InlineData("portrait")]
    [InlineData("auto")]
    public void OlderLayoutsKeepPositionsAndReferencesOnRepeatedLoads(string orientation)
    {
        var json = """
            {"display":{"orientation":"MODE"}, "shortcuts":[{"id":"launch","label":"Launch","key":"ctrl+l"}],
             "pages":[{"id":"home","title":"Home","widgets":[
                 {"id":"launcher","type":"button","x":2,"y":1,"w":3,"h":2,"options":{"id":"launch"}},
                 {"id":"custom","type":"html","x":5,"y":1,"w":4,"h":2,"options":{"html":"<p>Widget</p>"}}
             ]},{"id":"other","title":"Other","widgets":[{"id":"clock","type":"clock","x":0,"y":0,"w":4,"h":2}]}]}
            """.Replace("MODE", orientation);
        var first = Load(json);
        var saved = JsonSerializer.Serialize(first, ConfigStore.WriteOpts);
        var second = Load(saved);
        Assert.Equal(orientation, second.Display.Orientation);
        Assert.Equal(["home", "other"], second.Pages.Select(p => p.Id));
        var widgets = second.Pages[0].Widgets!;
        var button = widgets.Single(w => w.Id == "launcher");
        Assert.Equal((2, 1, 3, 2), (button.X, button.Y, button.W, button.H));
        Assert.Equal("launch", button.Str("id"));
        Assert.Equal("<p>Widget</p>", widgets.Single(w => w.Id == "custom").Str("html"));
        Assert.Null(second.Pages[0].Upright);
        Assert.All(widgets, w => Assert.Null(w.LandscapeHidden));
        Assert.Equal(saved, JsonSerializer.Serialize(second, ConfigStore.WriteOpts));
    }

    [Fact]
    public void OrientationMembershipRoundTripsWithoutChangingWidgetLookups()
    {
        var original = Load("""
            {"pages":[{"id":"work","title":"Work","upright":true,"widgets":[
                 {"id":"upright","type":"app-console","x":0,"y":0,"w":6,"h":4,"landscapeHidden":true,
                  "upright":{"x":0,"y":4,"w":6,"h":4},"options":{"control":true}},
                 {"id":"landscape","type":"app-console","x":6,"y":0,"w":6,"h":4},
                 {"id":"neither","type":"app-console","x":0,"y":0,"w":6,"h":4,"landscapeHidden":true}
             ]}]}
            """);
        var config = Load(JsonSerializer.Serialize(original, ConfigStore.WriteOpts));
        var upright = config.Pages[0].Widgets![0];
        Assert.True(upright.LandscapeHidden);
        Assert.True(upright.Clone().LandscapeHidden);
        Assert.Equal(4, upright.Upright!.Y);
        Assert.Equal(0, upright.Y);
        Assert.NotNull(PanelWidgets.Find(config, null, "work/upright", "app-console"));
        Assert.NotNull(PanelWidgets.Find(config, null, "work/landscape", "app-console"));
        Assert.NotNull(PanelWidgets.Find(config, null, "work/neither", "app-console"));
        Assert.Contains(config.Widgets(enabledPagesOnly: true), w => w.Id == "neither");
        var pages = JsonSerializer.SerializeToElement(config.ToPublic(), ConfigStore.WriteOpts).GetProperty("pages");
        Assert.True(pages[0].GetProperty("widgets")[0].GetProperty("landscapeHidden").GetBoolean());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("false")]
    [InlineData("1")]
    [InlineData("\"true\"")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void AnInvalidVisibilityFlagKeepsTheLegacyLayoutAndItsOptions(string flag)
    {
        var config = Load($$$"""
            {"pages":[{"id":"example","title":"Example","upright":true,"widgets":[
                {"id":"note","type":"note","x":3,"y":1,"w":4,"h":2,"landscapeHidden":{{{flag}}},"options":{"text":"Keep me"}}
            ]}]}
            """);
        var page = Assert.Single(config.Pages);
        var widget = Assert.Single(page.Widgets!);
        Assert.Null(page.Upright);
        Assert.Null(widget.LandscapeHidden);
        Assert.Equal("Keep me", widget.Str("text"));
        Assert.Equal((3, 1, 4, 2), (widget.X, widget.Y, widget.W, widget.H));
        var publiclyVisible = JsonSerializer.SerializeToElement(config.ToPublic(), ConfigStore.WriteOpts).GetProperty("pages")[0];
        Assert.False(publiclyVisible.GetProperty("widgets")[0].TryGetProperty("landscapeHidden", out _));
    }

    private static AgentConfig Load(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), $"phonebox-upright-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        try { return new ConfigStore(path).Get(); }
        finally { File.Delete(path); }
    }

    private const string Page = """
        {"pages": [{"id": "games", "title": "Games", "upright": true, "widgets": [
          {"id": "a", "type": "note", "x": 0, "y": 0, "w": 5, "h": 2, "upright": {"x": 5, "y": 11, "w": 4, "h": 3}},
          {"id": "b", "type": "note", "x": 0, "y": 2, "w": 12, "h": 4, "upright": {"x": 0, "y": 0, "w": 9, "h": 20}},
          {"id": "c", "type": "note", "x": 5, "y": 0, "w": 7, "h": 2}
        ]}, {"id": "plain", "title": "Plain", "widgets": [
          {"id": "d", "type": "note", "x": 0, "y": 0, "w": 4, "h": 2, "upright": {"x": 1, "y": 1, "w": 2, "h": 2}}
        ]}]}
        """;

    [Fact]
    public void UprightPlacesStayInsideTheUprightGrid()
    {
        var pages = Load(Page).Pages;
        var games = pages.Single(p => p.Id == "games");
        Assert.True(games.Upright);
        var a = games.Widgets!.Single(w => w.Id == "a").Upright!;
        Assert.Equal((2, 9, 4, 3), (a.X, a.Y, a.W, a.H)); // moved back inside the 6 × 12 grid, size kept
        var b = games.Widgets!.Single(w => w.Id == "b").Upright!;
        Assert.Equal((0, 0, Catalog.UprightCols, Catalog.UprightRows), (b.X, b.Y, b.W, b.H));
        Assert.Null(games.Widgets!.Single(w => w.Id == "c").Upright); // left off the upright layout
        // the landscape places are untouched
        var landscape = games.Widgets!.Single(w => w.Id == "b");
        Assert.Equal((0, 2, 12, 4), (landscape.X, landscape.Y, landscape.W, landscape.H));
    }

    [Fact]
    public void APageWithoutItsOwnUprightLayoutDropsUprightPlaces()
    {
        var plain = Load(Page).Pages.Single(p => p.Id == "plain");
        Assert.Null(plain.Upright);
        Assert.Null(plain.Widgets!.Single().Upright);
        var off = Load(Page.Replace("\"upright\": true", "\"upright\": false")).Pages.Single(p => p.Id == "games");
        Assert.Null(off.Upright);
        Assert.All(off.Widgets!, w => Assert.Null(w.Upright));
    }

    [Fact]
    public void APageWhoseWidgetsHaveNoUprightPlaceIsArrangedAutomatically()
    {
        // what Replace widgets from a template used to leave behind: upright on, and none of the new widgets placed
        var page = Load("""
            {"pages": [{"id": "games", "title": "Games", "upright": true, "widgets": [
              {"id": "a", "type": "note", "x": 0, "y": 0, "w": 5, "h": 2},
              {"id": "b", "type": "note", "x": 0, "y": 2, "w": 12, "h": 4}
            ]}]}
            """).Pages.Single();
        Assert.Null(page.Upright);
        var pub = JsonSerializer.SerializeToElement(new AgentConfig { Pages = [page] }.ToPublic(), ConfigStore.WriteOpts);
        Assert.False(pub.GetProperty("pages")[0].TryGetProperty("upright", out _));
    }

    [Fact]
    public void ThePhoneGetsTheUprightLayout()
    {
        var pub = JsonSerializer.SerializeToElement(Load(Page).ToPublic(), ConfigStore.WriteOpts);
        var pages = pub.GetProperty("pages").EnumerateArray().ToList();
        var games = pages.Single(p => p.GetProperty("id").GetString() == "games");
        Assert.True(games.GetProperty("upright").GetBoolean());
        var a = games.GetProperty("widgets").EnumerateArray().Single(w => w.GetProperty("id").GetString() == "a").GetProperty("upright");
        Assert.Equal(2, a.GetProperty("x").GetInt32());
        Assert.Equal(9, a.GetProperty("y").GetInt32());
        // a page without its own layout sends nothing new, so an older app sees the same config as before
        var plain = pages.Single(p => p.GetProperty("id").GetString() == "plain");
        Assert.False(plain.TryGetProperty("upright", out _));
        Assert.False(plain.GetProperty("widgets")[0].TryGetProperty("upright", out _));
    }

    [Fact]
    public void ACopiedWidgetKeepsItsUprightPlaceSeparately()
    {
        var w = new WidgetConfig { Type = "note", Upright = new GridPlace { X = 1, Y = 2, W = 3, H = 4 } };
        var copy = w.Clone();
        copy.Upright!.X = 5;
        Assert.Equal(1, w.Upright.X);
    }
}
