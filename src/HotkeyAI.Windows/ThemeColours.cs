namespace HotkeyAI.Windows;

/// <summary>
/// Every colour the app draws with, for one theme and one accent, as plain values.
/// </summary>
/// <remarks>
/// Here rather than in the WPF project so the contrast of every pairing the UI relies on can be
/// tested without a desktop. The neutrals are the WinUI 3 theme resources flattened over the
/// background they normally sit on (a 5% white card over #202020 is #2B2B2B, and so on); the
/// accent roles are the ones WinUI picks from the system palette, pushed until they pass AA.
/// </remarks>
public sealed record ThemeColours(
    Rgb Surface,
    Rgb Raised,
    Rgb RaisedHover,
    Rgb Field,
    Rgb FieldHover,
    Rgb FieldFocused,
    Rgb Selection,
    Rgb Flyout,
    Rgb CardStroke,
    Rgb Edge,
    Rgb EdgeBottom,
    Rgb StrongStroke,
    Rgb Text,
    Rgb Soft,
    Rgb Muted,
    Rgb Disabled,
    Rgb Accent,
    Rgb AccentHover,
    Rgb AccentPressed,
    Rgb AccentText,
    Rgb OnAccent,
    Rgb Good,
    Rgb Warning,
    Rgb Danger,
    Rgb GoodFill,
    Rgb WarningFill,
    Rgb DangerFill)
{
    /// <summary>The surfaces text is drawn directly on.</summary>
    public IReadOnlyList<Rgb> TextSurfaces => [Surface, Raised, RaisedHover, Field, Flyout, Selection];

    /// <summary>The colours for a theme and the user's accent.</summary>
    public static ThemeColours For(bool light, AccentPalette accent)
    {
        ArgumentNullException.ThrowIfNull(accent);
        return light ? Light(accent) : Dark(accent);
    }

    private static ThemeColours Light(AccentPalette accent)
    {
        var surface = Rgb.Parse("#F3F3F3");
        var raised = Rgb.Parse("#FBFBFB");
        var field = Rgb.Parse("#FFFFFF");
        var flyout = Rgb.Parse("#F9F9F9");
        var white = Rgb.Parse("#FFFFFF");

        // White text on the fill; the fill also has to be a findable boundary (a switch that is
        // on) against the lightest surface, which 4.5:1 against white already guarantees.
        var fill = SystemTheme.EnsureContrast(accent.Dark1, 4.5, lighten: false, white);
        var text = SystemTheme.EnsureContrast(
            accent.Dark2, 4.5, lighten: false, surface, raised, field, flyout);

        return new ThemeColours(
            Surface: surface,
            Raised: raised,
            RaisedHover: Rgb.Parse("#F5F5F5"),
            Field: field,
            FieldHover: Rgb.Parse("#F9F9F9"),
            FieldFocused: field,
            Selection: Rgb.Parse("#EBEBEB"),
            Flyout: flyout,
            CardStroke: Rgb.Parse("#E5E5E5"),
            Edge: Rgb.Parse("#DEDEDE"),
            EdgeBottom: Rgb.Parse("#D0D0D0"),
            StrongStroke: Rgb.Parse("#848484"),
            Text: Rgb.Parse("#1B1B1B"),
            Soft: Rgb.Parse("#3B3B3B"),
            Muted: Rgb.Parse("#5D5D5D"),
            Disabled: Rgb.Parse("#A0A0A0"),
            Accent: fill,
            AccentHover: fill.Mix(white, 0.1),
            AccentPressed: fill.Mix(white, 0.2),
            AccentText: text,
            OnAccent: white,
            Good: Rgb.Parse("#0F7B0F"),
            Warning: Rgb.Parse("#9D5D00"),
            Danger: Rgb.Parse("#C42B1C"),
            GoodFill: Rgb.Parse("#DFF6DD"),
            WarningFill: Rgb.Parse("#FFF4CE"),
            DangerFill: Rgb.Parse("#FDE7E9"));
    }

    private static ThemeColours Dark(AccentPalette accent)
    {
        var surface = Rgb.Parse("#202020");
        var raised = Rgb.Parse("#2B2B2B");
        var field = Rgb.Parse("#363636");
        var flyout = Rgb.Parse("#2C2C2C");
        var black = Rgb.Parse("#000000");

        // Black text on the fill, as WinUI does in the dark theme. 3:1 against the card is for a
        // switch that is on, and for the focus ring, which is the accent too.
        var fill = SystemTheme.EnsureContrast(accent.Light2, 4.5, lighten: true, black);
        fill = SystemTheme.EnsureContrast(fill, 3, lighten: true, surface, raised, field);
        var text = SystemTheme.EnsureContrast(
            accent.Light3, 4.5, lighten: true, surface, raised, field, flyout);

        return new ThemeColours(
            Surface: surface,
            Raised: raised,
            RaisedHover: Rgb.Parse("#323232"),
            Field: field,
            FieldHover: Rgb.Parse("#3B3B3B"),
            FieldFocused: Rgb.Parse("#1F1F1F"),
            Selection: Rgb.Parse("#3A3A3A"),
            Flyout: flyout,
            CardStroke: Rgb.Parse("#1C1C1C"),
            Edge: Rgb.Parse("#3D3D3D"),
            EdgeBottom: Rgb.Parse("#333333"),
            StrongStroke: Rgb.Parse("#9A9A9A"),
            Text: Rgb.Parse("#FFFFFF"),
            Soft: Rgb.Parse("#DEDEDE"),
            Muted: Rgb.Parse("#ADADAD"),
            Disabled: Rgb.Parse("#6E6E6E"),
            Accent: fill,
            AccentHover: fill.Mix(surface, 0.1),
            AccentPressed: fill.Mix(surface, 0.2),
            AccentText: text,
            OnAccent: black,
            Good: Rgb.Parse("#6CCB5F"),
            Warning: Rgb.Parse("#FCE100"),
            Danger: Rgb.Parse("#FF99A4"),
            GoodFill: Rgb.Parse("#393D1B"),
            WarningFill: Rgb.Parse("#433519"),
            DangerFill: Rgb.Parse("#442726"));
    }
}
