using System.Text.Json;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Store;

namespace Thirdkey.Engine.Execution;

/// <summary>
/// Runs saved automations and remembers how each one last went, across restarts.
/// </summary>
/// <remarks>
/// A key press and a test run both come through here, so both leave the same record: when, whether
/// it finished, and if not, which step stopped it and why. A draft does not, because it has no
/// file to keep a record under.
/// </remarks>
public sealed class LastRuns(AutomationRunner runner, ILastRunStorage storage, PolicyOptions? policy = null)
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, LastRun> runs = new(storage.Read(), StringComparer.OrdinalIgnoreCase);

    /// <summary>What identifies the steps of a plan. The name and hotkey are not part of it.</summary>
    public static string StepsKey(Automation plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return AutomationStore.HashOf(JsonSerializer.Serialize(plan.Actions, DslJson.Options));
    }

    /// <summary>The last run of this automation, or null.</summary>
    public LastRun? Find(string name)
    {
        lock (gate)
        {
            return runs.GetValueOrDefault(name);
        }
    }

    /// <summary>Run a saved automation, unless one is already running.</summary>
    /// <param name="name">Its file name.</param>
    /// <param name="plan">The validated plan.</param>
    /// <param name="how">How it was started, for the log.</param>
    /// <param name="live">Told what happens as it happens, or null.</param>
    /// <param name="stop">A Stop button. The panic key works regardless.</param>
    public async Task<(RunAttempt Attempt, LastRun? Run)> RunAsync(
        string name, Automation plan, string how, IRunObserver? live = null, CancellationToken stop = default)
    {
        var watcher = new RunFailure.Watcher(plan, policy, live);
        var attempt = await runner.RunAsync(name, plan, how, watcher, stop).ConfigureAwait(false);

        if (attempt.Result is not { } result)
        {
            return (attempt, null);
        }

        var stopped = !result.Succeeded && (attempt.Stopped || watcher.EndedByPerson);
        var failure = result.Succeeded || stopped ? null : watcher.Failure();

        var run = new LastRun(DateTimeOffset.Now, result.Succeeded, result.UnverifiedCount, StepsKey(plan))
        {
            Problem = failure?.ToString(),
            FailedStep = failure?.Step?.Index,
            Stopped = stopped,
            SkippedSteps = watcher.Skipped,
            Transcript = result.ToTranscript(),
        };

        Change(() => runs[name] = run);
        return (attempt, run);
    }

    /// <summary>Forget this automation's last run. Returns it, so that an undo can put it back.</summary>
    public LastRun? Forget(string name)
    {
        LastRun? was = null;
        Change(() => runs.Remove(name, out was));
        return was;
    }

    /// <summary>Put back what <see cref="Forget"/> returned, unless it has run again since.</summary>
    public void Restore(string name, LastRun run) => Change(() => runs.TryAdd(name, run));

    /// <summary>Forget runs of automations that no longer exist.</summary>
    public void KeepOnly(IEnumerable<string> names)
    {
        var known = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gone = new List<string>();

        lock (gate)
        {
            gone.AddRange(runs.Keys.Where(n => !known.Contains(n)));
        }

        if (gone.Count > 0)
        {
            Change(() => gone.ForEach(n => runs.Remove(n)));
        }
    }

    private void Change(Action change)
    {
        lock (gate)
        {
            change();
            storage.Write(runs);
        }
    }
}
