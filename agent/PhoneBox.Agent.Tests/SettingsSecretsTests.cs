using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using PhoneBox.Agent;
using Xunit;

/// <summary>The keys and tokens that only the desktop settings page gets back, and that a save without them keeps.</summary>
public class SettingsSecretsTests
{
    private const string Full = """
        {
          "lan": { "enabled": true, "token": "secret-1", "webhookToken": "secret-2" },
          "homeAssistant": { "url": "http://ha.local:8123", "token": "secret-3" },
          "obs": { "url": "ws://127.0.0.1:4455", "password": "secret-4" },
          "discord": { "clientId": "1", "clientSecret": "secret-5" },
          "steam": { "apiKey": "secret-6" },
          "controls": { "spotifyToken": "secret-7", "spotifyRefreshToken": "secret-8", "plexUrl": "http://plex.local:32400", "plexToken": "secret-9" },
          "photos": { "immichUrl": "http://immich.local", "immichKey": "secret-10" }
        }
        """;

    private static AgentConfig Read(string json) => JsonSerializer.Deserialize<AgentConfig>(json, ConfigStore.ReadOpts)!;
    private static JsonObject Json(AgentConfig c) => JsonSerializer.SerializeToNode(c, ConfigStore.WriteOpts)!.AsObject();

    private static string Redacted()
    {
        var json = Json(Read(Full));
        SettingsSecrets.Redact(json);
        return json.ToJsonString(ConfigStore.WriteOpts);
    }

    [Fact]
    public void RedactLeavesNoSecretAndKeepsTheRest()
    {
        Assert.Contains("secret-10", Json(Read(Full)).ToJsonString());
        var redacted = Redacted();
        Assert.DoesNotContain("secret-", redacted);
        Assert.Contains("ha.local", redacted);
        Assert.Contains("plex.local", redacted);
    }

    [Fact]
    public void ARedactedCopySavedBackKeepsEverySecret()
    {
        var body = Redacted();
        var proposed = Read(body);
        Assert.True(SettingsSecrets.Keep(proposed, Read(Full), body));
        Assert.Equal(Json(Read(Full)).ToJsonString(), Json(proposed).ToJsonString());
    }

    [Fact]
    public void AnEmptySecretClearsIt()
    {
        var body = Full;
        for (var i = 10; i >= 1; i--) body = body.Replace($"\"secret-{i}\"", "\"\"");
        var proposed = Read(body);
        Assert.False(SettingsSecrets.Keep(proposed, Read(Full), body));
        Assert.DoesNotContain("secret-", Json(proposed).ToJsonString());
    }

    [Fact]
    public void ANewSecretReplacesTheStoredOne()
    {
        var body = Full.Replace("secret-", "other-");
        var proposed = Read(body);
        Assert.False(SettingsSecrets.Keep(proposed, Read(Full), body));
        Assert.DoesNotContain("secret-", Json(proposed).ToJsonString());
        Assert.Equal("other-10", proposed.Photos.ImmichKey);
    }

    // A save from a client that never had the secret (a script, an add-on) changes the address the secret is sent to: the
    // stored secret is dropped, not kept for the new address. Everything else in the body is the redacted copy, so the
    // other secrets show that only the one tied to the changed address goes.
    [Theory]
    [InlineData("http://ha.local:8123", "http://elsewhere.example:8123", "secret-3")]
    [InlineData("ws://127.0.0.1:4455", "ws://elsewhere.example:4455", "secret-4")]
    [InlineData("http://plex.local:32400", "http://elsewhere.example:32400", "secret-9")]
    [InlineData("http://immich.local", "http://elsewhere.example", "secret-10")]
    public void ChangingTheAddressWithoutTheSecretClearsIt(string from, string to, string dropped)
    {
        var body = Redacted();
        Assert.Contains(from, body);
        body = body.Replace(from, to);
        var proposed = Read(body);
        SettingsSecrets.Keep(proposed, Read(Full), body);
        var saved = Json(proposed).ToJsonString();
        Assert.Contains(to, saved);
        Assert.DoesNotContain($"\"{dropped}\"", saved);
        foreach (var other in new[] { "secret-1", "secret-2", "secret-3", "secret-4", "secret-5", "secret-6", "secret-7", "secret-8", "secret-9", "secret-10" }.Where(s => s != dropped))
            Assert.Contains($"\"{other}\"", saved);
    }

    [Fact]
    public void ChangingTheAddressAndSendingTheSecretKeepsTheNewOne()
    {
        var body = Redacted().Replace("http://ha.local:8123", "http://elsewhere.example:8123")
            .Replace("\"homeAssistant\": {", "\"homeAssistant\": { \"token\": \"typed-again\",");
        var proposed = Read(body);
        SettingsSecrets.Keep(proposed, Read(Full), body);
        Assert.Equal("typed-again", proposed.HomeAssistant.Token);
    }

    [Fact]
    public void ATrailingSlashAndLetterCaseAreTheSameAddress()
    {
        const string body = """{"HomeAssistant":{"url":"http://HA.local:8123/"},"Photos":{"immichUrl":"http://immich.local/","ImmichKey":null}}""";
        var proposed = Read(body);
        Assert.True(SettingsSecrets.Keep(proposed, Read(Full), body));
        Assert.Equal("secret-3", proposed.HomeAssistant.Token);
        Assert.Equal("secret-10", proposed.Photos.ImmichKey);
    }

    [Theory]
    [InlineData("", "secret-4")] // an empty address is the default one OBS is at already
    [InlineData("ws://other.local:4455", null)] // another address: the stored password stays behind
    public void AnEmptyObsAddressIsTheDefaultOne(string url, string? kept)
    {
        var body = $$"""{ "obs": { "url": "{{url}}" } }""";
        var proposed = Read(body);
        SettingsSecrets.Keep(proposed, Read(Full), body);
        Assert.Equal(kept, string.IsNullOrEmpty(proposed.Obs.Password) ? null : proposed.Obs.Password);
    }

    [Theory]
    [InlineData("http://ha.local:8123", "http://HA.LOCAL:8123/", true)]
    [InlineData(" HTTP://ha.local:8123 ", "http://ha.local:8123", true)]
    [InlineData("http://ha.local:8123/api", "http://ha.local:8123/API", false)]
    [InlineData("http://ha.local:8123/?a=1", "http://ha.local:8123/?A=1", false)]
    [InlineData("http://ha.local:8123", "http://ha.local:8124", false)]
    [InlineData("http://user@ha.local", "http://USER@ha.local", false)]
    [InlineData("not a url", "NOT A URL", false)]
    [InlineData("http://ha.local/?tenant=a", "http://ha.local/?tenant=a/", false)] // a / in the query is part of it
    [InlineData("http://ha.local/api/?x=1", "http://ha.local/api?x=1", true)] // a / at the end of the path is not
    public void OnlyTheSchemeAndHostIgnoreLetterCase(string a, string b, bool same) =>
        Assert.Equal(same, SettingsSecrets.SameAddress(a, b));


    [Theory]
    [InlineData("{}")]
    [InlineData("""{"lan":null,"steam":{"apiKey":null}}""")]
    public void MissingSectionsKeepTheWiFiKeysAndTheSteamKey(string body)
    {
        var proposed = Read(body);
        Assert.True(SettingsSecrets.Keep(proposed, Read(Full), body));
        Assert.Equal("secret-1", proposed.Lan.Token);
        Assert.Equal("secret-2", proposed.Lan.WebhookToken);
        Assert.Equal("secret-6", proposed.Steam.ApiKey);
    }

    // Why Program checks for a shared Wi-Fi and webhook key after Keep, not on the raw body: a redacted copy has no Wi-Fi key,
    // so a webhook key set to the stored Wi-Fi key looks fine until Keep puts the Wi-Fi key back.
    [Fact]
    public void TheSharedKeyCheckSeesTheKeysKeepPutsBack()
    {
        var body = Redacted().Replace("\"lan\": {", "\"lan\": { \"webhookToken\": \"secret-1\",");
        Assert.False(Program.LanKeysShared(body));
        var proposed = Read(body);
        Assert.True(SettingsSecrets.Keep(proposed, Read(Full), body));
        Assert.True(Program.LanKeysShared(System.Text.Json.JsonSerializer.Serialize(proposed, ConfigStore.WriteOpts)));
    }

    [Fact]
    public void InvalidJsonKeepsNothing() => Assert.False(SettingsSecrets.Keep(null, Read(Full), "not json"));

    [Theory]
    [InlineData(true, "same-origin", "cors", "empty", true)]
    [InlineData(false, "same-origin", "cors", "empty", false)]
    [InlineData(true, null, null, null, false)]
    [InlineData(true, "same-origin", "navigate", "document", false)]
    [InlineData(true, "cross-site", "cors", "empty", false)]
    public void OnlyTheSettingsPageGetsSecrets(bool localPort, string? site, string? mode, string? dest, bool expected)
    {
        var headers = new HeaderDictionary();
        if (site is not null) headers["Sec-Fetch-Site"] = site;
        if (mode is not null) headers["Sec-Fetch-Mode"] = mode;
        if (dest is not null) headers["Sec-Fetch-Dest"] = dest;
        Assert.Equal(expected, SettingsSecrets.IsSettingsPage(localPort, headers));
    }
}
