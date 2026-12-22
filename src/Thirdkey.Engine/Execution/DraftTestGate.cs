using System.Text.Json;
using Thirdkey.Core;
using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Store;

namespace Thirdkey.Engine.Execution;

/// <summary>Whether pressing the panic key would stop a run right now.</summary>
public enum PanicKeyState
{
    /// <summary>Registered: it works.</summary>
    Live,

    /// <summary>Released with every other hotkey while one is being captured.</summary>
    Paused,

    /// <summary>Another application holds the combination. Only a Stop button can stop a run.</summary>
    Unavailable,
}

/// <summary>The automation a draft was opened from.</summary>
/// <param name="File">The file as it is on disk now, or null if it is gone.</param>
/// <param name="Revision">The content hash it had when the builder opened it.</param>
public sealed record DraftSource(StoredAutomation? File, string? Revision);

/// <summary>Whether a draft may be test-run, and the permission to do it once.</summary>
/// <param name="Ticket">Good for one run of exactly the version offered. Null when refused.</param>
/// <param name="Refusal">Why not, phrased for the user. Null when a ticket was issued.</param>
/// <param name="Step">The step to blame for a refusal, when there is one.</param>
public sealed record DraftTestPermit(string? Ticket, string? Refusal, int? Step = null);

/// <summary>How a test run of a draft ended.</summary>
/// <param name="Refusal">Why it never started, or null if it did.</param>
/// <param name="Succeeded">Every step finished. Not the same as doing what the user wanted.</param>
/// <param name="Stopped">A person stopped it.</param>
/// <param name="FailedStep">The form step that failed, when one did.</param>
/// <param name="Reason">Why it failed.</param>
/// <param name="Unverified">Actions nothing could check.</param>
/// <param name="SkippedFailures">Steps that failed but were set to keep going.</param>
public sealed record DraftTestOutcome(
    string? Refusal,
    bool Succeeded,
    bool Stopped,
    int? FailedStep,
    string? Reason,
    int Unverified,
    IReadOnlyList<int> SkippedFailures)
{
    internal static DraftTestOutcome Refused(string why) => new(why, false, false, null, null, 0, []);
}

/// <summary>
/// The one exception to "nothing runs unapproved": a single test run of a workflow open in the builder.
/// </summary>
/// <remarks>
/// <para>
/// Safety control 4 in <c>PLAN.md</c>. Everything the exception permits is decided here, in one
/// class with no Windows dependency, so it can be tested, reviewed or removed on its own.
/// </para>
/// <list type="bullet">
/// <item>The user is shown the steps, then starts the run. Offering a draft runs nothing.</item>
/// <item>A ticket is good for one run, of the plan held here when it was offered. The caller hands
/// back a ticket, never a plan, so what runs cannot differ from what was listed.</item>
/// <item>A draft opened from a file needs that file to still be approved and unchanged.</item>
/// <item>Raw actions run only if the approved file already holds them. JSON typed or pasted into an
/// Advanced step has to be saved, which approves it, before it can run.</item>
/// <item>An app the user has just picked in the form can start in that one run. Only saving puts it
/// on this PC's list, so no other plan can use it.</item>
/// <item>Nothing starts while hotkeys are paused, because the panic key is paused with them.</item>
/// </list>
/// <para>
/// A test approves nothing, writes nothing and registers no hotkey. It goes through the same
/// <see cref="AutomationRunner"/> as a key press, so the caps, the guards, the panic key and the
/// one-run-at-a-time rule all apply.
/// </para>
/// </remarks>
/// <param name="runner">Runs the draft.</param>
/// <param name="panicKey">Whether the panic key works right now.</param>
/// <param name="policy">What saving checks a plan against.</param>
/// <param name="trials">
/// The picked apps the executor looks in. Without it, a draft that opens an app not yet saved fails.
/// </param>
public sealed class DraftTestGate(
    AutomationRunner runner,
    Func<PanicKeyState> panicKey,
    PolicyOptions? policy = null,
    TrialPickedApps? trials = null)
{
    private sealed record Pending(
        string Ticket, string Hash, Automation Plan, DraftCompilation Compiled, IReadOnlyList<PickedApp> Picked);

    private readonly PolicyOptions policy = policy ?? PolicyOptions.Default;
    private readonly Lock gate = new();
    private readonly HashSet<string> tested = new(StringComparer.Ordinal);

    /// <summary>The one draft that may be run. Offering another replaces it.</summary>
    private Pending? pending;

    /// <summary>The last draft that ran to the end, waiting for the user's yes or no.</summary>
    private (string Ticket, string Hash)? finished;

    /// <summary>Whether the panic key would work right now.</summary>
    public PanicKeyState PanicKey => panicKey();

    /// <summary>Why no test run of any kind can start at this moment, or null.</summary>
    public string? WhyNotNow() =>
        panicKey() == PanicKeyState.Paused
            ? "Hotkeys are paused while you choose one, and so is the key that stops a run. Finish choosing first."
            : runner.IsBusy ? AutomationRunner.BusyRefusal : null;

    /// <summary>Ask to test a draft. Runs nothing.</summary>
    /// <param name="draft">What the form holds.</param>
    /// <param name="compiled">What it compiled to.</param>
    /// <param name="source">Where it was opened from, or null for a new automation.</param>
    /// <param name="picked">Apps its form steps open that saving would add to this PC's list.</param>
    public DraftTestPermit Offer(
        Draft draft, DraftCompilation compiled, DraftSource? source, IReadOnlyList<PickedApp>? picked = null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(compiled);

        Withdraw();
        picked ??= [];

        // Saving adds the picked apps and then validates, so this checks the same thing.
        var saving = policy with { PickedApps = new TrialPickedApps(policy.PickedApps, picked) };

        if (!compiled.CanSave
            || compiled.Json is not { } json
            || !PlanValidator.Validate(json, saving).IsValid)
        {
            return new(null, "The automation is not complete yet.");
        }

        if (source is not null)
        {
            if (source.File is not { } file)
            {
                return new(null, "This automation is no longer in the automations folder.");
            }

            if (file.Status != ApprovalStatus.Approved
                || string.IsNullOrEmpty(source.Revision)
                || !string.Equals(file.ContentHash, source.Revision, StringComparison.Ordinal))
            {
                return new(
                    null,
                    "This automation was changed outside the builder after you opened it. Go back and "
                    + "open it again before testing it.");
            }
        }

        if (UnapprovedStep(draft, source?.File?.Plan) is { } step)
        {
            return new(
                null,
                "This step's JSON was edited here, so it can't be tested before it is saved. Save it, "
                + "then use Test run in the list.",
                step);
        }

        if (WhyNotNow() is { } why)
        {
            return new(null, why);
        }

        // Read back from the JSON that saving would write, so the test runs what the hotkey will.
        var plan = JsonSerializer.Deserialize<Automation>(json, DslJson.Options)!;
        var ticket = Guid.NewGuid().ToString("N");

        lock (gate)
        {
            pending = new Pending(ticket, AutomationStore.HashOf(json), plan, compiled, picked);
        }

        return new(ticket, null);
    }

    /// <summary>Drop the ticket and any unanswered question, as when the user cancels.</summary>
    public void Withdraw()
    {
        lock (gate)
        {
            pending = null;
            finished = null;
        }
    }

    /// <summary>Use a ticket: run that draft once.</summary>
    /// <param name="ticket">From <see cref="Offer"/>. Spent whether or not the run starts.</param>
    /// <param name="stepStarting">Told each form step as it starts, from the executor's thread.</param>
    /// <param name="stop">The Stop button. The panic key works regardless.</param>
    public async Task<DraftTestOutcome> RunAsync(
        string ticket, Action<int>? stepStarting = null, CancellationToken stop = default)
    {
        Pending? run;

        lock (gate)
        {
            run = pending is { } p && string.Equals(p.Ticket, ticket, StringComparison.Ordinal) ? p : null;

            if (run is not null)
            {
                pending = null;
            }
        }

        if (run is null)
        {
            return DraftTestOutcome.Refused("That test was already used or cancelled. Choose Test again.");
        }

        // Asked again: the user has been reading the list of steps since the offer.
        if (WhyNotNow() is { } why)
        {
            return DraftTestOutcome.Refused(why);
        }

        var watcher = new StepWatcher(run.Compiled, stepStarting);
        using var allowed = trials?.Allow(run.Picked);

        var attempt = await runner
            .RunAsync("unsaved draft", run.Plan, "test before saving", watcher, remember: false, stop)
            .ConfigureAwait(false);

        if (attempt.Refusal is { } refusal)
        {
            return DraftTestOutcome.Refused(refusal);
        }

        if (attempt.Result is not { } result)
        {
            return new(
                null, false, false, watcher.Current, "The engine failed unexpectedly. The log has the details.", 0, []);
        }

        if (result.Succeeded)
        {
            lock (gate)
            {
                finished = (run.Ticket, run.Hash);
            }
        }

        return new(
            null,
            result.Succeeded,
            attempt.Stopped,
            result.Succeeded || attempt.Stopped ? null : watcher.Current,
            result.FailureReason,
            result.UnverifiedCount,
            result.Succeeded ? watcher.Failures : []);
    }

    /// <summary>
    /// Record the user's yes to "Did it do what you wanted?".
    /// </summary>
    /// <returns>
    /// The hash of the version that is now tested, or null if that ticket did not run to the end.
    /// </returns>
    /// <remarks>
    /// Only a person can say this: a run without errors can still do the wrong thing.
    /// </remarks>
    public string? Confirm(string ticket)
    {
        lock (gate)
        {
            if (finished is not { } done || !string.Equals(done.Ticket, ticket, StringComparison.Ordinal))
            {
                return null;
            }

            finished = null;
            tested.Add(done.Hash);
            return done.Hash;
        }
    }

    /// <summary>
    /// Whether the user confirmed exactly this content. Any edit makes it different content.
    /// </summary>
    public bool WasTested(string json)
    {
        lock (gate)
        {
            return tested.Contains(AutomationStore.HashOf(json));
        }
    }

    /// <summary>The first step holding raw actions the approved file does not have.</summary>
    private int? UnapprovedStep(Draft draft, Automation? approved)
    {
        var known = approved is null
            ? []
            : DraftCompiler.Decompile(approved, policy).Steps
                .OfType<AdvancedStep>()
                .Select(Canonical)
                .ToHashSet(StringComparer.Ordinal);

        for (var i = 0; i < draft.Steps.Count; i++)
        {
            if (draft.Steps[i] is AdvancedStep raw && !known.Contains(Canonical(raw)))
            {
                return i;
            }
        }

        return null;
    }

    private static string Canonical(AdvancedStep step) =>
        JsonSerializer.Serialize(step.Actions, DslJson.Options);

    /// <summary>Follows a run in terms of form steps rather than actions.</summary>
    private sealed class StepWatcher(DraftCompilation compiled, Action<int>? starting) : IRunObserver
    {
        private readonly List<int> failures = [];

        /// <summary>The step that last started.</summary>
        public int? Current { get; private set; }

        public IReadOnlyList<int> Failures => failures;

        public void TopLevelStarting(int index)
        {
            var step = compiled.StepOf(index);

            if (step == Current)
            {
                return;
            }

            Current = step;

            if (step is { } started)
            {
                starting?.Invoke(started);
            }
        }

        public void Starting(string actionType, string? actionId)
        {
        }

        public void Finished(LogEntry entry)
        {
            if (entry.Outcome == StepOutcome.Failed && Current is { } step && !failures.Contains(step))
            {
                failures.Add(step);
            }
        }
    }
}
