using System.Globalization;

namespace PhoneBox.Agent;

/// <summary>
/// Parsed Android WebView package and version (from the <c>X-PhoneBox-WebView</c> header, e.g.
/// <c>com.google.android.webview/134.0.6998.135</c>).
/// </summary>
public sealed record WebViewInfo(string Package, string Version, int Major);

/// <summary>
/// Flags phones running an older Android WebView that lacks CSS container queries (<c>cqw</c>/<c>cqh</c>,
/// Chromium 105+), which breaks widget scaling on the panel, and explains how to update it.
/// </summary>
public static class WebViewDoctor
{
    /// <summary>First Chromium milestone with CSS container query units used for widget scaling.</summary>
    public const int MinMajor = 105;

    /// <summary>First Chromium milestone that runs the panel at all (modules, <c>?.</c> and <c>??</c>).</summary>
    public const int RunMajor = 80;

    /// <summary>A phone report older than this does not raise the active connection banner.</summary>
    public const long FreshMs = 2 * 60_000;

    /// <summary>Parses a validated <c>package/version</c> header string, or null when missing or malformed.</summary>
    public static WebViewInfo? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 80) return null;
        var s = raw.Trim();
        var slash = s.IndexOf('/');
        if (slash <= 0 || slash != s.LastIndexOf('/') || slash == s.Length - 1) return null;

        var pkg = s[..slash];
        var ver = s[(slash + 1)..];
        if (!IsValidPackage(pkg) || !IsValidVersion(ver)) return null;

        var digits = 0;
        while (digits < ver.Length && char.IsAsciiDigit(ver[digits])) digits++;
        if (digits == 0 || (digits < ver.Length && ver[digits] is not ('.' or '-' or '+'))) return null;
        if (!int.TryParse(ver[..digits], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            || major is < 1 or > 999) return null;

        return new WebViewInfo(pkg, ver, major);
    }

    /// <summary>
    /// Providers whose version is the Chromium version. A vendor WebView numbers its package its own way
    /// (<c>com.huawei.webview/15.0.4.326</c> runs a modern Chromium), so its version says nothing about the engine (#1255).
    /// </summary>
    private static readonly string[] ChromiumVersioned =
        ["com.google.android.webview", "com.android.webview", "com.android.chrome", "com.chrome.", "org.chromium.", "org.bromite.", "app.vanadium."];

    internal static bool VersionIsChromium(string package) =>
        ChromiumVersioned.Any(p => package.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The Chromium milestone from the phone's <c>X-PhoneBox-WebView-Engine</c> header (the <c>Chrome/</c> version in the
    /// WebView's user agent, e.g. <c>114.0.5735.196</c>), or null when missing or malformed.
    /// </summary>
    public static int? EngineMajor(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        if (s.Length > 32 || !s.All(c => char.IsAsciiDigit(c) || c == '.')) return null;
        var dot = s.IndexOf('.');
        return int.TryParse(dot < 0 ? s : s[..dot], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            && major is >= 1 and <= 999 ? major : null;
    }

    /// <summary>Returns a canonical <c>package/version</c> string, or null when malformed.</summary>
    public static string? Normalize(string? raw) => Parse(raw) is { } w ? $"{w.Package}/{w.Version}" : null;

    /// <summary>
    /// Actionable update message when the WebView is older than Chromium 105, or null otherwise. The milestone is the
    /// engine's from the user agent when the phone sends it; without it, only a provider whose version is the Chromium
    /// version counts, and a vendor WebView is left alone rather than reported from its own numbering (#1255).
    /// </summary>
    public static string? Diagnose(string? webView, string? model = null, int? engine = null)
    {
        if (Parse(webView) is not { } w) return null;
        if ((engine ?? (VersionIsChromium(w.Package) ? w.Major : null)) is not { } major || major >= MinMajor) return null;
        var who = string.IsNullOrWhiteSpace(model) ? "The phone" : model.Trim();
        var how = w.Package.StartsWith("com.android.chrome", StringComparison.OrdinalIgnoreCase)
            || w.Package.StartsWith("com.chrome.", StringComparison.OrdinalIgnoreCase)
            ? "Update Google Chrome from Google Play (it provides WebView on this device)."
            : w.Package.StartsWith("com.google.android.webview", StringComparison.OrdinalIgnoreCase)
                ? "Update Android System WebView from Google Play."
                : "Install or update Android System WebView (or Google Chrome), then select it in Developer options › WebView implementation.";
        var needs = major < RunMajor ? $"the panel needs Chromium {RunMajor}+ to run at all" : $"widget scaling needs Chromium {MinMajor}+";
        return $"{who} has an outdated WebView ({major}, {w.Package}); {needs}. {how}";
    }

    /// <summary>Finds the most recently seen active phone with an outdated WebView, or null.</summary>
    public static string? DiagnoseRecent(IEnumerable<PhoneSeen> phones, long now)
    {
        foreach (var p in phones.OrderByDescending(x => x.LastSeen))
        {
            if (now - p.LastSeen is < 0 or > FreshMs) continue;
            if (Diagnose(p.WebView, p.Model, p.Engine) is { } problem) return problem;
        }
        return null;
    }

    private static bool IsValidPackage(string pkg)
    {
        if (pkg.Length is < 3 or > 60 || !char.IsAsciiLetter(pkg[0]) || !pkg.Contains('.')) return false;
        foreach (var c in pkg)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-')) return false;
        return true;
    }

    private static bool IsValidVersion(string ver)
    {
        if (ver.Length is < 1 or > 32) return false;
        foreach (var c in ver)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '+' or '-')) return false;
        return true;
    }
}
