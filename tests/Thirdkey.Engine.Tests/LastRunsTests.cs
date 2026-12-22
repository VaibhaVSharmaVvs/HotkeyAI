using System.Text.Json;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Engine.Execution;
using Thirdkey.Engine.Store;

namespace Thirdkey.Engine.Tests;

/// <summary>The record of each automation's last run, and that it outlives the app.</summary>
public sealed class LastRunsTests : IDisposable
{
    private readonly string directory =
        Path.Combine(Path.GetTempPath(), "thirdkey-runs-" + Guid.NewGuid().ToString("N")[..8]);

    private readonly List<string> logged = [];
    private readonly FakeDesktop desktop = new();

    private string File => Path.Combine(directory, "runs.json");

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>As after a restart: everything it knows comes from the file.</summary>
    private LastRuns Start(out AutomationRunner runner)
    {
        runner = new AutomationRunner(
            new PlanExecutor(desktop, new PathGuard([@"C:\Users\test"])), _ => { }, _ => { });
        return new LastRuns(runner, new JsonLastRunStorage(File, logged.Add));
    }

    private LastRuns Start() => Start(out _);

    private static Automation Plan(params string[] actions) =>
        JsonSerializer.Deserialize<Automation>(
            $$"""
            {
              "schemaVersion": 1, "name": "T",
              "trigger": { "type": "hotkey", "keys": ["CTRL","ALT","P"] },
              "variables": [], "actions": [{{string.Join(',', actions)}}]
            }
            """,
            DslJson.Options)!;

    private const string Hello = """{ "type": "notify", "id": "s1", "message": "hello" }""";
    private const string Missing = """{ "type": "launch_process", "id": "s2", "app": "spotify" }""";

    [Fact]
    public async Task ARunIsStillKnownAfterARestart()
    {
        var plan = Plan(Hello);
        await Start().RunAsync("a.json", plan, "triggered");

        var after = Start().Find("A.JSON")!;
        Assert.True(after.Succeeded);
        Assert.Equal(1, after.Unverified);
        Assert.Null(after.Problem);
        Assert.Equal(LastRuns.StepsKey(plan), after.Steps);
        Assert.Empty(logged);
    }

    [Fact]
    public async Task AFailureKeepsItsStepAndReasonButNotItsTranscript()
    {
        var (_, run) = await Start().RunAsync("a.json", Plan(Hello, Missing), "triggered");
        Assert.Contains("launch_process", run!.Transcript, StringComparison.Ordinal);

        var after = Start().Find("a.json")!;
        Assert.False(after.Succeeded);
        Assert.Equal(1, after.FailedStep);
        Assert.StartsWith("Step 2, ", after.Problem, StringComparison.Ordinal);
        Assert.Equal("", after.Transcript);
        Assert.DoesNotContain("launch_process", System.IO.File.ReadAllText(File), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStepThatFailedAndWasSkippedIsRemembered()
    {
        await Start().RunAsync(
            "a.json",
            Plan(Hello, """{ "type": "launch_process", "id": "s2", "app": "spotify", "onError": "continue" }"""),
            "triggered");

        var after = Start().Find("a.json")!;
        Assert.True(after.Succeeded);
        Assert.Equal([1], after.SkippedSteps);
    }

    [Fact]
    public async Task ARunThePersonStoppedIsNotAProblem()
    {
        using var stop = new CancellationTokenSource();
        desktop.OnEffect = _ =>
        {
            stop.Cancel();
            return Task.CompletedTask;
        };

        var (attempt, run) = await Start().RunAsync("a.json", Plan(Hello, Missing), "test run", stop: stop.Token);

        Assert.True(attempt.Stopped);
        Assert.True(run!.Stopped);
        Assert.Null(run.Problem);
    }

    [Fact]
    public async Task ARunThatIsRefusedLeavesTheLastOneAlone()
    {
        var runs = Start(out var runner);
        await runs.RunAsync("a.json", Plan(Hello), "triggered");
        var before = runs.Find("a.json");

        var release = new TaskCompletionSource();
        var reached = new TaskCompletionSource();
        desktop.OnEffect = _ =>
        {
            reached.TrySetResult();
            return release.Task;
        };

        var other = runner.RunAsync("b.json", Plan(Hello), "triggered");
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(20));

        var (attempt, run) = await runs.RunAsync("a.json", Plan(Hello), "triggered");
        release.SetResult();
        await other;

        Assert.NotNull(attempt.Refusal);
        Assert.Null(run);
        Assert.Same(before, runs.Find("a.json"));
    }

    [Fact]
    public async Task DeletingForgetsItAndUndoPutsItBack()
    {
        var runs = Start();
        await runs.RunAsync("a.json", Plan(Hello), "triggered");

        var was = runs.Forget("a.json");
        Assert.Null(Start().Find("a.json"));

        runs.Restore("a.json", was!);
        Assert.NotNull(Start().Find("a.json"));
        Assert.Null(runs.Forget("never.json"));
    }

    [Fact]
    public async Task RunsOfFilesThatAreGoneAreDropped()
    {
        var runs = Start();
        await runs.RunAsync("a.json", Plan(Hello), "triggered");
        await runs.RunAsync("b.json", Plan(Hello), "triggered");

        Start().KeepOnly(["B.json"]);

        Assert.Null(Start().Find("a.json"));
        Assert.NotNull(Start().Find("b.json"));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1]")]
    [InlineData("""{ "a.json": 5 }""")]
    public void ABrokenFileIsLoggedAndIgnored(string content)
    {
        Directory.CreateDirectory(directory);
        System.IO.File.WriteAllText(File, content);

        Assert.Null(Start().Find("a.json"));
        Assert.Single(logged);
    }

    [Theory]
    [InlineData("""{ "a.json": null }""")]
    [InlineData("""{ "a.json": {} }""")]
    public void AnEmptyEntryIsIgnored(string content)
    {
        Directory.CreateDirectory(directory);
        System.IO.File.WriteAllText(File, content);

        Assert.Null(Start().Find("a.json"));
    }

    [Fact]
    public async Task AFileThatCannotBeWrittenIsLoggedAndTheRunStillCounts()
    {
        Directory.CreateDirectory(File);
        var runs = Start();

        await runs.RunAsync("a.json", Plan(Hello), "triggered");

        Assert.NotNull(runs.Find("a.json"));
        Assert.Contains(logged, l => l.StartsWith("Could not save", StringComparison.Ordinal));
    }

    [Fact]
    public void RenamingOrRebindingIsStillTheSameSteps()
    {
        var plan = Plan(Hello);
        var renamed = plan with { Name = "Other", Trigger = new Trigger { Keys = [KeyName.Ctrl, KeyName.K] } };

        Assert.Equal(LastRuns.StepsKey(plan), LastRuns.StepsKey(renamed));
        Assert.NotEqual(LastRuns.StepsKey(plan), LastRuns.StepsKey(Plan(Hello, Missing)));
    }
}
