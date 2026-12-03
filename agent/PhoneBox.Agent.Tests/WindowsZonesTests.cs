using PhoneBox.Agent;
using Xunit;

/// <summary>
/// #1040: the agent runs without ICU (InvariantGlobalization), so Windows knows only Windows zone ids and macOS/Linux
/// only IANA ids. The tests run with ICU, where both resolve anyway, so a system's lookup is stood in for here.
/// </summary>
public class WindowsZonesTests
{
    private static readonly TimeZoneInfo Eastern = TimeZoneInfo.CreateCustomTimeZone("eastern", TimeSpan.FromHours(-5), "Eastern", "Eastern");
    private static readonly TimeZoneInfo Paris = TimeZoneInfo.CreateCustomTimeZone("paris", TimeSpan.FromHours(1), "Paris", "Paris");
    private static readonly TimeZoneInfo Kolkata = TimeZoneInfo.CreateCustomTimeZone("kolkata", new TimeSpan(5, 30, 0), "Kolkata", "Kolkata");

    // what a system without ICU can look up
    private static Func<string, TimeZoneInfo> Knows(Dictionary<string, TimeZoneInfo> zones) =>
        id => zones.TryGetValue(id, out var z) ? z : throw new TimeZoneNotFoundException(id);

    private static readonly Func<string, TimeZoneInfo> Unix = Knows(new() { ["America/New_York"] = Eastern, ["Europe/Paris"] = Paris, ["Asia/Kolkata"] = Kolkata });
    private static readonly Func<string, TimeZoneInfo> Windows = Knows(new() { ["Eastern Standard Time"] = Eastern, ["Romance Standard Time"] = Paris, ["India Standard Time"] = Kolkata });

    [Theory]
    [InlineData("Eastern Standard Time", "eastern")]   // Outlook / Exchange feeds
    [InlineData("Romance Standard Time", "paris")]
    [InlineData("india standard time", "kolkata")]     // its usual IANA id (Asia/Calcutta) is unknown here: the next one works
    [InlineData("America/New_York", "eastern")]        // known as it is
    public void MacAndLinuxFindAWindowsIdThroughItsIanaIds(string id, string zone) =>
        Assert.Equal(zone, WindowsZones.Find(id, Unix)?.Id);

    [Theory]
    [InlineData("America/New_York", "eastern")]        // Google and Apple feeds
    [InlineData("America/Detroit", "eastern")]         // not the usual id of its Windows zone
    [InlineData("Europe/Madrid", "paris")]
    [InlineData("Asia/Kolkata", "kolkata")]            // a newer name ICU lists beside Asia/Calcutta
    [InlineData("Eastern Standard Time", "eastern")]   // known as it is
    public void WindowsFindsAnIanaIdThroughItsWindowsId(string id, string zone) =>
        Assert.Equal(zone, WindowsZones.Find(id, Windows)?.Id);

    [Theory]
    [InlineData("Customized Time Zone")]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("")]
    public void AnIdNobodyKnowsIsNoZone(string id)
    {
        Assert.Null(WindowsZones.Find(id, Unix));
        Assert.Null(WindowsZones.Find(id, Windows));
    }

    [Fact]
    public void EveryWindowsZoneHasItsUsualIanaIdFirst()
    {
        Assert.Equal("America/New_York", WindowsZones.Alternatives("Eastern Standard Time").First());
        Assert.Equal("Europe/Paris", WindowsZones.Alternatives("Romance Standard Time").First());
        Assert.Equal(["Romance Standard Time"], WindowsZones.Alternatives("Europe/Madrid"));
        Assert.Empty(WindowsZones.Alternatives("Customized Time Zone"));
    }

    [Fact]
    public void AWindowsZoneTriesAnIanaIdWithItsOffsetsFirst()
    {
        // CLDR's older picks no longer keep the Windows zone's time: Almaty moved to UTC+5 in 2024, Chihuahua to UTC-6 in 2022
        Assert.Equal("Asia/Bishkek", WindowsZones.Alternatives("Central Asia Standard Time").First());
        Assert.Equal("America/Mazatlan", WindowsZones.Alternatives("Mountain Standard Time (Mexico)").First());
        // Windows' newer Canadian zones, which this ICU's CLDR doesn't list yet
        Assert.Equal("America/Winnipeg", WindowsZones.Alternatives("Manitoba Standard Time").First());
        Assert.Equal("America/Vancouver", WindowsZones.Alternatives("British Columbia Standard Time").First());
    }

    [Fact]
    public void AnIanaIdTriesTheWindowsZoneThatMatchesItThenItsCldrOne()
    {
        Assert.Equal(["British Columbia Standard Time", "Pacific Standard Time"], WindowsZones.Alternatives("America/Vancouver"));
        Assert.Equal(["Manitoba Standard Time", "Central Standard Time"], WindowsZones.Alternatives("America/Winnipeg"));
        Assert.Equal(["Cuba Standard Time"], WindowsZones.Alternatives("America/Havana")); // Cuba keeps UTC-4 into 2027
        Assert.Equal("Ekaterinburg Standard Time", WindowsZones.Alternatives("Asia/Almaty").First()); // UTC+5, no DST

        var pacific = TimeZoneInfo.CreateCustomTimeZone("pacific", TimeSpan.FromHours(-8), "Pacific", "Pacific");
        var columbia = TimeZoneInfo.CreateCustomTimeZone("columbia", TimeSpan.FromHours(-8), "BC", "BC");
        var newer = Knows(new() { ["British Columbia Standard Time"] = columbia, ["Pacific Standard Time"] = pacific });
        var older = Knows(new() { ["Pacific Standard Time"] = pacific }); // a Windows from before the new zone
        Assert.Equal("columbia", WindowsZones.Find("America/Vancouver", newer)?.Id);
        Assert.Equal("pacific", WindowsZones.Find("America/Vancouver", older)?.Id);
    }

    [Fact]
    public void TheTableCoversEveryWindowsZoneThatCldrMaps()
    {
        // the tests run with ICU, which knows the CLDR mapping; a zone newer than this ICU's CLDR has none to compare
        if (!OperatingSystem.IsWindows()) return;
        var missing = TimeZoneInfo.GetSystemTimeZones().Select(z => z.Id)
            .Where(id => TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out _) && !WindowsZones.Alternatives(id).Any()).ToList();
        Assert.True(missing.Count == 0, "not in the table: " + string.Join(", ", missing));
    }
}
