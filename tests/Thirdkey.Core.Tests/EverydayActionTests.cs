using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Tests;

/// <summary>The window, keyboard, web and wallpaper actions, and folders allowed beyond the profile.</summary>
public sealed class EverydayActionTests
{
    private const string D = "D:\\";

    private static DraftCompilation Compile(params DraftStep[] steps) =>
        CatalogTests.Compile(CatalogTests.DraftOf(steps));

    private static CatalogStep Step(string id, params (string Name, string Value)[] values) =>
        new(id, values.ToDictionary(v => v.Name, v => v.Value));

    private static CatalogStep Press(string keys) => Step("press_keys", ("keys", keys));

    private static DraftCompilation CompileWithFolder(string folder, params DraftStep[] steps) =>
        DraftCompiler.Compile(CatalogTests.DraftOf(steps), new CompileOptions
        {
            Policy = PolicyOptions.Default with
            {
                AllowedRoots = [@"C:\Users\test"],
                AddedFolders = new AllowedFolderList([folder]),
            },
        });

    // ------------------------------- keys -------------------------------

    [Theory]
    [InlineData("shift+ctrl+t", "CTRL+SHIFT+T")]
    [InlineData("ENTER", "ENTER")]
    [InlineData("WIN+LEFT", "WIN+LEFT")]
    public void KeysAreReadInAnyOrderAndWrittenInOne(string given, string expected) =>
        Assert.Equal(expected, KeyPress.Format(KeyPress.Parse(given)!));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("CTRL+")]
    [InlineData("CTRL+NOPE")]
    public void KeysThatDoNotExistAreNotRead(string? given) => Assert.Null(KeyPress.Parse(given));

    [Theory]
    [InlineData("CTRL")]
    [InlineData("A+B")]
    [InlineData("CTRL+ALT+SHIFT+ESC")]
    [InlineData("WIN+L")]
    [InlineData("CTRL+ALT+DELETE")]
    [InlineData("nonsense")]
    public void KeysThatCannotBePressedAreRefusedUnderTheField(string keys)
    {
        var error = Assert.Single(Compile(Press(keys)).Errors);
        Assert.Equal((0, "keys"), (error.Step, error.Field));
    }

    [Fact]
    public void AStepCannotPressItsOwnHotkey()
    {
        var draft = CatalogTests.DraftOf(Press("CTRL+ALT+K")) with { Hotkey = [KeyName.Alt, KeyName.K, KeyName.Ctrl] };

        Assert.Contains("own hotkey", Assert.Single(CatalogTests.Compile(draft).Errors).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("WIN+R")]
    [InlineData("WIN+S")]
    [InlineData("CTRL+ESC")]
    public void NothingCanBeTypedAfterOpeningABoxThatRunsText(string opener)
    {
        DraftStep[] inputs =
            [Step("type_text", ("line", "calc")), Press("ENTER"), Step("paste_snippet", ("text", "calc"))];

        foreach (var input in inputs)
        {
            Assert.Equal(2, Assert.Single(Compile(Press(opener), Step("wait", ("seconds", "1")), input).Errors).Step);

            // The other way round is fine, and so is opening the box and nothing more.
            Assert.True(Compile(input, Press(opener)).CanSave);
        }

        Assert.True(Compile(Press(opener), Press("ALT+TAB")).CanSave);
    }

    // ------------------------------- text -------------------------------

    [Theory]
    [InlineData("two\nlines")]
    [InlineData("tab\there")]
    public void TypedTextIsOneLine(string text) =>
        Assert.Equal("line", Assert.Single(Compile(Step("type_text", ("line", text))).Errors).Field);

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void TypedTextHasALimit(int length, bool accepted) =>
        Assert.Equal(accepted, Compile(Step("type_text", ("line", new string('a', length)))).CanSave);

    // ------------------------------- windows -------------------------------

    [Fact]
    public void AWindowStaysOnItsScreenUnlessAnotherIsChosen()
    {
        var same = Compile(Step("snap_window", ("app", "notepad"), ("position", "top_right_quarter"), ("monitor", "same")));
        var other = Compile(Step("snap_window", ("app", "notepad"), ("position", "maximized"), ("monitor", "secondary")));

        var stays = Assert.IsType<MoveWindowAction>(Assert.Single(same.Plan!.Actions));
        var moves = Assert.IsType<MoveWindowAction>(Assert.Single(other.Plan!.Actions));

        Assert.Equal((WindowPosition.TopRightQuarter, null), (stays.Position, stays.Monitor));
        Assert.Equal((WindowPosition.Maximized, "secondary"), (moves.Position, moves.Monitor));
        Assert.Equal("Move Notepad to the top right corner", same.Steps[0].Summary);
        Assert.Equal("Make Notepad fill the second screen", other.Steps[0].Summary);
    }

    [Fact]
    public void EveryPositionTheEngineHasIsOffered() =>
        Assert.Equal(
            Enum.GetValues<WindowPosition>().Select(p => WireName.Of(p)).Order(StringComparer.Ordinal),
            ActionCatalog.Find("snap_window")!.Fields.Single(f => f.Name == "position")
                .Options.Select(o => o.Value).Order(StringComparer.Ordinal));

    // ------------------------------- web -------------------------------

    [Fact]
    public void AWebsiteOpensInTheDefaultBrowserUnlessOneIsChosen()
    {
        var left = Compile(Step("open_website", ("url", "https://example.com")));
        var chosen = Compile(Step("open_website", ("url", "https://example.com"), ("browser", "firefox")));

        Assert.IsType<OpenUrlAction>(Assert.Single(left.Plan!.Actions));
        Assert.IsType<LaunchProcessAction>(Assert.Single(chosen.Plan!.Actions));
    }

    [Theory]
    [InlineData("https://example.com/a?b=c#d", true)]
    [InlineData("HTTP://example.com", true)]
    [InlineData("https://${host}/", true)]
    [InlineData("file:///C:/Windows/System32/cmd.exe", false)]
    [InlineData("ms-settings:display", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https:example.com", false)]
    [InlineData("https://example.com/a b", false)]
    [InlineData("example.com", false)]
    [InlineData("", false)]
    public void APlanMayOnlyOpenWebAddresses(string url, bool accepted) =>
        Assert.Equal(accepted, IsValid(new OpenUrlAction { Url = url }));

    [Fact]
    public void AQuoteInAnAddressCannotEndTheBrowsersArgument()
    {
        Assert.True(WebAddress.TryRead("https://example.com/\"--flag", out var address));
        Assert.DoesNotContain('"', address);
    }

    // ------------------------------- wallpaper -------------------------------

    [Theory]
    [InlineData(@"C:\Users\test\Pictures\a.JPG", true)]
    [InlineData(@"C:\Users\test\Pictures\a.exe", false)]
    [InlineData(@"C:\Users\test\Pictures\a", false)]
    [InlineData(@"C:\Windows\Web\a.jpg", false)]
    public void ABackgroundIsAPictureInAnAllowedFolder(string path, bool accepted)
    {
        Assert.Equal(accepted, IsValid(new SetWallpaperAction { Path = path }));

        var compiled = Compile(Step("change_wallpaper", ("picture", path)));
        Assert.Equal(accepted, compiled.CanSave);

        if (!accepted)
        {
            Assert.Equal("picture", Assert.Single(compiled.Errors).Field);
        }
    }

    private static bool IsValid(HotkeyAction action) => PolicyValidator.Validate(
        new Automation
        {
            Name = "Test",
            Trigger = new Trigger { Keys = [KeyName.Ctrl, KeyName.Alt, KeyName.K] },
            Variables = [new() { Name = "host", Type = VariableType.Text }],
            Actions =
            [
                new ShowInputAction { Id = "ask", Prompt = "Host?", Into = "host" },
                action with { Id = "s1" },
            ],
        },
        PolicyOptions.Default with { AllowedRoots = [@"C:\Users\test"] }).IsValid;

    // ------------------------------- other folders -------------------------------

    private static readonly string[] Protected =
        [@"C:\Windows", @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData", @"C:\Users"];

    [Theory]
    [InlineData(@"D:\")]
    [InlineData(@"D:\Photos")]
    [InlineData(@"C:\Work")]
    [InlineData(@"C:\Windows.old files")]
    public void AnOrdinaryFolderOrDriveMayBeAllowed(string folder) =>
        Assert.Null(AllowedFolderRules.Refuse(folder, Protected));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Photos")]
    [InlineData("D:")]
    [InlineData(@"D:\..")]
    [InlineData(@"D:\${folder}")]
    [InlineData(@"D:\a:stream")]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Work\..\Windows\System32")]
    [InlineData(@"c:/program files/App")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\Users\someone-else")]
    [InlineData(@"\\server\share")]
    [InlineData(@"//server/share")]
    [InlineData(@"\\?\C:\Windows")]
    public void AFolderThatReachesWindowsProgramsOrTheNetworkIsRefused(string? folder) =>
        Assert.NotNull(AllowedFolderRules.Refuse(folder, Protected));

    [Theory]
    [InlineData("d:/", @"d:\")]
    [InlineData(@"D:\Photos\", @"D:\Photos")]
    public void AFolderIsStoredOneWay(string given, string expected) =>
        Assert.Equal(expected, AllowedFolderRules.Clean(given));

    [Fact]
    public void AnAllowedDriveCanBeUsedInEveryPathField()
    {
        DraftStep[] steps =
        [
            Step("open_folder", ("folder", @"D:\Photos")),
            Step("change_wallpaper", ("picture", @"D:\Photos\a.jpg")),
            Step("open_app_with_path", ("app", "vscode"), ("path", @"D:\Code"), ("waitUntilReady", "false")),
        ];

        Assert.Equal([0, 1, 2], Compile(steps).Errors.Select(e => e.Step!.Value).Distinct());

        var allowed = CompileWithFolder(D, steps);
        Assert.True(allowed.CanSave, string.Join("\n", allowed.Errors));
        Assert.False(CompileWithFolder(@"D:\Photos", Step("open_folder", ("folder", @"D:\Photos2"))).CanSave);
    }

    [Fact]
    public void AnAllowedFolderDoesNotLetAPlanStartProgramsFromIt()
    {
        var policy = PolicyOptions.Default with
        {
            AllowedRoots = [@"C:\Users\test"],
            AddedFolders = new AllowedFolderList([D]),
        };

        ValidationResult Check(string path) => PolicyValidator.Validate(
            new Automation
            {
                Name = "Test",
                Trigger = new Trigger { Keys = [KeyName.Ctrl, KeyName.Alt, KeyName.K] },
                Actions = [new LaunchProcessAction { Id = "s1", Path = path }],
            },
            policy);

        Assert.True(Check(@"C:\Users\test\tool.exe").IsValid);
        Assert.False(Check(@"D:\tool.exe").IsValid);
    }

    // ------------------------------- examples -------------------------------

    [Fact]
    public void EveryExampleOpensAsFormsAndLacksOnlyWhatItAsksFor()
    {
        foreach (var (description, draft) in Examples.All(@"C:\Users\test"))
        {
            Assert.NotEmpty(description);
            Assert.All(draft.Steps, s => Assert.IsType<CatalogStep>(s));
            Assert.InRange(draft.Steps.Count, 1, BuilderSettings.DefaultMaxSteps);

            // Chosen by the person, so an example can never take a key from another app.
            Assert.Empty(draft.Hotkey);

            var fields = CatalogTests.Compile(draft).Errors.Select(e => e.Field).ToList();
            Assert.Equal(draft.Name == "Open a website" ? ["hotkey", "url"] : ["hotkey"], fields);
        }
    }

    [Fact]
    public void ExampleNamesAreDistinct()
    {
        var names = Examples.All("C:\\Users\\test\\").Select(e => e.Draft.Name).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }
}
