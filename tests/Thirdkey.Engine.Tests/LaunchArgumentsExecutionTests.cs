using System.Text.Json;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Engine.Execution;

namespace Thirdkey.Engine.Tests;

/// <summary>
/// The run-time half of the argument rules: values the validator could not see, and the program that
/// will really start.
/// </summary>
public sealed class LaunchArgumentsExecutionTests
{
    private static async Task<(ExecutionResult Log, FakeDesktop Desktop)> RunAsync(
        string app, string executable, string clipboard, string argv)
    {
        var desktop = new FakeDesktop
        {
            InstalledApps = { [app] = executable },
            ClipboardText = clipboard,
        };

        var plan = JsonSerializer.Deserialize<Automation>(
            $$"""
            {
              "schemaVersion": 1,
              "name": "T",
              "trigger": { "type": "hotkey", "keys": ["CTRL","ALT","P"] },
              "variables": [{ "name": "x", "type": "text" }],
              "actions": [
                { "type": "get_clipboard", "id": "a1", "into": "x" },
                { "type": "launch_process", "id": "a2", "app": "{{app}}", "argv": {{argv}} }
              ]
            }
            """,
            DslJson.Options)!;

        var log = await new PlanExecutor(desktop, new PathGuard([@"C:\Users\test"]))
            .RunAsync(plan, CancellationToken.None);

        return (log, desktop);
    }

    private static bool Launched(FakeDesktop desktop) =>
        desktop.Effects.Any(e => e.StartsWith("launch:", StringComparison.Ordinal));

    [Theory]
    [InlineData("chrome", @"C:\bin\chrome.exe", "--unlisted=x", """["${x}"]""")]
    [InlineData("terminal", @"C:\bin\wt.exe", @"C:\Users\test; other", """["-d", "${x}"]""")]
    [InlineData("explorer", @"C:\bin\explorer.exe", @"C:\Users\test\setup.bat", """["${x}"]""")]
    // The name is not one the rules know, but the program it resolves to is.
    [InlineData("alias", @"C:\bin\pwsh.exe", "anything", """["${x}"]""")]
    public async Task AnArgumentFromAVariableIsRefusedAndNotLogged(
        string app, string executable, string clipboard, string argv)
    {
        var (log, desktop) = await RunAsync(app, executable, clipboard, argv);

        Assert.False(log.Succeeded);
        Assert.False(Launched(desktop));
        Assert.Contains("Refused to launch", log.ToTranscript(), StringComparison.Ordinal);
        Assert.DoesNotContain(clipboard, log.ToTranscript(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("powershell", @"C:\bin\pwsh.exe", "[]")]
    [InlineData("terminal", @"C:\bin\wt.exe", "[]")]
    [InlineData("terminal", @"C:\bin\wt.exe", """["-d", "${x}"]""")]
    [InlineData("vscode", @"C:\bin\Code.exe", """["${x}"]""")]
    [InlineData("explorer", @"C:\bin\explorer.exe", """["${x}"]""")]
    public async Task PlainWindowsAndFoldersStillOpen(string app, string executable, string argv)
    {
        var (log, desktop) = await RunAsync(app, executable, @"C:\Users\test\Projects", argv);

        Assert.True(log.Succeeded, log.ToTranscript());
        Assert.True(Launched(desktop));
    }
}
