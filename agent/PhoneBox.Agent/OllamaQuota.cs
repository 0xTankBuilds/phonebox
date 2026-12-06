using System.Globalization;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// Reads Ollama Cloud's plan usage from <c>GET https://ollama.com/api/balance</c>
/// (https://docs.ollama.com/api/balance) with the API key saved in Settings, or else the one in <c>OLLAMA_API_KEY</c>
/// (https://docs.ollama.com/api/authentication). The key is only read here. Nothing in this type stores it,
/// logs it, or puts it on a <see cref="QuotaProvider"/>.
/// </summary>
internal static class OllamaQuota
{
    internal const string BalanceUrl = "https://ollama.com/api/balance";
    internal const string KeyVariable = "OLLAMA_API_KEY";

    /// <summary><paramref name="Plan"/> is the card's subtitle: the included dollars left ("$12.40 left") on a current plan.</summary>
    internal readonly record struct Reading(IReadOnlyList<QuotaLimit> Limits, string? Extra, string? Plan = null);

    /// <summary>The key saved in Settings wins; without one, <paramref name="environment"/> (OLLAMA_API_KEY) is read.</summary>
    internal static string? PickKey(string? saved, Func<string?> environment) =>
        string.IsNullOrWhiteSpace(saved) ? environment() : saved.Trim();

    /// <summary>
    /// The agent's own environment first. On Windows the user's and then the machine's saved variables too, so a key
    /// set with <c>setx</c> (or in System Properties) is used without restarting the agent.
    /// </summary>
    internal static string? ReadKey()
    {
        var key = Environment.GetEnvironmentVariable(KeyVariable);
        if (string.IsNullOrWhiteSpace(key) && OperatingSystem.IsWindows())
            key = Environment.GetEnvironmentVariable(KeyVariable, EnvironmentVariableTarget.User)
                ?? Environment.GetEnvironmentVariable(KeyVariable, EnvironmentVariableTarget.Machine);
        return string.IsNullOrWhiteSpace(key) ? null : key.Trim();
    }

    /// <summary>
    /// The two documented shapes of <c>included</c>:
    ///  - current plans: <c>balance_usd</c>, <c>allowance_usd</c> and <c>period</c> give one limit, the share of the
    ///    included credits already used, resetting at <c>period.until</c>;
    ///  - legacy plans: <c>session</c> and <c>weekly</c>, each with <c>remaining_percent</c> and <c>resets_at</c>,
    ///    give two limits (used = 100 − remaining).
    /// On a current plan the included dollars left become the subtitle ("$12.40 left").
    /// <c>purchased.balance_usd</c> goes in the extra line when it is above zero, or when it is all there is.
    /// Null when the body has no limit and no purchased balance. <paramref name="nowMs"/> only rejects a period that
    /// has not started.
    /// </summary>
    internal static Reading? Parse(string json, long nowMs)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return null; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            var included = Prop(doc.RootElement, "included");
            var limits = new List<QuotaLimit>();
            string? plan = null;
            if (Credits(included, nowMs) is { } credits)
            {
                limits.Add(credits);
                plan = "$" + Usd(Prop(included, "balance_usd"))!.Value.ToString("0.00", CultureInfo.InvariantCulture) + " left";
            }
            else
            {
                if (Legacy(Prop(included, "session"), "Session", null) is { } session) limits.Add(session);
                if (Legacy(Prop(included, "weekly"), "Weekly", 7 * 86400) is { } weekly) limits.Add(weekly);
            }

            var purchased = Usd(Prop(Prop(doc.RootElement, "purchased"), "balance_usd"));
            if (limits.Count == 0 && purchased is null) return null;
            var extra = purchased is { } usd && (usd > 0 || limits.Count == 0)
                ? "Purchased $" + usd.ToString("0.00", CultureInfo.InvariantCulture) : null;
            return new Reading(limits, extra, plan);
        }
    }

    /// <summary>Monthly when the period is about a month long. Time left until the reset is not a duration.</summary>
    internal static string WindowLabel(long? windowSec)
    {
        if (windowSec is not { } sec || sec <= 0) return "Credits";
        var days = sec / 86400d;
        if (days is >= 6 and <= 8) return "Weekly";
        if (days is >= 27 and <= 32) return "Monthly";
        return "Credits";
    }

    private static QuotaLimit? Credits(JsonElement included, long nowMs)
    {
        if (Usd(Prop(included, "allowance_usd")) is not { } allowance || allowance <= 0) return null;
        if (Usd(Prop(included, "balance_usd")) is not { } balance) return null;
        var period = Prop(included, "period");
        var from = IsoMs(Str(period, "from"));
        var until = IsoMs(Str(period, "until"));
        long? window = from is { } f && until is { } u && u > f && f <= nowMs ? (u - f) / 1000 : null;
        var used = Math.Clamp((allowance - balance) / allowance * 100, 0, 100);
        return new QuotaLimit(WindowLabel(window), used, until, window, "normal");
    }

    private static QuotaLimit? Legacy(JsonElement window, string label, long? windowSec)
    {
        if (Finite(Prop(window, "remaining_percent")) is not { } remaining) return null;
        var used = Math.Clamp(100 - remaining, 0, 100);
        return new QuotaLimit(label, used, IsoMs(Str(window, "resets_at")), windowSec, "normal");
    }

    /// <summary>A dollar amount: a finite number that is not negative. A string or a missing value stays unknown.</summary>
    private static double? Usd(JsonElement value) => Finite(value) is { } n && n >= 0 ? n : null;

    private static long? IsoMs(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d)
            ? d.ToUnixTimeMilliseconds() : null;

    private static double? Finite(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var n) && double.IsFinite(n) ? n : null;

    private static JsonElement Prop(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var value) ? value : default;

    private static string? Str(JsonElement e, string key) =>
        Prop(e, key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
}
