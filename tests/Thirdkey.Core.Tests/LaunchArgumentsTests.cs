using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Tests;

/// <summary>
/// "There is no shell action" has to hold for the programs a plan starts, not only for its actions.
/// </summary>
public sealed class LaunchArgumentsTests
{
    private const string Folder = @"C:\Users\test\Projects";

    private static bool Allowed(string program, params string[] argv) =>
        LaunchArguments.IsAllowed(program, argv, interpolated: true, out _);

    [Fact]
    public void EveryKnownAppStillOpensOnItsOwn()
    {
        Assert.All(AppRegistry.KnownApps, app => Assert.True(Allowed(app), app));
    }

    [Fact]
    public void NoKnownAppAcceptsAnUnlistedOption()
    {
        // Covers an app added to the registry later: with no entry here it would accept anything.
        Assert.All(AppRegistry.KnownApps, app => Assert.False(Allowed(app, "--not-a-listed-option"), app));
    }

    [Theory]
    [InlineData("powershell")]
    [InlineData("PowerShell")]
    [InlineData(@"C:\Users\test\tools\pwsh.exe")]
    [InlineData(@"C:\Users\test\tools\PWSH.EXE")]
    [InlineData(@"C:\Users\test\tools\pwsh")]           // Windows adds the .exe
    [InlineData(@"C:\Users\test\tools\pwsh.exe. ")]     // Windows drops the dot and space
    [InlineData("C:/Users/test/tools/cmd.exe")]
    [InlineData(@"C:\Users\test\tools\wscript.exe")]
    [InlineData(@"C:\Users\test\tools\python3.12.exe")]
    [InlineData(@"C:\Users\test\tools\build.bat")]
    [InlineData(@"C:\Users\test\tools\build.CMD")]
    [InlineData(@"C:\Users\test\tools\POWERS~1.EXE")]
    [InlineData(@"C:\Users\test\tools\wt.exe")]
    public void ShellsAndScriptHostsOpenButTakeNoArguments(string program)
    {
        Assert.True(Allowed(program));
        Assert.False(Allowed(program, "anything"));
        Assert.False(Allowed(program, ""));
    }

    [Theory]
    [InlineData(true, "-d", Folder)]
    [InlineData(true, "--startingDirectory", Folder)]
    [InlineData(false, Folder)]
    [InlineData(false, "-d", Folder + "; other")]
    [InlineData(false, "-d", Folder, "other")]
    [InlineData(false, "-d", "relative")]
    [InlineData(false, "new-tab", Folder)]
    public void TheTerminalTakesOnlyAStartingFolder(bool allowed, params string[] argv)
    {
        Assert.Equal(allowed, Allowed("terminal", argv));
    }

    [Theory]
    [InlineData(true, Folder)]
    [InlineData(true, @"C:\Users\test\notes, old.txt")]
    [InlineData(true, @"/select,C:\Users\test\setup.exe")]
    [InlineData(true, "/select,", @"C:\Users\test\setup.exe")]
    [InlineData(false, @"C:\Users\test\setup.exe")]
    [InlineData(false, @"C:\Users\test\setup.bat ")]
    [InlineData(false, @"C:\Users\test,C:\Users\test\setup.bat")]
    [InlineData(false, @"C:\Users\test\setup.bat,x")]
    [InlineData(false, @"/select,C:\Users\test,C:\Users\test\setup.bat")]
    [InlineData(false, @"/root,C:\Users\test")]
    [InlineData(false, "shell:AppsFolder")]
    [InlineData(false, Folder, Folder)]
    public void FileExplorerOpensFoldersAndDocumentsButNotPrograms(bool allowed, params string[] argv)
    {
        Assert.Equal(allowed, Allowed("explorer", argv));
        Assert.Equal(allowed, Allowed(@"C:\Windows\explorer.exe", argv));
    }

    [Theory]
    [InlineData(true, "chrome", "https://example.com/?a=1;b", "--new-window")]
    [InlineData(true, "chrome", "--profile-directory=Profile 1", "--app=https://example.com")]
    [InlineData(true, "firefox", "-private-window", "https://example.com")]
    [InlineData(true, "vscode", "--goto", Folder + @"\a.cs:12")]
    [InlineData(true, "notepad", @"C:\Users\test\notes.txt")]
    [InlineData(true, "spotify", "spotify:playlist:abc")]
    [InlineData(false, "chrome", "https://example.com", "--unlisted=x")]
    [InlineData(false, "chrome", " --unlisted=x")]
    [InlineData(false, "edge", "/unlisted=x")]
    [InlineData(false, "chrome", "--new-window=x")]
    [InlineData(false, "vscode", "--unlisted")]
    [InlineData(false, "slack", "--new-window")]
    [InlineData(false, @"C:\Users\test\AppData\Local\Programs\Microsoft VS Code\Code.exe", "--unlisted")]
    public void KnownAppsTakeOrdinaryArgumentsAndListedOptions(
        bool allowed, string program, params string[] argv)
    {
        Assert.Equal(allowed, Allowed(program, argv));
    }

    [Fact]
    public void AnUnlistedProgramKeepsItsArguments()
    {
        Assert.True(Allowed(@"C:\Users\test\tools\mytool.exe", "--flag", "value with spaces"));
    }

    [Fact]
    public void VariablesAreLeftForTheRunTimeCheckOnlyWhereTheyDecideTheAnswer()
    {
        static bool Before(string app, params string[] argv) =>
            LaunchArguments.IsAllowed(app, argv, interpolated: false, out _);

        Assert.True(Before("vscode", "${chosen}"));
        Assert.True(Before("explorer", "${chosen}"));
        Assert.True(Before("terminal", "-d", "${folder}"));

        Assert.False(Before("powershell", "${chosen}"));
        Assert.False(Before("chrome", "--unlisted=${chosen}"));
        Assert.False(Before("terminal", "-d", "${folder}; other"));

        // At run time a leftover "${" is just text, and not a path.
        Assert.False(Allowed("terminal", "-d", "${folder}"));
    }

    [Fact]
    public void ARefusalNeverQuotesTheArgument()
    {
        foreach (var program in new[] { "powershell", "terminal", "explorer", "chrome", "slack" })
        {
            Assert.False(LaunchArguments.IsAllowed(
                program, ["--private-clipboard-text"], interpolated: true, out var reason));
            Assert.DoesNotContain("private-clipboard-text", reason, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheValidatorReportsItOnTheArguments()
    {
        var plan = new Automation
        {
            SchemaVersion = 1,
            Name = "T",
            Trigger = new Trigger { Keys = [KeyName.Ctrl, KeyName.Alt, KeyName.P] },
            Actions = [new LaunchProcessAction { App = "powershell", Argv = ["anything"] }],
        };

        var error = Assert.Single(PolicyValidator.Validate(plan).Errors);
        Assert.Equal("/actions/0/argv", error.Path);
    }

    [Theory]
    [InlineData("open_app_with_path", "path")]
    [InlineData("pick_project_and_open", "app")]
    public void TheBuilderShowsTheRefusalUnderAField(string action, string field)
    {
        var values = new Dictionary<string, string>(CatalogTests.Samples[action]) { ["app"] = "powershell" };
        var result = DraftCompiler.Compile(
            new Draft
            {
                Name = "T",
                Hotkey = CatalogTests.Chord,
                Steps = [new CatalogStep(action, values)],
            },
            new CompileOptions { Policy = CatalogTests.Policy });

        Assert.Equal((0, field), (Assert.Single(result.Errors).Step, result.Errors[0].Field));
    }
}
