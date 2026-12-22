using System.Text.Json;
using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Execution;

namespace Thirdkey.Engine.Tests;

/// <summary>A run told as the steps the person built.</summary>
public sealed class StepReporterTests
{
    private static readonly PolicyOptions Policy = PolicyOptions.Default with { AllowedRoots = [@"C:\Users\test"] };

    private readonly FakeDesktop desktop = new();
    private readonly List<string> started = [];
    private readonly List<StepReport> ended = [];

    private static CatalogStep Step(string id, params (string Name, string Value)[] values) =>
        new(id, values.ToDictionary(v => v.Name, v => v.Value));

    private static Automation Plan(params DraftStep[] steps)
    {
        var compiled = DraftCompiler.Compile(
            new Draft { Name = "T", Hotkey = [KeyName.Ctrl, KeyName.Alt, KeyName.P], Steps = steps },
            new CompileOptions { Policy = Policy });

        Assert.Empty(compiled.Errors);
        return JsonSerializer.Deserialize<Automation>(compiled.Json!, DslJson.Options)!;
    }

    private async Task Run(Automation plan, bool stopped = false, CancellationToken token = default)
    {
        var reporter = new StepReporter(plan, Policy, (i, s) => started.Add($"{i} {s}"), ended.Add);
        await new PlanExecutor(desktop, new PathGuard([@"C:\Users\test"])).RunAsync(plan, reporter, token);
        reporter.Complete(stopped);
    }

    [Fact]
    public async Task AStepOfSeveralActionsIsOneLine()
    {
        await Run(Plan(Step("paste_snippet", ("text", "hi")), Step("wait", ("seconds", "0.01")), Step("volume_up")));

        Assert.Equal(["0 Paste \u201chi\u201d", "1 Wait 0.01 seconds", "2 Turn the volume up"], started);
        Assert.Equal([StepEnd.PartlyChecked, StepEnd.Done, StepEnd.NotChecked], ended.Select(e => e.End));
        Assert.All(ended, e => Assert.Null(e.Reason));
    }

    [Fact]
    public async Task AFailureEndsOnItsStepWithAPlainReason()
    {
        await Run(Plan(Step("volume_up"), Step("open_app", ("app", "spotify")), Step("volume_down")));

        Assert.Equal([StepEnd.NotChecked, StepEnd.Failed], ended.Select(e => e.End));
        Assert.Equal("The app isn't installed, or couldn't be found.", ended[1].Reason);
    }

    [Fact]
    public async Task AStepSetToKeepGoingIsReportedAsSkipped()
    {
        await Run(Plan(Step("switch_to_app", ("app", "spotify")) with { KeepGoing = true }, Step("volume_down")));

        Assert.Equal([StepEnd.SkippedFailure, StepEnd.NotChecked], ended.Select(e => e.End));
        Assert.NotNull(ended[0].Reason);
    }

    [Fact]
    public async Task AStoppedRunDoesNotBlameTheStep()
    {
        using var stop = new CancellationTokenSource();
        desktop.OnEffect = _ =>
        {
            stop.Cancel();
            return Task.CompletedTask;
        };

        await Run(Plan(Step("volume_up"), Step("wait", ("seconds", "20"))), stopped: true, stop.Token);

        Assert.Equal(StepEnd.Stopped, ended[^1].End);
        Assert.Null(ended[^1].Reason);
    }

    [Fact]
    public void ARunThatNeverStartedReportsNothing()
    {
        new StepReporter(Plan(Step("volume_up")), Policy, (_, _) => { }, ended.Add).Complete();
        Assert.Empty(ended);
    }
}
