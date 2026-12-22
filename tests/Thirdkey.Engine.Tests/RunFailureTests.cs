using System.Text.Json;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Engine.Execution;

namespace Thirdkey.Engine.Tests;

/// <summary>
/// What a person is told when a hotkey does not finish.
/// </summary>
/// <remarks>
/// Each case runs the real executor, so a change to what it reports shows up here rather than as a
/// developer's sentence in someone's notification.
/// </remarks>
public sealed class RunFailureTests
{
    private static Automation Plan(string actions, string variables = "") =>
        JsonSerializer.Deserialize<Automation>(
            $$"""
            {
              "schemaVersion": 1, "name": "T",
              "trigger": { "type": "hotkey", "keys": ["CTRL","ALT","P"] },
              "variables": [{{variables}}], "actions": [{{actions}}]
            }
            """,
            DslJson.Options)!;

    private static async Task<(ExecutionResult Result, RunFailure.Watcher Watcher)> Run(
        FakeDesktop desktop, Automation plan, ExecutionLimits? limits = null, CancellationToken token = default)
    {
        var watcher = new RunFailure.Watcher(plan);
        var executor = new PlanExecutor(desktop, new PathGuard([@"C:\Users\test"]), limits);
        return (await executor.RunAsync(plan, watcher, token), watcher);
    }

    [Fact]
    public async Task AMissingAppIsNamedByItsStep()
    {
        var (result, watcher) = await Run(new FakeDesktop(), Plan("""
            { "type": "wait", "id": "s1", "durationMs": 1 },
            { "type": "launch_process", "id": "s2", "app": "spotify" }
            """));

        Assert.False(result.Succeeded);
        Assert.False(watcher.EndedByPerson);

        var failure = watcher.Failure();
        Assert.Equal(1, failure.Step!.Index);
        Assert.Equal("The app isn't installed, or couldn't be found.", failure.Reason);
        Assert.StartsWith("Step 2, ", failure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWindowThatIsNotOpenIsSaidPlainly()
    {
        var (_, watcher) = await Run(new FakeDesktop(), Plan("""
            { "type": "focus_window", "id": "s1", "selector": { "processName": "notepad" } }
            """));

        Assert.Equal("It isn't open, so there was no window to use.", watcher.Failure().Reason);
    }

    [Fact]
    public async Task AFailedCheckDoesNotShowTheEnginesWording()
    {
        var desktop = new FakeDesktop { InstalledApps = { ["vscode"] = @"C:\Code.exe" } };

        var (_, watcher) = await Run(desktop, Plan("""
            { "type": "launch_process", "id": "s1", "app": "vscode",
              "expect": { "type": "window_exists", "selector": { "processName": "Code" }, "withinMs": 50 } }
            """));

        Assert.Equal("Its window didn't appear in time.", watcher.Failure().Reason);
    }

    [Fact]
    public async Task AWaitThatRunsOutIsSaidPlainly()
    {
        var (_, watcher) = await Run(new FakeDesktop(), Plan("""
            { "type": "wait_for_window", "id": "s1", "selector": { "processName": "Code" }, "timeoutMs": 50 }
            """));

        Assert.Equal("The window didn't appear in time.", watcher.Failure().Reason);
    }

    [Fact]
    public async Task AStepSetToKeepGoingIsNotBlamed()
    {
        var (_, watcher) = await Run(new FakeDesktop(), Plan("""
            { "type": "focus_window", "id": "s1", "selector": { "processName": "a" }, "onError": "continue" },
            { "type": "launch_process", "id": "s2", "app": "spotify" }
            """));

        Assert.Equal(1, watcher.Failure().Step!.Index);
    }

    [Fact]
    public async Task HittingTheStepCapDoesNotBlameAStepThatWasAllowedToFail()
    {
        var (result, watcher) = await Run(
            new FakeDesktop(),
            Plan("""
                { "type": "focus_window", "id": "s1", "selector": { "processName": "a" }, "onError": "continue" },
                { "type": "wait", "id": "s2", "durationMs": 1 }
                """),
            new ExecutionLimits { MaxSteps = 1 });

        Assert.False(result.Succeeded);
        Assert.Null(watcher.Failure().Step);
        Assert.Equal("It stopped before it finished.", watcher.Failure().Reason);
    }

    [Fact]
    public async Task AHandWrittenActionWithNoIdStillGetsAReason()
    {
        var (_, watcher) = await Run(new FakeDesktop(), Plan("""
            { "type": "launch_process", "app": "spotify" }
            """));

        Assert.Null(watcher.Failure().Step);
        Assert.NotEmpty(watcher.Failure().ToString());
    }

    [Fact]
    public async Task CancellingAQuestionIsNotAFailureToReport()
    {
        var (result, watcher) = await Run(
            new FakeDesktop { InputAnswer = null },
            Plan("""{ "type": "show_input", "id": "s1", "prompt": "What?", "into": "answer" }""",
                """{ "name": "answer", "type": "text" }"""));

        Assert.False(result.Succeeded);
        Assert.True(watcher.EndedByPerson);
    }

    [Fact]
    public async Task DecliningToCloseAnAppIsNotAFailureToReport()
    {
        var desktop = new FakeDesktop
        {
            ConfirmAnswer = false,
            RunningProcesses = { "notepad" },
            ProcessCounts = { ["notepad"] = 1 },
        };

        var (result, watcher) = await Run(desktop, Plan("""
            { "type": "terminate_process", "id": "s1", "processName": "notepad" }
            """));

        Assert.False(result.Succeeded);
        Assert.True(watcher.EndedByPerson);
    }

    [Fact]
    public async Task ThePanicKeyIsNotAFailureToReport()
    {
        using var panic = new CancellationTokenSource(50);

        var (result, watcher) = await Run(
            new FakeDesktop(), Plan("""{ "type": "wait", "id": "s1", "durationMs": 20000 }"""), token: panic.Token);

        Assert.False(result.Succeeded);
        Assert.True(watcher.EndedByPerson);
    }

    [Fact]
    public async Task ALongReasonIsShortened()
    {
        var (_, watcher) = await Run(new FakeDesktop(), Plan(
            $$"""{ "type": "abort", "id": "s1", "reason": "{{new string('x', 900)}}" }"""));

        Assert.True(watcher.Failure().Reason.Length <= 220);
    }

    [Fact]
    public async Task ClipboardTextNeverReachesTheMessage()
    {
        // Safety control 6. The message is on screen, where a log line is not.
        var (_, watcher) = await Run(
            new FakeDesktop { ClipboardText = "hunter2-secret" },
            Plan("""
                { "type": "get_clipboard", "id": "s1", "into": "clip" },
                { "type": "open_path", "id": "s2", "path": "${clip}" }
                """,
                """{ "name": "clip", "type": "text" }"""));

        Assert.DoesNotContain("hunter2", watcher.Failure().ToString(), StringComparison.Ordinal);
    }
}
