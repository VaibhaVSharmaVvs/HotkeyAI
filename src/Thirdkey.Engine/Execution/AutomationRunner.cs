using Thirdkey.Core.Dsl;

namespace Thirdkey.Engine.Execution;

/// <summary>What happened when a run was asked for.</summary>
/// <param name="Result">The run, or null if it never started or the engine itself broke.</param>
/// <param name="Refusal">Why it did not start, or null if it did.</param>
/// <param name="Stopped">
/// Whether a person stopped it, with the panic key or a Stop button, rather than a step failing.
/// </param>
public sealed record RunAttempt(ExecutionResult? Result, string? Refusal, bool Stopped = false);

/// <summary>
/// The one place an automation is executed.
/// </summary>
/// <remarks>
/// Both a hotkey press and a test run arrive here, and that is the point. The single-run gate,
/// the panic key and the transcript a repair prompt is built from all have to be the same ones
/// either way — a test run that bypassed the gate could race a hotkey press for the foreground
/// window, and the resulting log would describe a sequence neither plan contains.
/// <para>
/// It also means a test run is a real run. Nothing is stubbed or dry: the whole value of watching
/// one comes from it being the same execution the hotkey performs.
/// </para>
/// <para>
/// In the engine rather than the agent so that safety control 1 is tested on Linux CI with the rest.
/// </para>
/// </remarks>
/// <param name="executor">What runs the plan.</param>
/// <param name="logLine">Writes one log line.</param>
/// <param name="logRaw">Writes a transcript to the log, verbatim.</param>
/// <param name="finished">Told the name and result of every run of a saved automation.</param>
public sealed class AutomationRunner(
    PlanExecutor executor,
    Action<string> logLine,
    Action<string> logRaw,
    Action<string, ExecutionResult>? finished = null)
{
    internal const string BusyRefusal = "Another automation is still running.";

    private int running;

    /// <summary>
    /// The token source for the run in flight, or null when nothing is running.
    /// </summary>
    /// <remarks>
    /// Per run, and this is load-bearing. A single long-lived panic source cancels permanently:
    /// once pressed, its token stays cancelled, so every later automation aborts on its first
    /// action while the log cheerfully reports that hotkeys are live again. The panic key has to
    /// stop the automation that is running, not every automation that ever will.
    /// </remarks>
    private CancellationTokenSource? inFlight;

    /// <summary>True while an automation is executing.</summary>
    public bool IsBusy => Volatile.Read(ref running) != 0;

    /// <summary>
    /// Safety control 1: stop whatever is running, right now.
    /// </summary>
    /// <remarks>
    /// Deliberately does nothing when nothing is running, rather than arming a cancellation for
    /// the next run. Pressing the panic key out of habit must never be a way to break the next
    /// automation someone triggers.
    /// </remarks>
    public void Panic()
    {
        var source = Volatile.Read(ref inFlight);

        if (source is null)
        {
            logLine("[panic] nothing is running.");
            return;
        }

        logLine("[panic] stopping the running automation.");

        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It finished between the read and the cancel. Nothing left to stop.
        }
    }

    /// <summary>
    /// Run a plan, unless one is already running.
    /// </summary>
    /// <param name="name">The automation's file name, which the log and the store key on.</param>
    /// <param name="plan">The validated plan.</param>
    /// <param name="how">How it was started, for the log line.</param>
    /// <param name="observer">A live watcher, for test-run mode. Null for a hotkey press.</param>
    /// <param name="stop">
    /// An extra cancellation, such as a Stop button. The panic key applies regardless, so no
    /// caller can produce a run that cannot be stopped from the keyboard.
    /// </param>
    /// <param name="remember">
    /// False for an unsaved draft: it has no file yet, so its run must not be reported as the last
    /// run of one.
    /// </param>
    public async Task<RunAttempt> RunAsync(
        string name,
        Automation plan,
        string how,
        IRunObserver? observer = null,
        bool remember = true,
        CancellationToken stop = default)
    {
        // One at a time. Two automations racing for the foreground window would produce results
        // neither plan describes, and the logs would interleave into nonsense.
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
        {
            logLine($"[{name}] ignored — another automation is still running.");
            return new RunAttempt(null, BusyRefusal);
        }

        try
        {
            return await ExecuteAsync(name, plan, how, observer, remember, stop).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Exchange(ref running, 0);
        }
    }

    private async Task<RunAttempt> ExecuteAsync(
        string name,
        Automation plan,
        string how,
        IRunObserver? observer,
        bool remember,
        CancellationToken stop)
    {
        logLine("");
        logLine($"[{name}] {how}");

        using var run = CancellationTokenSource.CreateLinkedTokenSource(stop);

        // Published before the first action and cleared in the finally, so the window in which
        // the panic key finds nothing to cancel is exactly the window in which nothing is running.
        Volatile.Write(ref inFlight, run);

        try
        {
            // Which of the two stopped it is knowable here and nowhere else: `stop` is the caller's
            // (a dashboard or test-run Stop button), and `run` cancelled without it is the panic
            // key. The transcript used to blame the panic key either way, and it is what gets
            // pasted into a repair prompt.
            var result = await executor
                .RunAsync(
                    plan,
                    observer,
                    () => stop.IsCancellationRequested
                        ? "Stopped by the Stop button."
                        : "Stopped by the panic key.",
                    run.Token)
                .ConfigureAwait(false);

            logRaw(result.ToTranscript());

            // Recorded for a test run exactly as for a hotkey press. A run the user watched is the
            // best evidence a repair prompt can have, and it would be perverse to keep the one
            // they were not looking at instead.
            if (remember)
            {
                finished?.Invoke(name, result);
            }

            return new RunAttempt(result, null, !result.Succeeded && run.IsCancellationRequested);
        }
#pragma warning disable CA1031 // A failing automation must never take the agent down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logLine($"[{name}] the engine failed unexpectedly: {ex.Message}");
            return new RunAttempt(null, null);
        }
        finally
        {
            Volatile.Write(ref inFlight, null);
        }
    }
}
