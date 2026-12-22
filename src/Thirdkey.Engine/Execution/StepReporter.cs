using Thirdkey.Core;
using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;

namespace Thirdkey.Engine.Execution;

/// <summary>How one form step of a run ended.</summary>
public enum StepEnd
{
    /// <summary>It ran, and everything in it was checked.</summary>
    Checked,

    /// <summary>It ran, and part of it was checked.</summary>
    PartlyChecked,

    /// <summary>It ran, and nothing can say whether it worked.</summary>
    NotChecked,

    /// <summary>It ran, and there is nothing about it to check, such as a wait.</summary>
    Done,

    /// <summary>It failed and was set to keep going.</summary>
    SkippedFailure,

    /// <summary>It failed, and the run ended there.</summary>
    Failed,

    /// <summary>The run was stopped during it.</summary>
    Stopped,
}

/// <summary>One finished form step.</summary>
/// <param name="Index">Zero-based.</param>
/// <param name="Summary">What it does, in the builder's words.</param>
/// <param name="End">How it ended.</param>
/// <param name="Reason">Why it failed, in plain words, or null.</param>
public sealed record StepReport(int Index, string Summary, StepEnd End, string? Reason);

/// <summary>
/// Turns a run into the steps a person built, rather than the actions they compiled to.
/// </summary>
/// <remarks>
/// Call <see cref="Complete"/> once the run has ended: a step is only over when the next one starts
/// or when nothing is left.
/// </remarks>
public sealed class StepReporter : IRunObserver
{
    private readonly Automation plan;
    private readonly IReadOnlyList<CompiledStep> steps;
    private readonly Action<int, string> starting;
    private readonly Action<StepReport> finished;

    private CompiledStep? current;
    private LogEntry? failure;
    private bool keptGoing;

    /// <param name="plan">The plan that is running.</param>
    /// <param name="policy">The policy the builder runs under.</param>
    /// <param name="starting">Told each step's zero-based number and summary as it starts.</param>
    /// <param name="finished">Told how each step ended.</param>
    public StepReporter(
        Automation plan, PolicyOptions? policy, Action<int, string> starting, Action<StepReport> finished)
    {
        ArgumentNullException.ThrowIfNull(plan);
        this.plan = plan;
        this.starting = starting;
        this.finished = finished;

        // Plans whose actions don't line up with form steps are still shown, one line per action.
        steps = StepLocator.Steps(plan, policy)
            ?? [
                .. plan.Actions.Select((a, i) => new CompiledStep(
                    i, i, 1, 0, 0, PlanRenderer.DescribeAction(a, policy?.PickedApps),
                    a is VerifiableAction v
                        ? v.Expect is null ? StepVerification.Unverified : StepVerification.Verified
                        : StepVerification.NothingToVerify)),
            ];
    }

    public void TopLevelStarting(int index)
    {
        var step = steps.FirstOrDefault(s => index >= s.FirstAction && index < s.FirstAction + s.ActionCount);

        if (step == current)
        {
            return;
        }

        Complete();
        current = step;

        if (step is not null)
        {
            starting(step.Step, step.Summary);
        }
    }

    public void Starting(string actionType, string? actionId)
    {
    }

    public void Finished(LogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.Outcome is not (StepOutcome.Failed or StepOutcome.Aborted))
        {
            return;
        }

        failure = entry;
        keptGoing = entry.Outcome == StepOutcome.Failed
            && StepLocator.Action(plan.Actions, entry.ActionId) is VerifiableAction { OnError: OnErrorBehaviour.Continue };
    }

    /// <summary>Report the step that was still open. Does nothing if there is none.</summary>
    /// <param name="stopped">Whether a person ended the run.</param>
    public void Complete(bool stopped = false)
    {
        if (current is { } step)
        {
            var end = failure switch
            {
                not null when keptGoing => StepEnd.SkippedFailure,
                not null => stopped ? StepEnd.Stopped : StepEnd.Failed,
                _ => step.Verification switch
                {
                    StepVerification.Verified => StepEnd.Checked,
                    StepVerification.PartlyVerified => StepEnd.PartlyChecked,
                    StepVerification.Unverified => StepEnd.NotChecked,
                    _ => StepEnd.Done,
                },
            };

            finished(new StepReport(
                step.Step,
                step.Summary,
                end,
                failure is { } why && end != StepEnd.Stopped ? RunFailure.Plain(plan, why) : null));
        }

        current = null;
        failure = null;
        keptGoing = false;
    }
}
