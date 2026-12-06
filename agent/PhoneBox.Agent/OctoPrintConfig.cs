using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PhoneBox.Agent;

/// <summary>
/// One printer run by OctoPrint on the local network (OctoPi on a Raspberry Pi, or OctoPrint installed by hand), read through
/// its REST API. The agent only asks for the job and the temperatures; it never sends G-code or a command, so it cannot
/// start, stop or change a print. The address and the API key stay on this computer: the phone gets the name only.
/// </summary>
public sealed class OctoPrintPrinter
{
    /// <summary>The name on the phone, and what an OctoPrint printer widget's "Printer" option matches.</summary>
    public string? Name { get; set; }
    /// <summary>The OctoPrint server's IP address or host name on the local network.</summary>
    public string? Host { get; set; }
    /// <summary>OctoPrint's port: 80 on OctoPi, 5000 for an OctoPrint installed by hand.</summary>
    public int Port { get; set; } = OctoPrintConfig.DefaultPort;
    /// <summary>An application key or the user's API key (OctoPrint › Settings › Application Keys). Write-only: Settings gets "apiKeySet".</summary>
    public string? ApiKey { get; set; }
}

/// <summary>OctoPrint printers (Settings › General › OctoPrint printers). Off by default.</summary>
public sealed class OctoPrintConfig
{
    /// <summary>A handful is plenty for a desk; every printer is polled on its own.</summary>
    public const int MaxPrinters = 4;
    public const int DefaultPort = 80;
    /// <summary>The longest printer name kept.</summary>
    internal const int MaxName = 40;

    /// <summary>Only <c>true</c> turns it on; any other value a hand edit leaves turns it off.</summary>
    [JsonConverter(typeof(OptInBoolJsonConverter))]
    public bool Enabled { get; set; }
    public List<OctoPrintPrinter> Printers { get; set; } = [];

    [JsonIgnore] public bool Configured => Enabled && Printers.Count > 0;

    internal static OctoPrintConfig Normalized(OctoPrintConfig? c)
    {
        c ??= new();
        var list = new List<OctoPrintPrinter>();
        foreach (var p in c.Printers ?? [])
        {
            if (list.Count >= MaxPrinters) break;
            if (p is not null && Normalized(p) is { } n) list.Add(n);
        }
        // two printers with one name could not be told apart by a widget: the later one gets a number, within the name's
        // length, never one another printer already has as its own name (as for the Klipper printers)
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

    /// <summary>A usable printer (an address on the local network), cleaned; null when it is not one.</summary>
    internal static OctoPrintPrinter? Normalized(OctoPrintPrinter p)
    {
        var host = MqttConfig.CleanHost(p.Host);
        // the server is on the local network: any other address is never one (a name is checked when it connects)
        if (host is null || (System.Net.IPAddress.TryParse(host, out var ip) && !KlipperConfig.IsLocal(ip))) return null;
        var key = p.ApiKey?.Trim();
        return new OctoPrintPrinter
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
        return t.Length == 0 ? null : t.Length > max ? t[..max].TrimEnd() : t;
    }

    /// <summary>The settings page's copy: each printer's "apiKeySet" instead of its key, as for the Klipper printers.</summary>
    internal static void Redact(JsonObject config)
    {
        if (config["octoPrint"]?["printers"] is not JsonArray printers) return;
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
    internal static bool KeepApiKeys(AgentConfig? proposed, OctoPrintConfig stored)
    {
        if (proposed?.OctoPrint?.Printers is not { } printers) return false;
        var kept = false;
        foreach (var p in printers)
            if (p is { ApiKey: null } && Stored(p, stored)?.ApiKey is { } key) { p.ApiKey = key; kept = true; }
        return kept;
    }

    /// <summary>The settings to test: the key typed on the page, or the stored one for the same printer at the same address.</summary>
    internal static OctoPrintPrinter? ForTest(OctoPrintPrinter sent, OctoPrintConfig stored)
    {
        var typed = sent.ApiKey is not null; // "" is a key removed on the page, not one left out
        var test = Normalized(sent);
        if (test is null || typed) return test;
        test.ApiKey = Stored(test, stored)?.ApiKey;
        return test;
    }

    private static OctoPrintPrinter? Stored(OctoPrintPrinter p, OctoPrintConfig stored)
    {
        var host = MqttConfig.CleanHost(p.Host);
        var port = p.Port is > 0 and <= 65535 ? p.Port : DefaultPort;
        bool Same(OctoPrintPrinter s) => s.Port == port && string.Equals(s.Host, host, StringComparison.OrdinalIgnoreCase);
        return stored.Printers.FirstOrDefault(s => Same(s) && string.Equals(s.Name, p.Name, StringComparison.OrdinalIgnoreCase))
            ?? stored.Printers.FirstOrDefault(Same);
    }
}
