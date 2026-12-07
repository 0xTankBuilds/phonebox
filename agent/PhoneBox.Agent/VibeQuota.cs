using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// Reads Mistral Vibe quota from <c>GET https://api.mistral.ai/v1/billing/subscription</c> and
/// <c>GET https://api.mistral.ai/v1/billing/budget</c> using the API key resolved in the same order as the Vibe CLI:
/// 1. <c>MISTRAL_API_KEY</c> environment variable,
/// 2. <c>$VIBE_HOME/.env</c> (default <c>~/.vibe/.env</c>),
/// 3. OS keyring: macOS Keychain service <c>ai.mistral.vibe</c> account <c>MISTRAL_API_KEY</c>,
///    Windows Credential Manager target <c>ai.mistral.vibe</c>, Linux Secret Service.
/// The key is only read here. Nothing in this type stores it, logs it, or puts it on a <see cref="QuotaProvider"/>.
/// </summary>
internal static class VibeQuota
{
    internal const string SubscriptionUrl = "https://api.mistral.ai/v1/billing/subscription";
    internal const string BudgetUrl = "https://api.mistral.ai/v1/billing/budget";
    internal const string ApiBase = "https://api.mistral.ai/v1";
    internal const string KeyVariable = "MISTRAL_API_KEY";

    /// <summary><paramref name="Plan"/> is the card's subtitle: the plan name from subscription.</summary>
    internal readonly record struct Reading(IReadOnlyList<QuotaLimit> Limits, string? Extra, string? Plan = null, bool Payg = false);

    /// <summary>
    /// Resolves the API key in the same order as the Vibe CLI:
    /// 1. MISTRAL_API_KEY environment variable (process, then user/machine on Windows),
    /// 2. $VIBE_HOME/.env (default ~/.vibe/.env),
    /// 3. OS keyring.
    /// </summary>
    internal static string? ResolveKey() => ResolveKey(null, null, null);

    /// <summary>
    /// Resolves the API key with injectable readers for testing.
    /// </summary>
    /// <param name="readEnv">Function to read from environment. Default: <see cref="ReadEnvironment"/>.</param>
    /// <param name="vibeHome">Override for $VIBE_HOME. Default: from <see cref="VibeApprovals.VibeHome()"/>.</param>
    /// <param name="readKeyring">Function to read from keyring. Default: <see cref="ReadKeyring()"/>.</param>
    internal static string? ResolveKey(Func<string?>? readEnv, string? vibeHome, Func<string?>? readKeyring)
    {
        readEnv ??= ReadEnvironment;
        readKeyring ??= ReadKeyring;

        // 1. Environment variable
        var key = readEnv();
        if (!string.IsNullOrWhiteSpace(key)) return key.Trim();

        // 2. $VIBE_HOME/.env
        key = ReadVibeEnv(vibeHome);
        if (!string.IsNullOrWhiteSpace(key)) return key.Trim();

        // 3. OS keyring
        return readKeyring();
    }

    /// <summary>The agent's own environment first. On Windows the user's and then the machine's saved variables too.</summary>
    internal static string? ReadEnvironment()
    {
        var key = Environment.GetEnvironmentVariable(KeyVariable);
        if (string.IsNullOrWhiteSpace(key) && OperatingSystem.IsWindows())
            key = Environment.GetEnvironmentVariable(KeyVariable, EnvironmentVariableTarget.User)
                ?? Environment.GetEnvironmentVariable(KeyVariable, EnvironmentVariableTarget.Machine);
        return string.IsNullOrWhiteSpace(key) ? null : key.Trim();
    }

    /// <summary>Reads <c>$VIBE_HOME/.env</c> and extracts <c>MISTRAL_API_KEY</c>.</summary>
    private static string? ReadVibeEnv(string? vibeHome = null)
    {
        vibeHome ??= VibeApprovals.VibeHome();
        var envPath = Path.Combine(vibeHome, ".env");
        if (!File.Exists(envPath)) return null;

        try
        {
            foreach (var line in File.ReadAllLines(envPath))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("#", StringComparison.Ordinal) || !trimmed.StartsWith("MISTRAL_API_KEY=", StringComparison.Ordinal))
                    continue;
                var value = trimmed["MISTRAL_API_KEY=".Length..].Trim();
                if (value.StartsWith('"') && value.EndsWith('"') && value.Length > 2)
                    return value[1..^1];
                if (value.StartsWith("'") && value.EndsWith("'") && value.Length > 2)
                    return value[1..^1];
                return value;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // File may be in use or inaccessible
        }
        return null;
    }

    /// <summary>Reads the key from OS keyring: macOS Keychain, Windows Credential Manager, Linux Secret Service.</summary>
    private static string? ReadKeyring()
    {
        if (OperatingSystem.IsMacOS())
            return ReadMacOsKeychain();
        if (OperatingSystem.IsWindows())
            return ReadWindowsCredential();
        if (OperatingSystem.IsLinux())
            return ReadLinuxSecretService();
        return null;
    }

    /// <summary>macOS: reads from Keychain service <c>ai.mistral.vibe</c> account <c>MISTRAL_API_KEY</c>.</summary>
    private static string? ReadMacOsKeychain()
    {
#if WINDOWS
        return null; // Sh lives in Unix/**, compiled out of the Windows target frameworks
#else
        try
        {
            return Sh.Run("security", "find-generic-password", "-s", "ai.mistral.vibe", "-a", "MISTRAL_API_KEY", "-w")?.Trim();
        }
        catch
        {
            return null;
        }
#endif
    }

    /// <summary>Windows: reads from Credential Manager target <c>ai.mistral.vibe</c>.</summary>
    private static string? ReadWindowsCredential()
    {
        try
        {
            if (!CredReadW("ai.mistral.vibe", 1, 0, out IntPtr credential))
                return null;
            try
            {
                var cred = Marshal.PtrToStructure<NativeMethods.Credential>(credential);
                // Verify the account name matches before reading the credential blob
                if (cred.UserName != "MISTRAL_API_KEY")
                    return null;
                var password = Marshal.PtrToStringUni(cred.CredentialBlob, (int)(cred.CredentialBlobSize / 2));
                return password;
            }
            finally
            {
                CredFree(credential);
            }
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Linux: reads from Secret Service via secret-tool.</summary>
    private static string? ReadLinuxSecretService()
    {
#if WINDOWS
        return null; // Sh lives in Unix/**, compiled out of the Windows target frameworks
#else
        // Try secret-tool (the standard CLI for Secret Service on Linux)
        try
        {
            return Sh.Run("secret-tool", "lookup", "service", "ai.mistral.vibe", "account", "MISTRAL_API_KEY")?.Trim();
        }
        catch
        {
            // secret-tool may not be installed - per requirements: "Linux headless without Secret Service = no credential"
            return null;
        }
#endif
    }

    /// <summary>
    /// Parses the subscription response: <c>{plan_name, vibe_payg_enabled}</c>.
    /// </summary>
    internal static string? ParseSubscriptionPlan(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            var plan = Str(doc.RootElement, "plan_name");
            return string.IsNullOrWhiteSpace(plan) ? null : plan.Trim();
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Parses the budget response: <c>{vibe_budget: {usage_percentage, initial_budget, reset_at, payg_enabled}}</c>.
    /// Returns a reading with one limit for the Monthly budget. 402/403/404 responses are treated as "not a Vibe plan key".
    /// The payg flag is authoritative from <c>vibe_budget.payg_enabled</c>, with <c>vibe_payg_enabled</c> from subscription as fallback.
    /// </summary>
    internal static Reading? ParseBudget(string json, string? plan, bool? subscriptionPayg)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

            var budget = Prop(doc.RootElement, "vibe_budget");
            if (budget.ValueKind != JsonValueKind.Object) return null;

            var usage = Finite(Prop(budget, "usage_percentage"));
            var resetAt = IsoMs(Str(budget, "reset_at"));
            var budgetPayg = Bool(Prop(budget, "payg_enabled"));

            if (usage is null && resetAt is null) return null;

            var pct = usage.HasValue ? Math.Clamp(usage.Value, 0, 100) : (double?)null;
            var payg = budgetPayg ?? subscriptionPayg ?? false;

            List<QuotaLimit> limits = [];
            if (pct.HasValue)
            {
                // Severity thresholds follow the Codex pattern: >=95 critical, >=80 warning
                var severity = pct.Value >= 95 ? "critical" : pct.Value >= 80 ? "warning" : "normal";
                // 30 days in seconds: 30 * 24 * 60 * 60 = 2592000
                limits.Add(new QuotaLimit("Monthly budget", pct.Value, resetAt, 2592000, severity));
            }

            return new Reading(limits, null, plan, payg);
        }
        catch (JsonException) { return null; }
    }

    private static double? Finite(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var n) && double.IsFinite(n) ? n : null;

    private static bool? Bool(JsonElement value) =>
        value.ValueKind == JsonValueKind.True ? true :
        value.ValueKind == JsonValueKind.False ? false :
        null;

    private static long? IsoMs(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d)
            ? d.ToUnixTimeMilliseconds() : null;

    private static JsonElement Prop(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var value) ? value : default;

    private static string? Str(JsonElement e, string key) =>
        Prop(e, key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    // Windows P/Invoke for CredReadW
    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct Credential
        {
            public uint Flags;
            public uint Type;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string? TargetName;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string? Comment;
            public long LastWritten;
            public uint CredentialBlobSize;
            public IntPtr CredentialBlob;
            public uint Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string? TargetAlias;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string? UserName;
        }
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr credential);
}
