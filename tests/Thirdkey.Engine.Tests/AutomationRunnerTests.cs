using System.Collections.Concurrent;
using System.Text.Json;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Engine.Execution;

namespace Thirdkey.Engine.Tests;

/// <summary>
/// The panic key and the one-run-at-a-time rule (PLAN.md control 1), where they are enforced.
/// </summary>
public sealed class AutomationRunnerTests
{
    /// <summary>Long enough that a test only ends early if something really stopped the run.</summary>
    private const string LongWait = """{ "type": "wait", "durationMs": 60000 }""";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly FakeDesktop desktop = new();
    private readonly ConcurrentQueue<string> log = new();
    private readonly ConcurrentQueue<(string Name, ExecutionResult Result)> finished = new();

    private AutomationRunner Runner(Action<string>? raw = null) => new(
        new PlanExecutor(desktop, new PathGuard([@"C:\Users\test"])),
        log.Enqueue,
        raw ?? log.Enqueue,
        (name, result) => finished.Enqueue((name, result)));

    private static string Notify(string message) => $$"""{ "type": "notify", "message": "{{message}}" }""";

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

    /// <summary>Completes when the run reaches its first notify, so nothing depends on sleeping.</summary>
    private Task Reached()
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        desktop.OnEffect = _ =>
        {
            reached.TrySetResult();
            return Task.CompletedTask;
        };
        return reached.Task.WaitAsync(Patience);
    }

    private int Notified(string message) =>
        desktop.Effects.Count(e => e.EndsWith(":" + message, StringComparison.Ordinal));

    [Fact]
    public async Task ThePanicKeyStopsTheRunAndReleasesHeldKeys()
    {
        var runner = Runner();
        var reached = Reached();
        var run = runner.RunAsync("a.json", Plan(Notify("before"), LongWait, Notify("after")), "triggered");
        await reached;

        runner.Panic();
        var attempt = await run.WaitAsync(Patience);

        Assert.True(attempt.Stopped);
        Assert.False(attempt.Result!.Succeeded);
        Assert.Equal("Stopped by the panic key.", attempt.Result.FailureReason);
        Assert.Equal(1, desktop.ModifiersReleasedCount);
        Assert.Equal(0, Notified("after"));
    }

    [Fact]
    public async Task ThePanicKeyStopsOnlyTheRunItWasPressedFor()
    {
        // A single long-lived token would pass the test above and then stop every later run.
        var runner = Runner();
        var reached = Reached();
        var run = runner.RunAsync("a.json", Plan(Notify("one"), LongWait), "triggered");
        await reached;
        runner.Panic();
        await run.WaitAsync(Patience);

        var next = await runner.RunAsync("a.json", Plan(Notify("two")), "triggered");

        Assert.True(next.Result!.Succeeded);
        Assert.Equal(1, Notified("two"));
    }

    [Fact]
    public async Task PressingThePanicKeyWithNothingRunningDoesNotStopTheNextRun()
    {
        var runner = Runner();

        runner.Panic();
        var attempt = await runner.RunAsync("a.json", Plan(Notify("x")), "triggered");
        runner.Panic();

        Assert.True(attempt.Result!.Succeeded);
        Assert.False(attempt.Stopped);
    }

    [Fact]
    public async Task ThePanicKeyWorksOnATestRunThatHasItsOwnStopButton()
    {
        using var stop = new CancellationTokenSource();
        var runner = Runner();
        var reached = Reached();
        var run = runner.RunAsync("a.json", Plan(Notify("x"), LongWait), "test run", stop: stop.Token);
        await reached;

        runner.Panic();
        var attempt = await run.WaitAsync(Patience);

        Assert.Equal("Stopped by the panic key.", attempt.Result!.FailureReason);
    }

    [Fact]
    public async Task TheStopButtonStopsTheRunAndIsNotBlamedOnThePanicKey()
    {
        using var stop = new CancellationTokenSource();
        var runner = Runner();
        var reached = Reached();
        var run = runner.RunAsync("a.json", Plan(Notify("x"), LongWait), "test run", stop: stop.Token);
        await reached;

        await stop.CancelAsync();
        var attempt = await run.WaitAsync(Patience);

        Assert.True(attempt.Stopped);
        Assert.Equal("Stopped by the Stop button.", attempt.Result!.FailureReason);
    }

    [Fact]
    public async Task ASecondRunIsRefusedWhileOneIsGoingAndDoesNotDisturbIt()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        desktop.OnEffect = async _ =>
        {
            reached.TrySetResult();
            await release.Task;
        };

        var runner = Runner();
        var first = runner.RunAsync("first.json", Plan(Notify("one"), Notify("two")), "triggered");
        await reached.Task.WaitAsync(Patience);
        Assert.True(runner.IsBusy);

        // Bounded, so breaking the rule fails this test instead of hanging it.
        var second = await runner
            .RunAsync("second.json", Plan(Notify("intruder")), "triggered")
            .WaitAsync(Patience);

        Assert.Null(second.Result);
        Assert.NotNull(second.Refusal);
        Assert.True(runner.IsBusy);

        release.SetResult();
        Assert.True((await first.WaitAsync(Patience)).Result!.Succeeded);
        Assert.False(runner.IsBusy);
        Assert.Equal(1, Notified("two"));
        Assert.Equal(0, Notified("intruder"));

        // A refused press is not a run, so it must not replace the last run of that automation.
        Assert.Equal("first.json", Assert.Single(finished).Name);
    }

    [Fact]
    public async Task OfManySimultaneousPressesExactlyOneRuns()
    {
        var runner = Runner();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        desktop.OnEffect = _ => release.Task;

        using var start = new Barrier(8);
        var presses = Enumerable.Range(0, 8).Select(i => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait(Patience);
                return runner.RunAsync($"{i}.json", Plan(Notify("x")), "triggered");
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)).ToArray();

        var runs = await Task.WhenAll(presses).WaitAsync(Patience);
        release.SetResult();
        var attempts = await Task.WhenAll(runs).WaitAsync(Patience);

        Assert.Single(attempts, a => a.Result is not null);
        Assert.Equal(7, attempts.Count(a => a.Refusal is not null));
        Assert.Equal(1, Notified("x"));
    }

    [Fact]
    public async Task AFailedRunLetsTheNextOneStart()
    {
        var runner = Runner();

        var failed = await runner.RunAsync(
            "a.json", Plan("""{ "type": "launch_process", "app": "spotify" }"""), "triggered");
        var next = await runner.RunAsync("b.json", Plan(Notify("x")), "triggered");

        Assert.False(failed.Result!.Succeeded);
        Assert.False(failed.Stopped);
        Assert.True(next.Result!.Succeeded);
    }

    [Fact]
    public async Task AnErrorOutsideThePlanIsContainedAndLetsTheNextRunStart()
    {
        var broken = true;
        var runner = Runner(_ =>
        {
            if (broken)
            {
                throw new IOException("disk full");
            }
        });

        var attempt = await runner.RunAsync("a.json", Plan(Notify("x")), "triggered");
        Assert.Null(attempt.Result);
        Assert.Null(attempt.Refusal);
        Assert.False(runner.IsBusy);
        Assert.Contains(log, l => l.Contains("disk full", StringComparison.Ordinal));

        broken = false;
        Assert.True((await runner.RunAsync("a.json", Plan(Notify("y")), "triggered")).Result!.Succeeded);
    }

    [Fact]
    public async Task ARunThatIsNotRememberedIsLoggedButNotReportedAsALastRun()
    {
        var attempt = await Runner().RunAsync("draft", Plan(Notify("x")), "test", remember: false);

        Assert.True(attempt.Result!.Succeeded);
        Assert.Empty(finished);
        Assert.Contains(log, l => l.Contains("notify", StringComparison.Ordinal));
    }
}
