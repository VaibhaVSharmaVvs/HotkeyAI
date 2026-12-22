using Microsoft.Win32;

namespace Thirdkey.Windows;

/// <summary>An opaque colour, as the theme code passes it around.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>Relative luminance, as WCAG 2.x defines it.</summary>
    public double Luminance => (0.2126 * Channel(R)) + (0.7152 * Channel(G)) + (0.0722 * Channel(B));

    /// <summary>"#RRGGBB".</summary>
    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>Parse "#RRGGBB" or "RRGGBB".</summary>
    public static Rgb Parse(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        var digits = hex.TrimStart('#');

        if (digits.Length != 6)
        {
            throw new FormatException($"Expected #RRGGBB, got '{hex}'.");
        }

        var value = Convert.ToInt32(digits, 16);
        return new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    /// <summary>This colour moved <paramref name="amount"/> of the way towards <paramref name="to"/>.</summary>
    public Rgb Mix(Rgb to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);

        byte Lerp(byte a, byte b) => (byte)Math.Round(a + ((b - a) * amount));

        return new Rgb(Lerp(R, to.R), Lerp(G, to.G), Lerp(B, to.B));
    }

    private static double Channel(byte value)
    {
        var c = value / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}

/// <summary>
/// The seven shades Windows derives from the accent colour the user picked.
/// </summary>
/// <remarks>
/// WinUI never paints with the picked colour itself: a primary button is <see cref="Dark1"/> in
/// the light theme and <see cref="Light2"/> in the dark one, and accent-coloured text is a step
/// further from the background again. Reading the palette rather than the single colour is what
/// lets this app's primary button match the one in Settings beside it.
/// </remarks>
public sealed record AccentPalette(
    Rgb Light3, Rgb Light2, Rgb Light1, Rgb Base, Rgb Dark1, Rgb Dark2, Rgb Dark3)
{
    /// <summary>The Windows 11 default blue, for a machine that reports no accent at all.</summary>
    public static AccentPalette Default { get; } = new(
        Rgb.Parse("#99EBFF"), Rgb.Parse("#4CC2FF"), Rgb.Parse("#0091F8"), Rgb.Parse("#0078D4"),
        Rgb.Parse("#0067C0"), Rgb.Parse("#003E92"), Rgb.Parse("#001A68"));

    /// <summary>
    /// A palette built from one colour, for a system that has the DWM accent but no palette.
    /// </summary>
    /// <remarks>An approximation: Windows' own derivation is not documented.</remarks>
    public static AccentPalette FromBase(Rgb accent)
    {
        var white = new Rgb(255, 255, 255);
        var black = new Rgb(0, 0, 0);

        return new AccentPalette(
            accent.Mix(white, 0.75), accent.Mix(white, 0.5), accent.Mix(white, 0.25), accent,
            accent.Mix(black, 0.2), accent.Mix(black, 0.45), accent.Mix(black, 0.7));
    }
}

/// <summary>
/// What Windows says about light or dark, and which accent the user picked.
/// </summary>
/// <remarks>
/// Read from the registry rather than through <c>UISettings</c>, which needs the WinRT projection
/// and is more than this app needs for two values. Every read degrades to a default instead of
/// throwing: a theme that cannot be read is a reason to look like Windows' defaults, never a
/// reason for the tray app to fail to start.
/// </remarks>
public static class SystemTheme
{
    private const string PersonalizeKey =
        @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";

    private const string DwmKey = @"Software\Microsoft\Windows\DWM";

    /// <summary>
    /// Whether apps should be light. Windows' own default, when the value is absent, is light.
    /// </summary>
    public static bool AppsUseLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>The accent palette, falling back to the DWM colour and then to Windows blue.</summary>
    public static AccentPalette Accent()
    {
        try
        {
            using (var accent = Registry.CurrentUser.OpenSubKey(AccentKey))
            {
                if (ParsePalette(accent?.GetValue("AccentPalette") as byte[]) is { } palette)
                {
                    return palette;
                }
            }

            using var dwm = Registry.CurrentUser.OpenSubKey(DwmKey);

            if (dwm?.GetValue("AccentColor") is int abgr)
            {
                return AccentPalette.FromBase(FromAbgr(unchecked((uint)abgr)));
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            // Fall through to the default.
        }

        return AccentPalette.Default;
    }

    /// <summary>
    /// The <c>AccentPalette</c> value: eight RGBA quads, lightest first. The eighth is unused.
    /// </summary>
    internal static AccentPalette? ParsePalette(byte[]? bytes)
    {
        if (bytes is null || bytes.Length < 28)
        {
            return null;
        }

        Rgb At(int index) => new(bytes[index * 4], bytes[(index * 4) + 1], bytes[(index * 4) + 2]);

        return new AccentPalette(At(0), At(1), At(2), At(3), At(4), At(5), At(6));
    }

    /// <summary>DWM stores colours as 0xAABBGGRR.</summary>
    internal static Rgb FromAbgr(uint value) =>
        new((byte)value, (byte)(value >> 8), (byte)(value >> 16));

    /// <summary>The WCAG contrast ratio between two colours, from 1 to 21.</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        var (light, dark) = a.Luminance >= b.Luminance ? (a, b) : (b, a);
        return (light.Luminance + 0.05) / (dark.Luminance + 0.05);
    }

    /// <summary>
    /// Move a colour towards white or black until it reaches <paramref name="minimum"/> contrast
    /// against every one of <paramref name="against"/>.
    /// </summary>
    /// <remarks>
    /// The user picks the accent, and some accents are unreadable as text on the app's surfaces —
    /// a pale yellow on white, a deep navy on near-black. Rather than trust the pick, every accent
    /// role is pushed just far enough to pass, so the app stays AA whatever colour Windows is set
    /// to. Returns the original colour untouched when it already passes.
    /// </remarks>
    public static Rgb EnsureContrast(Rgb color, double minimum, bool lighten, params Rgb[] against)
    {
        ArgumentNullException.ThrowIfNull(against);

        var target = lighten ? new Rgb(255, 255, 255) : new Rgb(0, 0, 0);

        for (var step = 0; step <= 20; step++)
        {
            var candidate = color.Mix(target, step * 0.05);

            if (against.All(b => Contrast(candidate, b) >= minimum))
            {
                return candidate;
            }
        }

        return target;
    }
}
