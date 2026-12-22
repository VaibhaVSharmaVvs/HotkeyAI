using HotkeyAI.Windows;

namespace HotkeyAI.Windows.Tests;

/// <summary>
/// Both themes stay readable whatever accent Windows is set to.
/// </summary>
/// <remarks>
/// The accent is the user's choice, and a pale yellow or a deep navy is a legitimate one. These
/// pin the WCAG AA ratios the UI depends on — 4.5:1 for text, 3:1 for a stroke or fill that is the
/// only thing identifying a control — across both themes and a spread of accents, including the
/// ones most likely to fail.
/// </remarks>
public sealed class ThemeColoursTests
{
    public static TheoryData<bool, string> Cases()
    {
        var data = new TheoryData<bool, string>();

        foreach (var light in new[] { true, false })
        {
            foreach (var accent in Accents.Keys)
            {
                data.Add(light, accent);
            }
        }

        return data;
    }

    private static readonly Dictionary<string, AccentPalette> Accents = new()
    {
        ["windows-blue"] = AccentPalette.Default,

        // A real AccentPalette value read from a machine set to purple.
        ["purple"] = SystemTheme.ParsePalette(Bytes(
            "F0C0F400DB9EE500B763CB00A94DC1008E3AA70069278200400E590088179800"))!,
        ["pale-yellow"] = AccentPalette.FromBase(Rgb.Parse("#FFF100")),
        ["navy"] = AccentPalette.FromBase(Rgb.Parse("#001040")),
        ["white"] = AccentPalette.FromBase(Rgb.Parse("#FFFFFF")),
        ["black"] = AccentPalette.FromBase(Rgb.Parse("#000000")),
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void TextLevelsAreAAOnEverySurfaceTheyAreDrawnOn(bool light, string accent)
    {
        var c = ThemeColours.For(light, Accents[accent]);

        foreach (var surface in c.TextSurfaces)
        {
            AtLeast(4.5, c.Text, surface, "Text");
            AtLeast(4.5, c.Soft, surface, "Soft");
            AtLeast(4.5, c.Muted, surface, "Muted");
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void StatusColoursAreAAAsTextAndOnTheirOwnFills(bool light, string accent)
    {
        var c = ThemeColours.For(light, Accents[accent]);

        foreach (var surface in new[] { c.Surface, c.Raised, c.Flyout })
        {
            AtLeast(4.5, c.Good, surface, "Good");
            AtLeast(4.5, c.Warning, surface, "Warning");
            AtLeast(4.5, c.Danger, surface, "Danger");
        }

        AtLeast(4.5, c.Text, c.GoodFill, "Text on GoodFill");
        AtLeast(4.5, c.Text, c.WarningFill, "Text on WarningFill");
        AtLeast(4.5, c.Text, c.DangerFill, "Text on DangerFill");
        AtLeast(3, c.Danger, c.DangerFill, "Danger glyph on DangerFill");
        AtLeast(3, c.Warning, c.WarningFill, "Warning glyph on WarningFill");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AccentRolesPassWhateverTheAccent(bool light, string accent)
    {
        var c = ThemeColours.For(light, Accents[accent]);

        AtLeast(4.5, c.OnAccent, c.Accent, "OnAccent on Accent");

        foreach (var surface in new[] { c.Surface, c.Raised, c.Field, c.Flyout })
        {
            AtLeast(4.5, c.AccentText, surface, "AccentText");
        }

        foreach (var surface in new[] { c.Surface, c.Raised, c.Field })
        {
            AtLeast(3, c.Accent, surface, "Accent as a boundary");
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheStrokeThatIdentifiesAControlIsThreeToOne(bool light, string accent)
    {
        var c = ThemeColours.For(light, Accents[accent]);

        foreach (var surface in new[] { c.Surface, c.Raised, c.Field, c.Flyout })
        {
            AtLeast(3, c.StrongStroke, surface, "StrongStroke");
        }
    }

    [Fact]
    public void AnAccentThatAlreadyPassesIsLeftExactlyAsWindowsGaveIt()
    {
        var c = ThemeColours.For(light: true, AccentPalette.Default);

        Assert.Equal(AccentPalette.Default.Dark1, c.Accent);
        Assert.Equal(AccentPalette.Default.Dark2, c.AccentText);
    }

    [Fact]
    public void APaleAccentIsDarkenedForWhiteTextInTheLightTheme()
    {
        var pale = AccentPalette.FromBase(Rgb.Parse("#FFF100"));
        var c = ThemeColours.For(light: true, pale);

        Assert.NotEqual(pale.Dark1, c.Accent);
        Assert.True(c.Accent.Luminance < pale.Dark1.Luminance);
    }

    [Fact]
    public void ContrastMatchesTheWCAGReferenceValues()
    {
        Assert.Equal(21, SystemTheme.Contrast(Rgb.Parse("#000000"), Rgb.Parse("#FFFFFF")), 3);
        Assert.Equal(1, SystemTheme.Contrast(Rgb.Parse("#777777"), Rgb.Parse("#777777")), 3);

        // #767676 on white is the classic "just passes" grey.
        Assert.Equal(4.54, SystemTheme.Contrast(Rgb.Parse("#767676"), Rgb.Parse("#FFFFFF")), 2);
    }

    [Fact]
    public void TheRegistryPaletteIsReadLightestFirstAndIgnoresTheEighthEntry()
    {
        var palette = SystemTheme.ParsePalette(Bytes(
            "F0C0F400DB9EE500B763CB00A94DC1008E3AA70069278200400E590088179800"));

        Assert.NotNull(palette);
        Assert.Equal(Rgb.Parse("#F0C0F4"), palette.Light3);
        Assert.Equal(Rgb.Parse("#A94DC1"), palette.Base);
        Assert.Equal(Rgb.Parse("#400E59"), palette.Dark3);
    }

    [Fact]
    public void ATruncatedOrMissingPaletteReadsAsNone()
    {
        Assert.Null(SystemTheme.ParsePalette(null));
        Assert.Null(SystemTheme.ParsePalette(new byte[12]));
    }

    [Fact]
    public void DWMColoursAreStoredABGR()
    {
        Assert.Equal(Rgb.Parse("#680081"), SystemTheme.FromAbgr(0xFF810068));
    }

    private static void AtLeast(double minimum, Rgb foreground, Rgb background, string what)
    {
        var ratio = SystemTheme.Contrast(foreground, background);
        Assert.True(
            ratio >= minimum,
            $"{what}: {foreground} on {background} is {ratio:0.00}:1, needs {minimum}:1");
    }

    private static byte[] Bytes(string hex) => Convert.FromHexString(hex);
}
