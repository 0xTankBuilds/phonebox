using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

/// <summary>Open on phone for the phones picked in the settings (#1320): a page switch that names its phones reaches
/// only those, and everything else still reaches every phone.</summary>
public sealed class PanelEventDevicesTests
{
    private static PanelEvent Event(string kind, object data) => new(1, kind, JsonSerializer.SerializeToElement(data), 0);

    [Fact]
    public void APageSwitchWithoutDevicesReachesEveryPhone()
    {
        var e = Event("goto", new { page = "home", countdown = 0 });
        Assert.True(e.Reaches("abc123"));
        Assert.True(e.Reaches(""));
        Assert.True(e.Reaches(null));
    }

    [Fact]
    public void APageSwitchWithDevicesReachesOnlyThosePhones()
    {
        var e = Event("goto", new { page = "home", countdown = 0, devices = new[] { "abc123", "def456" } });
        Assert.True(e.Reaches("abc123"));
        Assert.True(e.Reaches("def456"));
        Assert.False(e.Reaches("ghi789"));
        Assert.False(e.Reaches("")); // a client that does not say which phone it is
        Assert.False(e.Reaches(null));
    }

    [Fact]
    public void OtherEventsIgnoreADevicesField()
    {
        // a webhook notification is free-form JSON: a "devices" key in it is the caller's data, not a target list
        var e = Event("notify", new { text = "hi", devices = new[] { "abc123" } });
        Assert.True(e.Reaches("ghi789"));
        Assert.True(new PanelEvent(1, "refresh", null, 0).Reaches("ghi789"));
    }

    [Fact]
    public void DeviceIdsKeepOnlyWellFormedIdsOnce()
    {
        Assert.Equal(["abc123", "DEF456"], PanelEvent.DeviceIds(["abc123", "", null, "a b", "x/y", "DEF456", "abc123", new string('a', 33)]));
        Assert.Null(PanelEvent.DeviceIds([]));
        Assert.Null(PanelEvent.DeviceIds(["../etc", ""]));
    }

    [Fact]
    public void TheStoreKeepsTheDevicesOfAPageSwitch()
    {
        var dir = Directory.CreateTempSubdirectory("phonebox-goto-devices-");
        var store = new PushStore(Microsoft.Extensions.Logging.Abstractions.NullLogger<PushStore>.Instance, Path.Combine(dir.FullName, "data.json"));
        try
        {
            store.Emit("goto", JsonSerializer.SerializeToElement(new { page = "home", countdown = 0, devices = new[] { "abc123" } }));
            store.Emit("goto", JsonSerializer.SerializeToElement(new { page = "work", countdown = 0 }));
            var seen = store.Since(0).Where(e => e.Kind == "goto" && e.Reaches("def456")).Select(e => e.Data!.Value.GetProperty("page").GetString());
            Assert.Equal(["work"], seen);
        }
        finally
        {
            store.Dispose();
            dir.Delete(recursive: true);
        }
    }
}
