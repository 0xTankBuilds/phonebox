using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>The panel files the local <c>/panel/</c> route serves for the live preview in the layout editor: the files at
/// the top of the panel (index.html, main.js, style.css…), the widget modules in <c>widgets/</c> and, in <c>fonts/</c>,
/// only font files (the Terminal theme's). Anything else, <c>..</c> included, is not served.</summary>
internal static class PanelFiles
{
    private static readonly Regex Allowed = new(
        @"^(?:[A-Za-z0-9_.-]+|widgets/[A-Za-z0-9_.-]+|fonts/[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*\.(?:ttf|woff2))\z",
        RegexOptions.CultureInvariant);

    /// <summary>The content type to serve <paramref name="file"/> with, or null when the route must not serve it.</summary>
    public static string? ContentType(string file)
    {
        if (!Allowed.IsMatch(file) || file.Contains("..")) return null;
        return Path.GetExtension(file) switch
        {
            ".html" => "text/html; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".ttf" => "font/ttf",
            ".woff2" => "font/woff2",
            _ => "application/octet-stream",
        };
    }
}
