using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PhoneBox.Agent;

/// <summary>
/// One Klipper printer on the local network, read through its Moonraker API (a Snapmaker U1, a Voron, a Creality K1 with
/// Moonraker…). The agent only asks for the printer's state; it never sends G-code, so it cannot start, stop or change a
/// print. The address and the optional API key stay on this computer: the phone gets the name only.
/// </summary>
public sealed class KlipperPrinter
{
    /// <summary>The name on the phone, and what a Klipper printer widget's "Printer" option matches.</summary>
    public string? Name { get; set; }
    /// <summary>The printer's IP address or host name on the local network.</summary>
    public string? Host { get; set; }
    /// <summary>Moonraker's port: 7125 by default (a Snapmaker U1 answers on 80 as well).</summary>
    public int Port { get; set; } = KlipperConfig.DefaultPort;
    /// <summary>Moonraker's API key, only when its [authorization] section asks for one. Write-only: Settings gets "apiKeySet".</summary>
    public string? ApiKey { get; set; }
}

/// <summary>Klipper printers (Settings › General › Klipper printers). Off by default.</summary>
public sealed class KlipperConfig
{
    /// <summary>A handful is plenty for a desk; every printer is polled on its own.</summary>
    public const int MaxPrinters = 4;
    public const int DefaultPort = 7125;
    /// <summary>The longest printer name kept.</summary>
    internal const int MaxName = 40;

    /// <summary>Only <c>true</c> turns it on; any other value a hand edit leaves turns it off.</summary>
    [JsonConverter(typeof(OptInBoolJsonConverter))]
    public bool Enabled { get; set; }
    public List<KlipperPrinter> Printers { get; set; } = [];

    [JsonIgnore] public bool Configured => Enabled && Printers.Count > 0;

    internal static KlipperConfig Normalized(KlipperConfig? c)
    {
        c ??= new();
        var list = new List<KlipperPrinter>();
        foreach (var p in c.Printers ?? [])
        {
            if (list.Count >= MaxPrinters) break;
            if (p is not null && Normalized(p) is { } n) list.Add(n);
        }
        // two printers with one name could not be told apart by a widget: the later one gets a number, within the
        // name's length, so the numbered name stays as it is on the next save (a widget may have saved it). A number is
        // never one another printer already has as its own name, or that printer would be renamed in turn
        var reserved = new HashSet<string>(list.Select(n => n.Name ?? "Printer"), StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in list)
        {
            var stem = n.Name ?? "Printer";
            var name = stem;
            if (!names.Add(name))
                for (var i = 2; ; i++)
                {
                    var suffix = $" {i}";
                    name = stem[..Math.Min(stem.Length, MaxName - suffix.Length)].TrimEnd() + suffix;
                    if (!reserved.Contains(name) && names.Add(name)) break;
                }
            n.Name = name;
        }
        c.Printers = list;
        return c;
    }

    /// <summary>
    /// An address a printer can have: loopback, the private IPv4 ranges (10/8, 172.16/12, 192.168/16), link-local
    /// (169.254/16, fe80::/10) or an IPv6 unique local address (fc00::/7). Everything else is refused, including what is
    /// neither public nor local, such as NAT64 (64:ff9b::/96, which reaches internet addresses) or carrier-grade NAT.
    /// </summary>
    internal static bool IsLocal(System.Net.IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (System.Net.IPAddress.IsLoopback(ip)) return true;
        var b = ip.GetAddressBytes();
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC;
        return false;
    }

    /// <summary>True for a typed IP address that is not on the local network (a name is checked when it connects).</summary>
    internal static bool IsPublicLiteral(string? host) =>
        MqttConfig.CleanHost(host) is { } h && System.Net.IPAddress.TryParse(h, out var ip) && !IsLocal(ip);

    /// <summary>A usable printer (an address on the local network), cleaned; null when it is not one.</summary>
    internal static KlipperPrinter? Normalized(KlipperPrinter p)
    {
        var host = MqttConfig.CleanHost(p.Host);
        // the printer is on the local network: any other address is never one (a name is checked when it connects)
        if (host is null || (System.Net.IPAddress.TryParse(host, out var ip) && !IsLocal(ip))) return null;
        var key = p.ApiKey?.Trim();
        return new KlipperPrinter
        {
            Name = Clean(p.Name, MaxName),
            Host = host,
            Port = p.Port is > 0 and <= 65535 ? p.Port : DefaultPort,
            ApiKey = string.IsNullOrEmpty(key) || key.Any(char.IsControl) ? null : key.Length > 128 ? key[..128] : key,
        };
    }

    private static string? Clean(string? text, int max)
    {
        var t = new string((text ?? "").Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return t.Length == 0 ? null : t.Length > max ? t[..max].TrimEnd() : t; // a cut can end on a space
    }

    /// <summary>The settings page's copy: each printer's "apiKeySet" instead of its key, as for the MQTT password.</summary>
    internal static void Redact(JsonObject config)
    {
        if (config["klipper"]?["printers"] is not JsonArray printers) return;
        foreach (var node in printers)
        {
            if (node is not JsonObject p) continue;
            p["apiKeySet"] = p["apiKey"] is JsonValue v && v.TryGetValue<string>(out var key) && key.Length > 0;
            p.Remove("apiKey");
        }
    }

    /// <summary>
    /// A save that leaves a printer's key out (the page never had it) keeps the stored one; "" clears it. The key stays only
    /// with the printer it was saved for (the same address and port), so it never follows a changed address.
    /// </summary>
    internal static bool KeepApiKeys(AgentConfig? proposed, KlipperConfig stored)
    {
        if (proposed?.Klipper?.Printers is not { } printers) return false;
        var kept = false;
        foreach (var p in printers)
            if (p is { ApiKey: null } && Stored(p, stored)?.ApiKey is { } key) { p.ApiKey = key; kept = true; }
        return kept;
    }

    /// <summary>The settings to test: the key typed on the page, or the stored one for the same printer at the same address.</summary>
    internal static KlipperPrinter? ForTest(KlipperPrinter sent, KlipperConfig stored)
    {
        var typed = sent.ApiKey is not null; // "" is a key removed on the page, not one left out
        var test = Normalized(sent);
        if (test is null || typed) return test;
        test.ApiKey = Stored(test, stored)?.ApiKey;
        return test;
    }

    private static KlipperPrinter? Stored(KlipperPrinter p, KlipperConfig stored)
    {
        var host = MqttConfig.CleanHost(p.Host);
        var port = p.Port is > 0 and <= 65535 ? p.Port : DefaultPort;
        bool Same(KlipperPrinter s) => s.Port == port && string.Equals(s.Host, host, StringComparison.OrdinalIgnoreCase);
        // names are unique, so two rows at one address are told apart by theirs; the address must still match
        return stored.Printers.FirstOrDefault(s => Same(s) && string.Equals(s.Name, p.Name, StringComparison.OrdinalIgnoreCase))
            ?? stored.Printers.FirstOrDefault(Same);
    }
}
