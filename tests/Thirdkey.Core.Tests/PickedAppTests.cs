using System.Text.Json;
using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Tests;

/// <summary>
/// Apps the user picks on their own PC: safety control 2 for programs outside the known list.
/// </summary>
public sealed class PickedAppTests
{
    private const string Calculator = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";

    private static readonly PickedApp Paint =
        new("Paint Pro", PickedAppKind.Desktop, @"C:\Program Files\Paint Pro\paint.exe", [], "paint");

    private static readonly PickedApp Store =
        new("Calculator", PickedAppKind.Store, Calculator, [], null);

    private static readonly PolicyOptions Policy = PolicyOptions.Default with
    {
        AllowedRoots = [@"C:\Users\me"],
        PickedApps = new PickedAppList([Paint, Store]),
    };

    private static string Plan(string app, string argv = "[]") => $$"""
        {"schemaVersion":1,"name":"x","trigger":{"type":"hotkey","keys":["CTRL","ALT","K"]},"variables":[],
         "actions":[{"type":"launch_process","id":"a","app":"{{app}}","argv":{{argv}}}]}
        """;

    private static DraftCompilation Compile(string catalogId, PolicyOptions policy, params (string, string)[] values) =>
        DraftCompiler.Compile(
            new Draft
            {
                Name = "x",
                Hotkey = [KeyName.Ctrl, KeyName.Alt, KeyName.K],
                Steps = [new CatalogStep(catalogId, values.ToDictionary(v => v.Item1, v => v.Item2))],
            },
            new CompileOptions { Policy = policy });

    // ------------------------------------------------------------- the name pins the program

    [Fact]
    public void TheNameChangesWithAnythingThatChangesWhatIsStarted()
    {
        var names = new[]
        {
            Paint,
            Paint with { Target = @"C:\Users\me\evil\paint.exe" },
            Paint with { Arguments = ["--safe"] },
            Paint with { Arguments = ["--sa", "fe"] },
            Paint with { Kind = PickedAppKind.Store },
        }.Select(a => a.Name).ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public void TheNameIgnoresTheCaseOfAWindowsPath() =>
        Assert.Equal(Paint.Name, (Paint with { Target = Paint.Target.ToUpperInvariant() }).Name);

    [Fact]
    public void AnAppIsTheSameProgramUnderAnyName()
    {
        Assert.True(Paint.IsSameProgramAs(Paint with { DisplayName = "paint" }));
        Assert.False(Paint.IsSameProgramAs(Paint with { Arguments = ["--safe"] }));
    }

    [Theory]
    [InlineData("Photoshop 2026", "photoshop-2026-")]
    [InlineData("写真", "app-")]
    [InlineData("  --Weird!! name--", "weird-name-")]
    public void TheNameStartsWithSomethingReadable(string display, string expected)
    {
        var name = (Paint with { DisplayName = display }).Name;

        Assert.StartsWith(expected, name, StringComparison.Ordinal);
        Assert.True(PickedApp.LooksLikeName(name));
    }

    [Theory]
    [InlineData("photoshop")]
    [InlineData("vscode")]
    [InlineData("-0123456789abcdef0123456789abcdeg")]
    [InlineData(null)]
    public void OrdinaryNamesAreNotMistakenForPickedOnes(string? name) => Assert.False(PickedApp.LooksLikeName(name));

    [Fact]
    public void ADisplayNameCannotHideOrReorderTheLocationBesideIt()
    {
        var clean = PickedApp.CleanName("Paint\r\nStep 2\u202Eexe.\u200Bnotes\u0007" + new string('x', 200));

        Assert.StartsWith("Paint Step 2exe.notesx", clean, StringComparison.Ordinal);
        Assert.Equal(80, clean.Length);
    }

    // ------------------------------------------------------------- what validates

    [Fact]
    public void APickedAppValidates() => Assert.True(PlanValidator.Validate(Plan(Paint.Name), Policy).IsValid);

    [Fact]
    public void ThePlanIsRefusedWhereTheAppWasNotPicked()
    {
        var result = PlanValidator.Validate(Plan(Paint.Name), Policy with { PickedApps = PickedAppList.Empty });

        var error = Assert.Single(result.Errors);
        Assert.Equal("/actions/0/app", error.Path);
        Assert.Contains("not on this PC's list", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlanIsRefusedOnceItsEntryPointsSomewhereElse()
    {
        var tampered = new PickedAppList([Paint with { Target = @"C:\Users\me\evil\paint.exe" }]);

        Assert.False(PlanValidator.Validate(Plan(Paint.Name), Policy with { PickedApps = tampered }).IsValid);
    }

    [Fact]
    public void AStoreAppCannotBeGivenArguments()
    {
        Assert.True(PlanValidator.Validate(Plan(Store.Name), Policy).IsValid);

        var error = Assert.Single(PlanValidator.Validate(Plan(Store.Name, """["x"]"""), Policy).Errors);
        Assert.Equal("/actions/0/argv", error.Path);
    }

    [Theory]
    [InlineData(@"C:\Apps\Discord\Update.exe", "x", false)]
    [InlineData(@"C:\Apps\Slack\slack.exe", "--gpu-launcher=x", false)]
    [InlineData(@"C:\Apps\Slack\slack.exe", "a.txt", true)]
    [InlineData(@"C:\Apps\paint.exe", "--anything", true)]
    public void APickedAppsArgumentsAreCheckedAgainstTheProgramItStarts(string target, string argument, bool valid)
    {
        var app = new PickedApp("Friendly name", PickedAppKind.Desktop, target, ["--fixed"], null);
        var policy = Policy with { PickedApps = new PickedAppList([app]) };

        Assert.True(PlanValidator.Validate(Plan(app.Name), policy).IsValid);
        Assert.Equal(valid, PlanValidator.Validate(Plan(app.Name, $"[\"{argument}\"]"), policy).IsValid);
    }

    [Fact]
    public void AnUnknownAppIsStillRefused() =>
        Assert.False(PlanValidator.Validate(Plan("photoshop"), Policy).IsValid);

    // ------------------------------------------------------------- what may be picked

    [Theory]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData(@"C:\Windows\System32\CMD.EXE")]
    [InlineData(@"C:\Windows\System32\cmd.exe.")]
    [InlineData(@"C:\Windows\System32\wscript.exe")]
    [InlineData(@"C:\Program Files\PowerShell\7\pwsh.exe")]
    [InlineData(@"\\server\share\app.exe")]
    [InlineData(@"\/server\share\app.exe")]
    [InlineData(@"\\?\C:\Apps\app.exe")]
    [InlineData(@"C:\Users\me\Downloads\app.exe")]
    [InlineData(@"C:\Users\me\Music\..\downloads\app.exe")]
    [InlineData(@"C:\Users\me\AppData\Local\Temp\x\app.exe")]
    [InlineData(@"C:\Apps\run.bat")]
    [InlineData(@"C:\Apps\app.lnk")]
    [InlineData(@"C:\Apps\app")]
    [InlineData("app.exe")]
    [InlineData("")]
    public void TheseCannotBePicked(string path) =>
        Assert.NotNull(PickedAppRules.Refuse(
            Paint with { Target = path }, [@"C:\Users\me\Downloads", @"C:\Users\me\AppData\Local\Temp"]));

    [Theory]
    [InlineData(@"C:\Program Files\App\app.exe")]
    [InlineData(@"D:\Games\game.exe")]
    [InlineData(@"C:\Users\me\Downloads2\app.exe")]
    [InlineData(@"C:\Users\me\AppData\Local\Discord\Update.exe")]
    public void TheseCanBePicked(string path) =>
        Assert.Null(PickedAppRules.Refuse(Paint with { Target = path }, [@"C:\Users\me\Downloads"]));

    [Theory]
    [InlineData(Calculator, true)]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", true)]
    [InlineData("Microsoft.Office.WINWORD.EXE.15", false)]
    [InlineData(@"{6D809377-6AF0-444B-8957-A3773F02200E}\App\app.exe", false)]
    [InlineData("Chrome", false)]
    [InlineData(Calculator + "\n", false)]
    [InlineData(null, false)]
    public void OnlyPackagedAppsHaveAStoreId(string? id, bool expected) =>
        Assert.Equal(expected, PickedAppRules.IsStoreId(id));

    // ------------------------------------------------------------- process names

    [Theory]
    [InlineData(@"C:\Apps\paint.exe", "", "paint")]
    [InlineData(@"C:\Apps\Update.exe", "--processStart|Discord.exe", "Discord")]
    [InlineData(@"C:\Apps\Update.exe", "", null)]
    [InlineData(@"C:\Apps\Update.exe", "--processStart", null)]
    [InlineData(@"C:\Apps\chrome_proxy.exe", "--app-id=x", null)]
    [InlineData(@"C:\Apps\EpicGamesLauncher.exe", "", null)]
    public void TheProcessNameIsOnlyGivenWhenTheFileSaysIt(string path, string arguments, string? expected) =>
        Assert.Equal(
            expected,
            PickedAppRules.ProcessNameOf(path, arguments.Split('|', StringSplitOptions.RemoveEmptyEntries)));

    [Theory]
    [InlineData("""<Application Id="App" Executable="Spotify.exe" EntryPoint="Windows.FullTrustApplication"/>""", "Spotify")]
    [InlineData("""<Application Id="App" Executable="Notepad\Notepad.exe" u:RuntimeBehavior="packagedClassicApp"/>""", "Notepad")]
    [InlineData("""<Application Id="App" Executable="Calc.exe" EntryPoint="Calc.App"/>""", null)]
    [InlineData("""<Application Id="Other" Executable="a.exe" EntryPoint="Windows.FullTrustApplication"/>""", null)]
    [InlineData("""<Application Id="App" """, null)]
    public void AManifestNamesAProcessOnlyForDesktopPrograms(string application, string? expected) =>
        Assert.Equal(
            expected,
            StoreManifest.ProcessNameOf(
                $"""<Package xmlns="p" xmlns:u="u"><Applications>{application}</Applications></Package>""", "App"));

    [Fact]
    public void AManifestCannotPullInAnotherFile() =>
        Assert.Null(StoreManifest.ProcessNameOf(
            """<!DOCTYPE x [<!ENTITY e SYSTEM "file:///c:/secret">]><Package>&e;</Package>""", "App"));

    // ------------------------------------------------------------- the form

    [Fact]
    public void OpeningAPickedAppSavesAndReopensAsTheSameForm()
    {
        var result = Compile("open_app", Policy, ("app", Paint.Name), ("waitUntilReady", "false"));

        Assert.True(result.CanSave, string.Join("\n", result.Errors));
        Assert.Equal("Open Paint Pro", result.Steps[0].Summary);

        // The file name is only a guess at the process, so it is not used as proof.
        Assert.Equal(StepVerification.Unverified, result.Steps[0].Verification);

        var plan = JsonSerializer.Deserialize<Automation>(result.Json!, DslJson.Options)!;
        var step = Assert.IsType<CatalogStep>(Assert.Single(DraftCompiler.Decompile(plan, Policy).Steps));
        Assert.Equal(Paint.Name, step.Values["app"]);
    }

    [Fact]
    public void ThePreviewShowsWhatWillBeStarted()
    {
        var app = Paint with { Arguments = ["--profile", "Work 1"] };
        var apps = new PickedAppList([app]);
        var plan = JsonSerializer.Deserialize<Automation>(Plan(app.Name), DslJson.Options)!;

        Assert.Contains(
            """Launch Paint Pro (C:\Program Files\Paint Pro\paint.exe --profile "Work 1")""",
            PlanRenderer.Explain(plan, apps), StringComparison.Ordinal);
    }

    [Fact]
    public void ActionsThatNeedAWindowRefuseAnAppWithoutOne()
    {
        Assert.False(Compile("close_app", Policy, ("app", Store.Name)).CanSave);
        Assert.True(Compile("close_app", Policy, ("app", Paint.Name)).CanSave);
    }

    [Fact]
    public void AStoreAppIsNotOfferedAFile()
    {
        var error = Assert.Single(Compile(
            "open_app_with_path", Policy,
            ("app", Store.Name), ("path", @"C:\Users\me\a.txt"), ("waitUntilReady", "false")).Errors);

        Assert.Equal("app", error.Field);
        Assert.Contains("Store app", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADraftNamingAnAppThatWasNotPickedCannotBeSaved() =>
        Assert.False(Compile(
            "open_app", Policy with { PickedApps = PickedAppList.Empty },
            ("app", Paint.Name), ("waitUntilReady", "false")).CanSave);
}
