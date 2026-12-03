using System.Text.Json;
using System.Text.Json.Nodes;

namespace PhoneBox.Agent;

/// <summary>
/// The keys and tokens in the settings that only the desktop settings page gets back. Every other caller of
/// GET /api/settings gets the settings without them, and a save that leaves them out keeps the stored ones.
/// <para>
/// This keeps secrets out of plain reads (scripts, add-ons, tools that fetch local addresses). It is not a login: a
/// program on this computer can send the page's headers itself, and can save settings. The local port has no password
/// (SECURITY.md). The MQTT password and the Slack token are write-only for the page too and are handled on their own.
/// </para>
/// </summary>
internal static class SettingsSecrets
{
    private static readonly (string Section, string Field)[] Fields =
    [
        ("lan", "token"), ("lan", "webhookToken"),
        ("homeAssistant", "token"),
        ("obs", "password"),
        ("discord", "clientSecret"),
        ("steam", "apiKey"),
        ("controls", "spotifyToken"), ("controls", "spotifyRefreshToken"), ("controls", "plexToken"),
        ("photos", "immichKey"),
    ];

    /// <summary>A same-origin fetch by the settings page, as browsers mark it. The phone's proxy and scripts send no such headers.</summary>
    internal static bool IsSettingsPage(bool localPort, IHeaderDictionary headers) =>
        localPort && headers["Sec-Fetch-Site"] == "same-origin" && headers["Sec-Fetch-Mode"] == "cors" && headers["Sec-Fetch-Dest"] == "empty";

    internal static void Redact(JsonObject settings)
    {
        foreach (var (section, field) in Fields)
            if (settings[section] is JsonObject o) o.Remove(field);
    }

    /// <summary>
    /// Puts back the stored secrets that <paramref name="proposed"/> (read from <paramref name="body"/>) leaves out; "" clears
    /// one. A secret that is sent to an address the user enters is kept only for that address, so a save that changes the
    /// address without knowing the secret cannot have it sent somewhere else.
    /// </summary>
    internal static bool Keep(AgentConfig? proposed, AgentConfig stored, string body)
    {
        if (proposed is null) return false;
        var kept = false;
        string? Or(string? value, string? old, bool allowed = true)
        {
            if (value is not null || string.IsNullOrEmpty(old) || !allowed) return value;
            kept = true;
            return old;
        }

        proposed.Lan ??= new();
        proposed.Lan.Token = Or(proposed.Lan.Token, stored.Lan.Token);
        proposed.Lan.WebhookToken = Or(proposed.Lan.WebhookToken, stored.Lan.WebhookToken);
        if (proposed.HomeAssistant is { } ha && stored.HomeAssistant is { } oldHa)
            ha.Token = Or(ha.Token, oldHa.Token, SameAddress(ha.Url, oldHa.Url));
        if (proposed.Obs is { } obs && stored.Obs is { } oldObs)
            obs.Password = Or(obs.Password, oldObs.Password, SameAddress(ObsAddress(obs.Url), ObsAddress(oldObs.Url)));
        if (proposed.Discord is { } discord && stored.Discord is { } oldDiscord)
            discord.ClientSecret = Or(discord.ClientSecret, oldDiscord.ClientSecret);
        if (proposed.Steam is { } steam && stored.Steam is { } oldSteam)
            steam.ApiKey = Or(steam.ApiKey, oldSteam.ApiKey);
        if (proposed.Controls is { } controls && stored.Controls is { } oldControls)
        {
            controls.SpotifyToken = Or(controls.SpotifyToken, oldControls.SpotifyToken);
            controls.SpotifyRefreshToken = Or(controls.SpotifyRefreshToken, oldControls.SpotifyRefreshToken);
            controls.PlexToken = Or(controls.PlexToken, oldControls.PlexToken, SameAddress(controls.PlexUrl, oldControls.PlexUrl));
        }
        // the Immich key is never null once read, so whether the body had one decides
        if (proposed.Photos is { } photos && stored.Photos is { } oldPhotos)
            photos.ImmichKey = Or(HasValue(body, "photos", "immichKey") ? photos.ImmichKey ?? "" : null, oldPhotos.ImmichKey,
                SameAddress(photos.ImmichUrl, oldPhotos.ImmichUrl)) ?? "";
        return kept;
    }

    /// <summary>OBS's address as it will be used: an empty one is the default the settings put back.</summary>
    private static string ObsAddress(string? url) => string.IsNullOrWhiteSpace(url) ? ObsConfig.DefaultUrl : url;

    /// <summary>
    /// Whether two addresses are the same destination: the scheme and the host in any letter case (DNS ignores it), the
    /// port, and the user part, path and query exactly, since a server can tell those apart. Spaces around it and a
    /// trailing / at the end of the path don't count; one in the query does.
    /// </summary>
    internal static bool SameAddress(string? a, string? b)
    {
        string x = (a ?? "").Trim(), y = (b ?? "").Trim();
        if (!Uri.TryCreate(x, UriKind.Absolute, out var ux) || !Uri.TryCreate(y, UriKind.Absolute, out var uy))
            return string.Equals(x.TrimEnd('/'), y.TrimEnd('/'), StringComparison.Ordinal);
        return string.Equals(ux.Scheme, uy.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(ux.IdnHost, uy.IdnHost, StringComparison.OrdinalIgnoreCase)
            && ux.Port == uy.Port
            && string.Equals(ux.UserInfo, uy.UserInfo, StringComparison.Ordinal)
            && string.Equals(ux.AbsolutePath.TrimEnd('/'), uy.AbsolutePath.TrimEnd('/'), StringComparison.Ordinal)
            && string.Equals(ux.Query, uy.Query, StringComparison.Ordinal);
    }

    /// <summary>Whether the JSON gives section.field a value other than null, with names in any letter case, as the settings are read.</summary>
    private static bool HasValue(string body, string section, string field)
    {
        try
        {
            using var doc = JsonDocument.Parse(body, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            var has = false;
            foreach (var s in doc.RootElement.EnumerateObject())
            {
                if (!s.Name.Equals(section, StringComparison.OrdinalIgnoreCase)) continue;
                has = false; // a repeated member is read last-wins
                if (s.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var f in s.Value.EnumerateObject())
                    if (f.Name.Equals(field, StringComparison.OrdinalIgnoreCase)) has = f.Value.ValueKind != JsonValueKind.Null;
            }
            return has;
        }
        catch (JsonException) { return false; }
    }
}
