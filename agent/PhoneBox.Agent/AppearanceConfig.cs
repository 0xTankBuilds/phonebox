namespace PhoneBox.Agent;

/// <summary>Optional appearance overrides. Null means inherit; the default preset restores the original renderer.</summary>
public sealed class AppearanceConfig
{
    public string? Style { get; set; }
    public string? Font { get; set; }
    public int? FontScale { get; set; }
    public int? Radius { get; set; }
    public int? Gap { get; set; }
    public int? Padding { get; set; }
    public int? PagePadding { get; set; }
    public bool? Border { get; set; }
    public bool? Shadow { get; set; }
    public bool? UseGlobalFill { get; set; }
    public int? WidgetFill { get; set; }
    public string? ControlColor { get; set; }
    public int? ControlFill { get; set; }
    public string? TextColor { get; set; }
    public string? ElementColor { get; set; }
    public string? SliderColor { get; set; }
    public int? SliderFill { get; set; }

    internal void Normalize(bool widget = false)
    {
        Style = Style is "default" or "cards" or "flat" or "borderless" or "seamless" or "glass" ? Style : null;
        Font = Font is "default" or "sans" or "rounded" or "condensed" or "serif" or "mono" ? Font : null;
        FontScale = FontScale is { } s ? Math.Clamp(s, 50, 200) : null;
        Radius = Bound(Radius, 32);
        Gap = widget ? null : Bound(Gap, 24);
        Padding = Bound(Padding, 24);
        PagePadding = widget ? null : Bound(PagePadding, 32);
        UseGlobalFill = widget ? UseGlobalFill : null;
        WidgetFill = widget ? Bound(WidgetFill, 100) : null;
        ControlFill = Bound(ControlFill, 100);
        SliderFill = Bound(SliderFill, 100);
        ControlColor = HexColor(ControlColor);
        TextColor = HexColor(TextColor);
        ElementColor = HexColor(ElementColor);
        SliderColor = HexColor(SliderColor);
    }
    private static string? HexColor(string? value) =>
        value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit) ? value : null;
    private static int? Bound(int? value, int max) => value is { } n ? Math.Clamp(n, 0, max) : null;
    public AppearanceConfig Clone() => (AppearanceConfig)MemberwiseClone();
}
