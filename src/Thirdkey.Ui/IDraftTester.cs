namespace Thirdkey.Ui;

/// <summary>The answer to pressing Test in the builder.</summary>
/// <param name="Ticket">Passed back to run it, once. Null when it cannot be tested.</param>
/// <param name="Steps">What it will do, in order, one line per step.</param>
/// <param name="Problems">Why it cannot be tested, placed as saving places them.</param>
/// <param name="StopKeyWorks">
/// Whether Ctrl+Alt+Shift+Esc would stop it. False when another app holds the combination, and then
/// the Stop button is the only way.
/// </param>
public sealed record DraftTestOffer(
    string? Ticket, IReadOnlyList<string> Steps, IReadOnlyList<DraftProblem> Problems, bool StopKeyWorks);

/// <summary>How a test before saving ended.</summary>
/// <param name="Succeeded">Every step finished. Whether it did the right thing is the user's to say.</param>
/// <param name="Stopped">The user stopped it.</param>
/// <param name="FailedStep">Zero-based step that failed, or null.</param>
/// <param name="Reason">Why it did not start or did not finish.</param>
/// <param name="Unverified">Actions nothing could check.</param>
/// <param name="SkippedFailures">Zero-based steps that failed but were set to keep going.</param>
public sealed record DraftTestResult(
    bool Succeeded,
    bool Stopped,
    int? FailedStep,
    string? Reason,
    int Unverified,
    IReadOnlyList<int> SkippedFailures);

/// <summary>
/// Testing a workflow in the builder before it is saved.
/// </summary>
/// <remarks>
/// Apart from the rest of <see cref="IDashboardHost"/> because it is the one place an unapproved
/// automation may run (PLAN.md control 4). The host decides whether it may; the UI only shows the
/// steps, asks, and passes a ticket back.
/// </remarks>
public interface IDraftTester
{
    /// <summary>Check a draft can be tested, and hold exactly that version. Runs nothing.</summary>
    DraftTestOffer OfferDraftTest(BuilderDraft draft, string? replacingFileName);

    /// <summary>Run the version that was offered, once, for real.</summary>
    /// <param name="ticket">From <see cref="OfferDraftTest"/>.</param>
    /// <param name="steps">Told the zero-based step that is starting.</param>
    /// <param name="cancellationToken">The Stop button.</param>
    Task<DraftTestResult> RunDraftTestAsync(
        string ticket, IProgress<int> steps, CancellationToken cancellationToken);

    /// <summary>The user decided not to run it.</summary>
    void WithdrawDraftTest();

    /// <summary>The user said it did what they wanted, so that version counts as tested.</summary>
    void ConfirmDraftTest(string ticket, string? replacingFileName);
}
