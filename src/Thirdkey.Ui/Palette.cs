using System.Windows.Media;
using Thirdkey.Windows;

namespace Thirdkey.Ui;

/// <summary>
/// The colour scheme, in one place so every window matches — and so light and dark are one
/// switch, not a hunt for hex values.
/// </summary>
/// <remarks>
/// Windows 11's own: the neutrals are the WinUI 3 theme resources (base, card, control fill,
/// strokes, text levels) flattened to opaque colours over their usual backgrounds, and the accent
/// is whatever the user picked in Settings, taken from the same derived shades WinUI uses. The
/// app follows the system's light or dark setting; it has no theme setting of its own.
/// <para>
/// Every text and boundary colour here is AA against the surfaces it is used on — 4.5:1 for
/// text, 3:1 for the strokes that identify a control — and the accent roles are nudged until they
/// pass, because the accent is the user's choice and not every choice is readable. The ratios are
/// pinned by tests in <c>Thirdkey.Windows.Tests</c>.
/// </para>
/// <para>
/// Brushes are frozen and handed out by reference, so a window takes its colours when it is
/// built. <see cref="Sync"/> re-reads the system theme; it runs when the dashboard opens fresh and
/// when an overlay opens with no dashboard on screen, so a theme change shows up on the next
/// window rather than requiring a restart. Windows already open keep the colours they were built
/// with.
/// </para>
/// </remarks>
internal static class Palette
{
    private static bool? forcedLight;

    static Palette() => Sync();

    /// <summary>True when the app is drawing its light theme.</summary>
    public static bool IsLight { get; private set; }

    // ---- surfaces

    /// <summary>The window background (SolidBackgroundFillColorBase).</summary>
    public static SolidColorBrush Surface { get; private set; } = null!;

    /// <summary>A card: the surface every row and panel sits on (CardBackgroundFillColorDefault).</summary>
    public static SolidColorBrush Raised { get; private set; } = null!;

    /// <summary>The same card under the pointer.</summary>
    public static SolidColorBrush RaisedHover { get; private set; } = null!;

    /// <summary>A text box or dropdown at rest (ControlFillColorDefault).</summary>
    public static SolidColorBrush Field { get; private set; } = null!;

    /// <summary>A text box or dropdown under the pointer.</summary>
    public static SolidColorBrush FieldHover { get; private set; } = null!;

    /// <summary>A text box being typed in (ControlFillColorInputActive).</summary>
    public static SolidColorBrush FieldFocused { get; private set; } = null!;

    /// <summary>Subtle fill: key chips, a selected list row, a pressed subtle button.</summary>
    public static SolidColorBrush Selection { get; private set; } = null!;

    /// <summary>Menus, popups and overlays (the opaque fallback of the acrylic flyout fill).</summary>
    public static SolidColorBrush Flyout { get; private set; } = null!;

    // ---- strokes

    /// <summary>The hairline around a card (CardStrokeColorDefault).</summary>
    public static SolidColorBrush CardStroke { get; private set; } = null!;

    /// <summary>Button outlines and dividers (ControlStrokeColorDefault, DividerStrokeColorDefault).</summary>
    public static SolidColorBrush Edge { get; private set; } = null!;

    /// <summary>
    /// The stroke that has to be findable: an input's bottom line, a switch that is off, a
    /// checkbox (ControlStrongStrokeColorDefault). 3:1 against every surface.
    /// </summary>
    public static SolidColorBrush StrongStroke { get; private set; } = null!;

    /// <summary>The bottom pixel of a button's stroke, a shade heavier, so it sits on the page.</summary>
    public static SolidColorBrush EdgeBottom { get; private set; } = null!;

    /// <summary>
    /// A subtle button or menu item under the pointer (SubtleFillColorSecondary). Translucent, so
    /// it reads the same on the window, on a card and in a flyout.
    /// </summary>
    public static SolidColorBrush SubtleHover { get; private set; } = null!;

    /// <summary>A subtle button or menu item while pressed (SubtleFillColorTertiary).</summary>
    public static SolidColorBrush SubtlePressed { get; private set; } = null!;

    // ---- text

    /// <summary>Primary text.</summary>
    public static SolidColorBrush Text { get; private set; } = null!;

    /// <summary>Secondary text that is still meant to be read: section labels.</summary>
    public static SolidColorBrush Soft { get; private set; } = null!;

    /// <summary>Secondary text: descriptions, hints, metadata. Still 4.5:1.</summary>
    public static SolidColorBrush Muted { get; private set; } = null!;

    /// <summary>Disabled text and glyphs. Exempt from contrast, and looks it.</summary>
    public static SolidColorBrush Disabled { get; private set; } = null!;

    // ---- accent

    /// <summary>Primary buttons, a switch that is on, focus, the selected item.</summary>
    public static SolidColorBrush Accent { get; private set; } = null!;

    /// <summary>The accent fill under the pointer.</summary>
    public static SolidColorBrush AccentHover { get; private set; } = null!;

    /// <summary>The accent fill while pressed.</summary>
    public static SolidColorBrush AccentPressed { get; private set; } = null!;

    /// <summary>Accent-coloured text: links and matched characters.</summary>
    public static SolidColorBrush AccentText { get; private set; } = null!;

    /// <summary>Text and glyphs on an accent fill.</summary>
    public static SolidColorBrush OnAccent { get; private set; } = null!;

    // ---- status

    /// <summary>Success: a verified step, an available hotkey, an added line.</summary>
    public static SolidColorBrush Good { get; private set; } = null!;

    /// <summary>Caution: needs attention but is not broken.</summary>
    public static SolidColorBrush Warning { get; private set; } = null!;

    /// <summary>Critical: failed, refused, or about to destroy something.</summary>
    public static SolidColorBrush Danger { get; private set; } = null!;

    /// <summary>The background of a success message (InfoBar success).</summary>
    public static SolidColorBrush GoodFill { get; private set; } = null!;

    /// <summary>The background of a caution message.</summary>
    public static SolidColorBrush WarningFill { get; private set; } = null!;

    /// <summary>The background of an error message.</summary>
    public static SolidColorBrush DangerFill { get; private set; } = null!;

    /// <summary>How dark a flyout's shadow is: heavier on dark, where it has less to work with.</summary>
    public static double ShadowOpacity { get; private set; }

    /// <summary>
    /// Re-read light or dark and the accent from Windows.
    /// </summary>
    /// <remarks>
    /// Never throws: <see cref="SystemTheme"/> degrades to Windows' defaults on any read failure.
    /// </remarks>
    public static void Sync() =>
        Load(forcedLight ?? SystemTheme.AppsUseLightTheme(), SystemTheme.Accent());

    /// <summary>
    /// Pin light or dark regardless of the system setting, or <c>null</c> to follow it again.
    /// </summary>
    /// <remarks>
    /// Not a product setting and reachable from nothing in the app: it exists so a screenshot
    /// harness can render both themes without changing the machine's settings.
    /// </remarks>
    internal static void Override(bool? light)
    {
        forcedLight = light;
        Sync();
    }

    /// <summary>Swap every brush for the theme's, from <see cref="ThemeColours"/>, where the ratios are tested.</summary>
    private static void Load(bool light, AccentPalette accent)
    {
        var c = ThemeColours.For(light, accent);

        IsLight = light;
        Surface = Brush(c.Surface);
        Raised = Brush(c.Raised);
        RaisedHover = Brush(c.RaisedHover);
        Field = Brush(c.Field);
        FieldHover = Brush(c.FieldHover);
        FieldFocused = Brush(c.FieldFocused);
        Selection = Brush(c.Selection);
        Flyout = Brush(c.Flyout);
        CardStroke = Brush(c.CardStroke);
        Edge = Brush(c.Edge);
        StrongStroke = Brush(c.StrongStroke);
        EdgeBottom = Brush(c.EdgeBottom);
        SubtleHover = Translucent(light ? Colors.Black : Colors.White, (byte)(light ? 0x09 : 0x0F));
        SubtlePressed = Translucent(light ? Colors.Black : Colors.White, (byte)(light ? 0x06 : 0x0A));
        Text = Brush(c.Text);
        Soft = Brush(c.Soft);
        Muted = Brush(c.Muted);
        Disabled = Brush(c.Disabled);
        Accent = Brush(c.Accent);
        AccentHover = Brush(c.AccentHover);
        AccentPressed = Brush(c.AccentPressed);
        AccentText = Brush(c.AccentText);
        OnAccent = Brush(c.OnAccent);
        Good = Brush(c.Good);
        Warning = Brush(c.Warning);
        Danger = Brush(c.Danger);
        GoodFill = Brush(c.GoodFill);
        WarningFill = Brush(c.WarningFill);
        DangerFill = Brush(c.DangerFill);
        ShadowOpacity = light ? 0.14 : 0.36;
    }

    private static SolidColorBrush Translucent(Color colour, byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, colour.R, colour.G, colour.B));
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush Brush(Rgb rgb)
    {
        var brush = new SolidColorBrush(Color.FromRgb(rgb.R, rgb.G, rgb.B));
        brush.Freeze();
        return brush;
    }
}
