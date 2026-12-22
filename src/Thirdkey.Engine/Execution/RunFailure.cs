using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;

namespace Thirdkey.Engine.Execution;

/// <summary>Why a run stopped, in words for the person who pressed the key.</summary>
/// <param name="Step">The form step it stopped at, or null if that is not known.</param>
/// <param name="Reason">One or two plain sentences.</param>
public sealed record RunFailure(LocatedStep? Step, string Reason)
{
    // Endings the person chose. The executor writes these and Watcher recognises them, so they are
    // one set of strings rather than two that happen to match.
    internal const string DeclinedToClose = "The user declined to close the process.";
    internal const string CancelledPicker = "The user cancelled the picker.";
    internal const string CancelledPrompt = "The user cancelled the prompt.";
    internal const string Cancelled = "Run cancelled; held modifier keys released.";

    /// <summary>Long enough for a file path, short enough for a message in the corner.</summary>
    private const int ReasonLimit = 220;

    /// <summary>Step and reason as one line.</summary>
    public override string ToString() =>
        Step is { } step ? $"Step {step.Index + 1}, {step.Summary}: {Reason}" : Reason;

    /// <summary>
    /// Watches one run and remembers what stopped it.
    /// </summary>
    /// <remarks>
    /// An observer rather than a reading of the transcript, so no part of this depends on the
    /// wording of a log line that is written for someone else.
    /// </remarks>
    /// <param name="plan">The plan that is running.</param>
    /// <param name="policy">The policy the builder runs under.</param>
    /// <param name="live">Another observer to pass everything on to, or null.</param>
    public sealed class Watcher(Automation plan, PolicyOptions? policy = null, IRunObserver? live = null) : IRunObserver
    {
        private readonly List<int> skipped = [];
        private LogEntry? stopped;

        /// <summary>Zero-based steps that failed while set to keep going, in the order they did.</summary>
        public IReadOnlyList<int> Skipped => skipped;

        public void Starting(string actionType, string? actionId) => live?.Starting(actionType, actionId);

        public void TopLevelStarting(int index) => live?.TopLevelStarting(index);

        public void Finished(LogEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);

            // A step set to keep going can fail without being why the run stopped.
            var keptGoing = entry.Outcome == StepOutcome.Failed
                && StepLocator.Action(plan.Actions, entry.ActionId)
                    is VerifiableAction { OnError: OnErrorBehaviour.Continue };

            if (entry.Outcome is StepOutcome.Failed or StepOutcome.Aborted && !keptGoing)
            {
                stopped = entry;
            }

            if (keptGoing
                && StepLocator.Find(plan, entry.ActionId, policy) is { } step
                && !skipped.Contains(step.Index))
            {
                skipped.Add(step.Index);
            }

            // Last, because a live view that throws must not cost the record of what happened.
            live?.Finished(entry);
        }

        /// <summary>
        /// Whether the person ended it: the panic key, or cancelling something it asked them.
        /// </summary>
        /// <remarks>Telling someone their hotkey failed because they pressed Esc is noise.</remarks>
        public bool EndedByPerson =>
            stopped?.Detail is DeclinedToClose or CancelledPicker or CancelledPrompt or Cancelled;

        /// <summary>What to say about a run that did not succeed.</summary>
        public RunFailure Failure() => stopped is { } entry
            ? new(StepLocator.Find(plan, entry.ActionId, policy), Plain(plan, entry))
            : new(null, "It stopped before it finished.");
    }

    /// <summary>What went wrong in one action, in plain words.</summary>
    internal static string Plain(Automation plan, LogEntry entry)
    {
        var action = StepLocator.Action(plan.Actions, entry.ActionId);

        if (entry.Verification == Verification.Failed && action is VerifiableAction { Expect: { } expect })
        {
            return expect switch
            {
                WindowExistsExpectation => "Its window didn't appear in time.",
                ProcessRunningExpectation => "The app didn't start in time.",
                ForegroundProcessIsExpectation => "The app didn't come to the front in time.",
                PathExistsExpectation => "The file or folder wasn't there.",
                ClipboardMatchesExpectation => "The clipboard didn't hold the expected text.",
                _ => "It ran, but the result wasn't what was expected.",
            };
        }

        var detail = entry.Detail;

        return (action, detail) switch
        {
            (WaitForWindowAction, _) when IsTimeout(detail) => "The window didn't appear in time.",
            (WaitForProcessAction, _) when IsTimeout(detail) => "The app didn't start in time.",
            _ when IsTimeout(detail) => "It took too long.",
            _ when detail.StartsWith("No window matched", StringComparison.Ordinal) =>
                "It isn't open, so there was no window to use.",
            (LaunchProcessAction { App: not null }, _)
                when detail.Contains("is not installed", StringComparison.Ordinal) =>
                "The app isn't installed, or couldn't be found.",
            _ => Shorten(detail),
        };
    }

    private static bool IsTimeout(string detail) =>
        detail.StartsWith("Timed out after", StringComparison.Ordinal)
        || detail.StartsWith("Waited ", StringComparison.Ordinal);

    private static string Shorten(string detail)
    {
        var line = string.Join(' ', detail.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return line.Length switch
        {
            0 => "It stopped before it finished.",
            > ReasonLimit => line[..(ReasonLimit - 1)].TrimEnd() + "\u2026",
            _ => line,
        };
    }
}
