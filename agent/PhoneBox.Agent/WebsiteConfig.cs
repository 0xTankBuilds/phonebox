using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>
/// One website checked with a plain HTTP GET (Settings › General › Website status). The address stays on this computer:
/// it can carry a token, so it is kept out of <see cref="AgentConfig.ToPublic"/> and the log. The phone gets the id, the
/// name and the result of the last check, and asks for nothing else.
/// </summary>
public sealed class WebsiteSite
{
    /// <summary>
    /// What a widget and a rule match on: the name in lower case with dashes, with a number when two names make the same
    /// one. Kept while it still fits the name, so removing or adding another site never moves it; a rename makes a new one.
    /// </summary>
    public string? Id { get; set; }
    /// <summary>The name on the phone.</summary>
    public string? Name { get; set; }
    /// <summary>An http or https address. Never sent to the phone, never logged.</summary>
    public string? Url { get; set; }
    /// <summary>The status code that means "up"; null for any 2xx or 3xx.</summary>
    public int? ExpectStatus { get; set; }
    /// <summary>A word the page must contain to be "up" (read from at most <see cref="WebsiteConfig.MaxBodyBytes"/>); null for none.</summary>
    public string? Contains { get; set; }
    /// <summary>
    /// The SHA-256 fingerprint of the certificate a self-signed site presents (64 hex digits). Set, it is the only
    /// certificate accepted for this site; there is no switch to skip the check.
    /// </summary>
    public string? Fingerprint { get; set; }
}

/// <summary>Website status (Settings › General). Off by default; checked only while a widget or an enabled rule uses a site.</summary>
public sealed partial class WebsiteConfig
{
    /// <summary>A handful is enough for a desk panel; each one is checked on its own.</summary>
    public const int MaxSites = 8;
    public const int DefaultEverySec = 60, MinEverySec = 30, MaxEverySec = 3600;
    internal const int MaxName = 40, MaxUrl = 2048, MaxWord = 100;
    /// <summary>How much of a page is read when looking for its word; the rest is never read.</summary>
    internal const int MaxBodyBytes = 64 * 1024;

    /// <summary>Only <c>true</c> turns it on; any other value a hand edit leaves turns it off.</summary>
    [JsonConverter(typeof(OptInBoolJsonConverter))]
    public bool Enabled { get; set; }
    /// <summary>Seconds between two checks of a site, 60 by default and never less than 30.</summary>
    public int EverySec { get; set; } = DefaultEverySec;
    public List<WebsiteSite> Sites { get; set; } = [];

    [JsonIgnore] public bool Configured => Enabled && Sites.Count > 0;

    /// <summary>An error in a populated site that would otherwise be dropped or silently weakened on save; null when the sites are usable. Blank draft rows are left for normalization to discard.</summary>
    internal static string? Invalid(WebsiteConfig? c)
    {
        foreach (var s in c?.Sites ?? [])
        {
            if (s is null || Blank(s)) continue;
            // the page sends an empty name when the user has not typed one; a real site without a name is still usable
            if (CleanUrl(s.Url) is null) return "A site has no http or https address";
            if (!string.IsNullOrWhiteSpace(s.Fingerprint) && MqttConfig.CleanFingerprint(s.Fingerprint) is null)
                return "A site's pinned certificate is not a SHA-256 fingerprint";
        }
        return null;
    }

    private static bool Blank(WebsiteSite s) => string.IsNullOrWhiteSpace(s.Name)
        && string.IsNullOrWhiteSpace(s.Url) && s.ExpectStatus is null
        && string.IsNullOrWhiteSpace(s.Contains) && string.IsNullOrWhiteSpace(s.Fingerprint);

    internal static WebsiteConfig Normalized(WebsiteConfig? c)
    {
        c ??= new();
        c.EverySec = c.EverySec <= 0 ? DefaultEverySec : Math.Clamp(c.EverySec, MinEverySec, MaxEverySec);
        var list = new List<WebsiteSite>();
        foreach (var s in c.Sites ?? [])
        {
            if (list.Count >= MaxSites) break;
            if (s is not null && Normalized(s) is { } n) list.Add(n);
        }
        // two sites with one name could not be told apart on the phone: the later one gets a number, never one another site
        // already has as its own name (as for the printers)
        var reserved = new HashSet<string>(list.Select(n => n.Name!), StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in list)
        {
            var stem = n.Name!;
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
        // the id comes from the name, so a widget or a rule that names the site finds it. A saved id that still fits the
        // name is kept first, so a site that is removed or added never moves another site's id (a rule may name it)
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var n in list)
            if (n.Id is not { } saved || !FitsName(saved, IdStem(n.Name!)) || !ids.Add(saved)) n.Id = null;
        foreach (var n in list.Where(n => n.Id is null))
        {
            var stem = IdStem(n.Name!);
            var id = stem;
            for (var i = 2; !ids.Add(id); i++) id = $"{stem}-{i}";
            n.Id = id;
        }
        c.Sites = list;
        return c;
    }

    /// <summary>A usable site (an http or https address), cleaned; null when it is not one.</summary>
    internal static WebsiteSite? Normalized(WebsiteSite s)
    {
        if (CleanUrl(s.Url) is not { } url) return null;
        return new WebsiteSite
        {
            Id = s.Id,
            Name = Clean(s.Name, MaxName) ?? "Website", // never derive the phone-visible name from an address that can carry a token
            Url = url,
            ExpectStatus = s.ExpectStatus is >= 100 and <= 599 ? s.ExpectStatus : null,
            Contains = Clean(s.Contains, MaxWord),
            Fingerprint = MqttConfig.CleanFingerprint(s.Fingerprint),
        };
    }

    /// <summary>
    /// An absolute http or https address with a host, as typed (its query can carry a token); null for anything else,
    /// including a user name or password in the address, which a GET would not send anyway.
    /// </summary>
    internal static string? CleanUrl(string? text)
    {
        var t = text?.Trim() ?? "";
        if (t.Length is 0 or > MaxUrl || t.Any(char.IsControl)) return null;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        if (string.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length > 0) return null;
        return t;
    }

    private static string? Clean(string? text, int max)
    {
        var t = new string((text ?? "").Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return t.Length == 0 ? null : t.Length > max ? t[..max].TrimEnd() : t;
    }

    internal static string Slug(string s) => NonSlug().Replace(s.ToLowerInvariant(), "-").Trim('-');

    private static string IdStem(string name) => Slug(name) is { Length: > 0 } slug ? slug : "site";

    /// <summary>Whether <paramref name="id"/> is <paramref name="stem"/> or <paramref name="stem"/> with a number of 2 or more.</summary>
    private static bool FitsName(string id, string stem) =>
        id == stem || (id.StartsWith(stem + "-", StringComparison.Ordinal) && int.TryParse(id.AsSpan(stem.Length + 1), System.Globalization.NumberStyles.None, null, out var i)
            && i >= 2 && id.Length == stem.Length + 1 + i.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();
}
