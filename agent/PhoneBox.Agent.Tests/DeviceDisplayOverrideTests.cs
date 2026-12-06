using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

/// <summary>Per-device screen protection overrides (Settings › Phones): an OLED phone can dim and shift pixels while an
/// LCD tablet connected to the same agent stays at full brightness.</summary>
public sealed class DeviceDisplayOverrideTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("phonebox-device-oled-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private AgentConfig Load(string json)
    {
        var path = Path.Combine(_dir, $"config-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        return new ConfigStore(path).Get();
    }

    private static (int IdleDimMin, bool PixelShift, string Standby) PublicDisplay(AgentConfig c, string? device, bool standbyForPhone = false)
    {
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(c.ToPublic(device, standbyForPhone: standbyForPhone), ConfigStore.WriteOpts));
        var d = doc.RootElement.GetProperty("display");
        return (
            d.GetProperty("idleDimMin").GetInt32(),
            d.GetProperty("pixelShift").GetBoolean(),
            d.GetProperty("standby").GetString() ?? "off"
        );
    }

    [Fact]
    public void PerDeviceIdleDimAndPixelShiftOverrideGlobalSettingsWithoutMutatingThem()
    {
        var c = Load("""
            {
              "display": { "idleDimMin": 0, "pixelShift": false },
              "phones": [
                { "id": "oled-phone", "name": "OLED Phone", "idleDimMin": 2, "pixelShift": true },
                { "id": "lcd-tablet", "name": "LCD Tablet" }
              ]
            }
            """);

        Assert.Equal((2, true, "off"), PublicDisplay(c, "oled-phone"));
        Assert.Equal((0, false, "off"), PublicDisplay(c, "lcd-tablet"));
        Assert.Equal((0, false, "off"), PublicDisplay(c, "unknown"));
        Assert.Equal((0, false, "off"), PublicDisplay(c, null));

        // The shared global DisplayConfig must remain unchanged.
        Assert.Equal(0, c.Display.IdleDimMin);
        Assert.False(c.Display.PixelShift);
    }

    [Fact]
    public void ADeviceCanDisableIdleDimAndPixelShiftWhenGlobalProtectionIsOn()
    {
        var c = Load("""
            {
              "display": { "idleDimMin": 5, "pixelShift": true },
              "phones": [
                { "id": "oled-phone", "name": "OLED Phone" },
                { "id": "lcd-tablet", "name": "LCD Tablet", "idleDimMin": 0, "pixelShift": false }
              ]
            }
            """);

        Assert.Equal((5, true, "off"), PublicDisplay(c, "oled-phone"));
        Assert.Equal((0, false, "off"), PublicDisplay(c, "lcd-tablet"));
    }

    [Fact]
    public void PerDeviceIdleDimIsClampedAndNullOverridesStayOmitted()
    {
        var c = Load("""
            {
              "phones": [
                { "id": "low", "idleDimMin": -10 },
                { "id": "high", "idleDimMin": 99999 },
                { "id": "inherit" }
              ]
            }
            """);

        Assert.Equal(0, c.Phones.Single(p => p.Id == "low").IdleDimMin);
        Assert.Equal(1440, c.Phones.Single(p => p.Id == "high").IdleDimMin);
        Assert.Null(c.Phones.Single(p => p.Id == "inherit").IdleDimMin);
        Assert.Null(c.Phones.Single(p => p.Id == "inherit").PixelShift);

        using var saved = JsonDocument.Parse(JsonSerializer.Serialize(c.Phones.Single(p => p.Id == "inherit"), ConfigStore.WriteOpts));
        Assert.False(saved.RootElement.TryGetProperty("idleDimMin", out _));
        Assert.False(saved.RootElement.TryGetProperty("pixelShift", out _));
    }

    [Fact]
    public void PerDeviceOverridesCombineCleanlyWithStandbyFiltering()
    {
        var c = Load("""
            {
              "deviceSerial": "ABC123",
              "display": { "standby": "data", "idleDimMin": 0, "pixelShift": false },
              "phones": [
                { "id": "oled-phone", "idleDimMin": 3, "pixelShift": true }
              ]
            }
            """);

        // Unselected / Wi-Fi device gets standby cleared to "off" while keeping its own OLED overrides.
        Assert.Equal((3, true, "off"), PublicDisplay(c, "oled-phone", standbyForPhone: false));
        // Selected USB device keeps standby "data" AND its own OLED overrides.
        Assert.Equal((3, true, "data"), PublicDisplay(c, "oled-phone", standbyForPhone: true));
    }
}
