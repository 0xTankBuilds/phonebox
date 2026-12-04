using System.Globalization;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// The items of one Checklist widget, edited on the phone. Like <see cref="NoteEdit"/>, a narrow write into the saved
/// settings: one operation at a time (add, rename or remove one item), only that widget's <c>items</c> option changes,
/// and every phone then shows the same list. Kept separate from the HTTP endpoint so the rules can be tested directly.
/// </summary>
public static class ChecklistEdit
{
    /// <summary>The longest item, in characters.</summary>
    public const int MaxLength = 120;
    /// <summary>The most items a list keeps after an add.</summary>
    public const int MaxItems = 50;
    /// <summary>The list of a widget without an <c>items</c> option: the catalog default (widgets.json and the panel).</summary>
    public static readonly IReadOnlyList<string> Default = ["Water the plants", "Stretch", "Inbox zero"];

    public sealed record Result(int Status, string? Error = null, string? Version = null, IReadOnlyList<string>? Items = null);

    /// <summary>
    /// The items as the panel shows them (lines() in widgets/helpers.js): a list, or a text with one item per line,
    /// each trimmed, empty ones dropped; anything else is the default list. An index the phone sends is a position in
    /// this list.
    /// </summary>
    public static List<string> Read(WidgetConfig w) => w.Opt("items") switch
    {
        { ValueKind: JsonValueKind.Array } a => Clean(a.EnumerateArray().Select(e => e.ValueKind switch
        {
            JsonValueKind.String => e.GetString(),
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => e.GetRawText(),
            _ => null,
        })),
        { ValueKind: JsonValueKind.String } s => Clean((s.GetString() ?? "").Split('\n')),
        _ => [.. Default],
    };

    private static List<string> Clean(IEnumerable<string?> items) =>
        [.. items.Select(s => s?.Trim()).Where(s => !string.IsNullOrEmpty(s)).Select(s => s!)];

    /// <summary>Why a new item text is refused, or null when it is fine. Checked on the text as sent, before trimming.</summary>
    public static string? TextError(string? text)
    {
        if (text is null) return "text expected";
        if (text.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029')) return "text has a line break or control character";
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return "text is empty";
        if (trimmed.Length > MaxLength) return "text too long";
        return null;
    }

    /// <param name="op">"add", "rename" or "remove".</param>
    /// <param name="index">The item to rename or remove, as the phone counted it.</param>
    /// <param name="text">The new item's text (add, rename).</param>
    /// <param name="expect">The text the phone showed at <paramref name="index"/> (rename, remove): another one means the list changed.</param>
    /// <param name="expectedVersion">The settings version the phone's list came from; an older one is a conflict, and none
    /// is refused: the edit is always over the list the phone showed, never over whatever is current.</param>
    public static Result Apply(ConfigStore cfg, string pageId, string widgetId, string? op, string? index, string? text, string? expect,
        long? expectedVersion)
    {
        if (expectedVersion is not { } version) return new(400, "version is missing");
        if (op is not ("add" or "rename" or "remove")) return new(400, "op must be add, rename or remove");
        if ((op is "add" or "rename") && TextError(text) is { } bad) return new(400, bad);
        int at = -1;
        if (op is "rename" or "remove")
        {
            if (!int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out at)) return new(400, "index expected");
            if (expect is null) return new(400, "expect is missing");
        }

        // Work on a copy: cfg.Get() is the shared, cached config, and a save may still refuse.
        var copy = JsonSerializer.Deserialize<AgentConfig>(JsonSerializer.Serialize(cfg.Get(), ConfigStore.WriteOpts), ConfigStore.WriteOpts);
        var widget = copy?.Pages?.FirstOrDefault(p => p.Id == pageId)?.Widgets?.FirstOrDefault(w => w.Id == widgetId);
        if (widget is null) return new(404, "widget not found");
        if (widget.Type != "checklist") return new(400, "option not allowed");

        // always over the list the phone has shown: newer settings may hold another list
        if (version != cfg.Version) return new(409, ConfigStore.Conflict);
        var list = Read(widget);
        if ((op is "rename" or "remove") && (at >= list.Count || list[at] != expect!.Trim())) return new(409, "the list changed");
        switch (op)
        {
            case "add":
                if (list.Count >= MaxItems) return new(400, "too many items");
                list.Add(text!.Trim());
                break;
            case "rename":
                list[at] = text!.Trim();
                break;
            default:
                list.RemoveAt(at);
                break;
        }
        widget.Set("items", list);
        var err = cfg.Save(JsonSerializer.Serialize(copy, ConfigStore.WriteOpts), version, out var savedVersion);
        if (err == ConfigStore.Conflict) return new(409, err);
        return err is null ? new(200, null, savedVersion.ToString(CultureInfo.InvariantCulture), list) : new(400, err);
    }
}
