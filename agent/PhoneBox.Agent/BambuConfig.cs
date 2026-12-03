using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PhoneBox.Agent;

/// <summary>
/// One Bambu Lab printer on the local network. The agent connects to the printer's own MQTT server (port 8883, TLS,
/// user "bblp", the LAN access code as the password) and reads its reports; it publishes nothing but the request for a
/// full report. The access code, the address and the serial number stay on this computer: the phone gets the name only.
/// </summary>
public sealed class BambuPrinter
{
    /// <summary>The name on the phone, and what a Bambu printer widget's "Printer" option matches.</summary>
    public string? Name { get; set; }
    /// <summary>The printer's IP address or host name on the local network.</summary>
    public string? Host { get; set; }
    /// <summary>The printer's serial number: its MQTT topics are device/&lt;serial&gt;/report and /request.</summary>
    public string? Serial { get; set; }
    /// <summary>The LAN access code from the printer's screen. Write-only: Settings gets "accessCodeSet" instead.</summary>
    public string? AccessCode { get; set; }
    /// <summary>
    /// The SHA-256 fingerprint of the printer's certificate. Each printer has its own certificate, made for its serial
    /// number rather than its address, so it is pinned: Settings › Test reads it from the printer once and fills it in.
    /// The agent never connects without one.
    /// </summary>
    public string? Fingerprint { get; set; }
}

/// <summary>Bambu Lab printers (Settings › General › Bambu Lab printers). Off by default.</summary>
public sealed class BambuConfig
{
    /// <summary>A handful is plenty for a desk; every printer is its own connection.</summary>
    public const int MaxPrinters = 4;

    public bool Enabled { get; set; }
    public List<BambuPrinter> Printers { get; set; } = [];

    [JsonIgnore] public bool Configured => Enabled && Printers.Count > 0;

    internal static BambuConfig Normalized(BambuConfig? c)
    {
        c ??= new();
        var serials = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<BambuPrinter>();
        foreach (var p in c.Printers ?? [])
        {
            if (list.Count >= MaxPrinters) break;
            if (p is null || Normalized(p) is not { } n || !serials.Add(n.Serial!)) continue;
            // two printers with one name could not be told apart by a widget: the later one gets a number. A printer with no
            // name is "Printer", never its serial number, which the phone must not see
            var name = n.Name ?? "Printer";
            for (var i = 2; !names.Add(name); i++) name = $"{n.Name ?? "Printer"} {i}";
            n.Name = name;
            list.Add(n);
        }
        c.Printers = list;
        return c;
    }

    /// <summary>A usable printer (an address and a serial number), cleaned; null when it is not one.</summary>
    internal static BambuPrinter? Normalized(BambuPrinter p)
    {
        var host = MqttConfig.CleanHost(p.Host);
        var serial = CleanSerial(p.Serial);
        // the printer is on the local network: an address on the internet is never one (a name is checked when it connects)
        if (host is null || serial is null || (System.Net.IPAddress.TryParse(host, out var ip) && WidgetFeedProxy.IsPublicAddress(ip))) return null;
        // not trimmed inside: the code is what the printer shows, but a pasted one may carry spaces around it
        var code = p.AccessCode?.Trim();
        return new BambuPrinter
        {
            Name = Clean(p.Name, 40), // null: named "Printer" (with a number) by the list, never after its serial
            Host = host,
            Serial = serial,
            AccessCode = string.IsNullOrEmpty(code) ? null : code.Length > 64 ? code[..64] : code,
            Fingerprint = MqttConfig.CleanFingerprint(p.Fingerprint),
        };
    }

    /// <summary>Letters and digits only: the serial goes into a topic, so no '/', '+', '#' or anything else may ride along.</summary>
    internal static string? CleanSerial(string? text)
    {
        var s = (text ?? "").Trim().ToUpperInvariant();
        return s.Length is >= 4 and <= 32 && s.All(char.IsAsciiLetterOrDigit) ? s : null;
    }

    private static string? Clean(string? text, int max)
    {
        var t = new string((text ?? "").Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return t.Length == 0 ? null : t.Length > max ? t[..max] : t;
    }

    /// <summary>The settings page's copy: each printer's "accessCodeSet" instead of its code, as for the MQTT password.</summary>
    internal static void Redact(JsonObject config)
    {
        if (config["bambu"]?["printers"] is not JsonArray printers) return;
        foreach (var node in printers)
        {
            if (node is not JsonObject p) continue;
            p["accessCodeSet"] = p["accessCode"] is JsonValue v && v.TryGetValue<string>(out var code) && code.Length > 0;
            p.Remove("accessCode");
        }
    }

    /// <summary>
    /// A save that leaves a printer's code out (the page never had it) keeps the stored one; "" clears it. The code stays
    /// only with the printer it was saved for (the same address and serial number), so it never follows a changed address.
    /// </summary>
    internal static bool KeepAccessCodes(AgentConfig? proposed, BambuConfig stored)
    {
        if (proposed?.Bambu?.Printers is not { } printers) return false;
        var kept = false;
        foreach (var p in printers)
            if (p is { AccessCode: null } && StoredCode(p, stored) is { } code) { p.AccessCode = code; kept = true; }
        return kept;
    }

    /// <summary>The settings to test: the code typed on the page, or the stored one for the same printer at the same address.</summary>
    internal static BambuPrinter? ForTest(BambuPrinter sent, BambuConfig stored)
    {
        var typed = sent.AccessCode is not null; // "" is a code removed on the page, not one left out
        var test = Normalized(sent);
        if (test is null || typed) return test;
        // the stored code goes only where the stored pin goes: it is reused only for a saved printer that has a pin, and the
        // test then checks that pin, so a saved code is never sent to a certificate trusted on first use. A saved printer
        // without a pin needs its code typed again for its first Test
        var saved = Stored(test, stored);
        if (saved is { AccessCode: { } code, Fingerprint: { } pin }) { test.AccessCode = code; test.Fingerprint = pin; }
        else test.AccessCode = null;
        return test;
    }

    private static string? StoredCode(BambuPrinter p, BambuConfig stored) => Stored(p, stored)?.AccessCode;

    private static BambuPrinter? Stored(BambuPrinter p, BambuConfig stored)
    {
        var host = MqttConfig.CleanHost(p.Host);
        var serial = CleanSerial(p.Serial);
        return stored.Printers.FirstOrDefault(s => s.Serial == serial && string.Equals(s.Host, host, StringComparison.OrdinalIgnoreCase));
    }
}
