using System.Net.NetworkInformation;
using PhoneBox.Agent;
using Xunit;

/// <summary>#190 / #169: the network meters count the adapters the user picked, or else the automatic choice.</summary>
public class NetworkAdapterTests
{
    [Fact]
    public void AutomaticCountsEthernetAndWifiButNotVirtualOrVpn()
    {
        Assert.True(SystemMonitor.Counted("Ethernet", "Realtek Gaming USB 2.5GbE Family Controller", NetworkInterfaceType.Ethernet, []));
        Assert.True(SystemMonitor.Counted("Wi-Fi", "Intel(R) Wi-Fi 6 AX201 160MHz", NetworkInterfaceType.Wireless80211, []));
        Assert.False(SystemMonitor.Counted("vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, []));
        Assert.False(SystemMonitor.Counted("Bluetooth Network Connection", "Bluetooth Device (Personal Area Network)", NetworkInterfaceType.Ethernet, []));
        Assert.False(SystemMonitor.Counted("WireGuard", "WireGuard Tunnel", NetworkInterfaceType.Unknown, [])); // not Ethernet / Wi-Fi
    }

    [Fact]
    public void ChosenAdaptersReplaceTheAutomaticChoice()
    {
        string[] chosen = ["ethernet"]; // names match without case
        Assert.True(SystemMonitor.Counted("Ethernet", "Realtek Gaming USB 2.5GbE Family Controller", NetworkInterfaceType.Ethernet, chosen));
        Assert.False(SystemMonitor.Counted("Wi-Fi", "Intel(R) Wi-Fi 6 AX201 160MHz", NetworkInterfaceType.Wireless80211, chosen));
        // a pick may be anything the user wants counted, a VPN tunnel too
        Assert.True(SystemMonitor.Counted("WireGuard", "WireGuard Tunnel", NetworkInterfaceType.Unknown, ["WireGuard"]));
    }

    // #968: the rows .NET 9+ lists on Windows next to the adapter itself
    private static readonly SystemMonitor.IfFlags Nic = new(Hardware: true, Filter: false, Connector: true);
    private static readonly SystemMonitor.IfFlags FilterRow = new(Hardware: false, Filter: true, Connector: false);
    private static readonly SystemMonitor.IfFlags WanMiniport = new(Hardware: false, Filter: false, Connector: false);

    [Fact]
    public void FilterModulesAndWanMiniportsAreNotCountedNextToTheirAdapter()
    {
        Assert.True(SystemMonitor.Counted("Ethernet", "Realtek PCIe GbE Family Controller", NetworkInterfaceType.Ethernet, [], Nic));
        foreach (var layer in new[] { "WFP Native MAC Layer LightWeight Filter", "QoS Packet Scheduler", "WFP 802.3 MAC Layer LightWeight Filter", "Npcap Packet Driver (NPCAP)" })
            Assert.False(SystemMonitor.Counted($"Ethernet-{layer}-0000", $"Realtek PCIe GbE Family Controller-{layer}-0000", NetworkInterfaceType.Ethernet, [], FilterRow));
        Assert.False(SystemMonitor.Counted("Local Area Connection* 6", "WAN Miniport (IP)", NetworkInterfaceType.Ethernet, [], WanMiniport));
        // a filter row picked by name still counts nothing; a WAN Miniport picked by name is the user's choice
        Assert.False(SystemMonitor.Counted("Ethernet-QoS Packet Scheduler-0000", "x", NetworkInterfaceType.Ethernet, ["Ethernet-QoS Packet Scheduler-0000"], FilterRow));
        Assert.True(SystemMonitor.Counted("Local Area Connection* 6", "WAN Miniport (IP)", NetworkInterfaceType.Ethernet, ["Local Area Connection* 6"], WanMiniport));
        // a Wi-Fi adapter whose radio is off still has hardware; no flags (Linux, macOS) keeps the old rules
        Assert.True(SystemMonitor.Counted("Wi-Fi", "Intel(R) Wi-Fi 6 AX201 160MHz", NetworkInterfaceType.Wireless80211, [], new(Hardware: true, Filter: false, Connector: false)));
        Assert.True(SystemMonitor.Counted("eth0", "eth0", NetworkInterfaceType.Ethernet, [], null));
    }

    [Fact]
    public void OneAdapterWithItsFilterRowsIsCountedOnce()
    {
        // the reporter's case: the adapter and its filter layers all carry the same counters
        var rows = new (string Id, SystemMonitor.IfFlags Flags)[] { ("nic", Nic), ("wfp", FilterRow), ("qos", FilterRow), ("wfp8023", FilterRow) };
        Dictionary<string, (long Rx, long Tx)> Read(long rx) => rows
            .Where(r => SystemMonitor.Counted(r.Id, r.Id, NetworkInterfaceType.Ethernet, [], r.Flags))
            .ToDictionary(r => r.Id, _ => (rx, 0L));
        var (down, _) = SystemMonitor.NetworkRates(Read(1_000_000), Read(25_418_549), 1);
        Assert.Equal(24_418_549, down);
    }

    [Fact]
    public void WindowsAnswersForItsOwnInterfacesAndNotForOthers()
    {
        Assert.Equal(1352, SystemMonitor.IfRow2Size);
        Assert.Equal(1152, SystemMonitor.IfRow2FlagsOffset);
        Assert.Null(SystemMonitor.FlagsOf("not a guid"));
        if (!OperatingSystem.IsWindows()) { Assert.Null(SystemMonitor.FlagsOf(Guid.NewGuid().ToString("B"))); return; }
        Assert.Null(SystemMonitor.FlagsOf(Guid.NewGuid().ToString("B")));   // no such interface
        // the loopback is never hardware and never a filter
        var lo = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Loopback);
        if (lo is not null && SystemMonitor.FlagsOf(lo.Id) is { } f) Assert.False(f.Hardware || f.Filter);
    }

    [Fact]
    public void TheSettingIsTidiedOnSave()
    {
        var path = Path.Combine(Path.GetTempPath(), $"phonebox-net-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{}");
            var store = new ConfigStore(path);
            Assert.Null(store.Save("""{ "ping": { "host": "1.1.1.1", "adapters": [" Ethernet ", "ethernet", "", "Wi-Fi"] } }"""));
            Assert.Equal(["Ethernet", "Wi-Fi"], store.Get().Ping.Adapters);
        }
        finally { File.Delete(path); }
    }
}
