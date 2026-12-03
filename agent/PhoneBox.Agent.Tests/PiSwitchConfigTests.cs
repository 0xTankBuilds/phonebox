using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

/// <summary>The Pi and Gentle Shell approval switches are opt-in: only a JSON true turns them on, and a malformed
/// value leaves them off without losing the rest of the settings file.</summary>
public class PiSwitchConfigTests
{
    private static AgentConfig Load(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), $"phonebox-pi-switch-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        try { return new ConfigStore(path).Get(); }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("\"yes\"")]
    [InlineData("1")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("null")]
    public void AMalformedApprovalSwitchStaysOffAndTheRestOfTheFileStillLoads(string malformed)
    {
        var config = Load("""
            {"pi":{"sessions":true,"phoneApprovals":MALFORMED},
             "gentleShell":{"sessions":true,"phoneApprovals":MALFORMED}}
            """.Replace("MALFORMED", malformed));
        Assert.False(config.Pi.PhoneApprovals);
        Assert.False(config.GentleShell.PhoneApprovals);
        // the read did not fail as a whole: the switches next to them kept their own values
        Assert.True(config.Pi.Sessions);
        Assert.True(config.GentleShell.Sessions);
    }

    [Fact]
    public void AnExplicitTrueTurnsBothSwitchesOnAndSurvivesARoundTrip()
    {
        var config = Load("""{"pi":{"phoneApprovals":true},"gentleShell":{"phoneApprovals":true}}""");
        Assert.True(config.Pi.PhoneApprovals);
        Assert.True(config.GentleShell.PhoneApprovals);

        var written = JsonSerializer.Serialize(config, ConfigStore.WriteOpts);
        using var doc = JsonDocument.Parse(written);
        Assert.Equal(JsonValueKind.True, doc.RootElement.GetProperty("pi").GetProperty("phoneApprovals").ValueKind);
        Assert.Equal(JsonValueKind.True, doc.RootElement.GetProperty("gentleShell").GetProperty("phoneApprovals").ValueKind);

        var reloaded = Load(written);
        Assert.True(reloaded.Pi.PhoneApprovals);
        Assert.True(reloaded.GentleShell.PhoneApprovals);
    }
}
