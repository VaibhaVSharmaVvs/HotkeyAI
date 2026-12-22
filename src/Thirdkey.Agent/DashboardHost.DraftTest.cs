using Thirdkey.Core.Catalog;
using Thirdkey.Engine.Execution;
using Thirdkey.Engine.Store;
using Thirdkey.Ui;

namespace Thirdkey.Agent;

/// <summary>
/// Testing before saving. Translation only: what may run is decided by <see cref="DraftTestGate"/>.
/// </summary>
internal sealed partial class DashboardHost
{
    public DraftTestOffer OfferDraftTest(BuilderDraft draft, string? replacingFileName)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var compiled = CompileDraft(draft, replacingFileName, out var problems, out var source);

        if (problems.Count > 0)
        {
            drafts.Withdraw();
            return new DraftTestOffer(null, [], problems, true);
        }

        var permit = drafts.Offer(
            source,
            compiled,
            replacingFileName is null ? null : new DraftSource(Find(replacingFileName), draft.Revision),
            NewlyPicked(draft));

        return permit.Ticket is null
            ? new DraftTestOffer(null, [], [new DraftProblem(permit.Step, null, permit.Refusal!)], true)
            : new DraftTestOffer(
                permit.Ticket,
                [.. compiled.Steps.Select(s => s.Summary)],
                [],
                drafts.PanicKey == PanicKeyState.Live);
    }

    public async Task<DraftTestResult> RunDraftTestAsync(
        string ticket, IProgress<int> steps, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(steps);

        // Off the caller's thread, which is the UI's: actions that finish at once would otherwise
        // run on it and hold up the Stop button.
        var outcome = await Task
            .Run(() => drafts.RunAsync(ticket, steps.Report, cancellationToken), CancellationToken.None)
            .ConfigureAwait(false);

        return new DraftTestResult(
            outcome.Succeeded,
            outcome.Stopped,
            outcome.FailedStep,
            outcome.Refusal ?? outcome.Reason,
            outcome.Unverified,
            outcome.SkippedFailures);
    }

    public void WithdrawDraftTest() => drafts.Withdraw();

    public void ConfirmDraftTest(string ticket, string? replacingFileName)
    {
        if (drafts.Confirm(ticket) is not { } hash)
        {
            return;
        }

        AgentLog.Line("[unsaved draft] tested, and the user says it works.");

        // Nothing had been edited: the version just tested is the one on disk.
        if (replacingFileName is not null
            && Find(replacingFileName) is { } file
            && string.Equals(file.ContentHash, hash, StringComparison.Ordinal))
        {
            store.SetHealth(file, AutomationHealth.Works);
        }
    }

    /// <summary>Whether the user has confirmed exactly this version, now or when it was saved.</summary>
    private bool IsTested(DraftCompilation compiled, string? fileName) =>
        compiled.Json is { } json
        && (drafts.WasTested(json)
            || (fileName is not null
                && Find(fileName) is { Health: AutomationHealth.Works } file
                && string.Equals(file.ContentHash, AutomationStore.HashOf(json), StringComparison.Ordinal)));

    /// <summary>Keep the tested mark when the version that was tested is the one saved.</summary>
    private void CarryOverTested(string fileName, string json)
    {
        if (drafts.WasTested(json)
            && Find(fileName) is { } saved
            && string.Equals(saved.ContentHash, AutomationStore.HashOf(json), StringComparison.Ordinal))
        {
            store.SetHealth(saved, AutomationHealth.Works);
        }
    }
}
