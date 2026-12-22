using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Thirdkey.Core;
using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Execution;
using Thirdkey.Engine.Store;
using Thirdkey.Ui;
using Thirdkey.Windows;

namespace Thirdkey.Agent;

/// <summary>
/// Connects the dashboard to the agent's store, hotkeys and settings.
/// </summary>
/// <remarks>
/// Everything the window can do goes through here, and everything that changes what may run ends
/// by rebinding hotkeys. A dashboard that reports an automation as on while the agent still holds
/// no chord for it would be worse than no dashboard, because the user would stop believing the
/// one screen that is supposed to tell them the truth.
/// </remarks>
internal sealed partial class DashboardHost(
    AutomationStore store,
    PolicyOptions policy,
    Action rebind,
    Func<IReadOnlyList<KeyName>, RegistrationResult> probe,
    Func<IDisposable> suspendHotkeys,
    LastRuns lastRuns,
    IVersionStore versions,
    DraftTestGate drafts,
    AppResolver apps,
    ISettingsStorage settings) : IDashboardHost
{
    public string? WhyNotTestable(string fileName)
    {
        var automation = Find(fileName);

        if (automation is null)
        {
            return $"{fileName} is no longer in the automations folder.";
        }

        if (!automation.Validation.IsValid || automation.Plan is null)
        {
            return "Something in it needs fixing before it can run.";
        }

        // Approval, but deliberately not the enabled switch. See WhyNotTestable on the interface.
        if (automation.Status != ApprovalStatus.Approved)
        {
            return "Review and approve it first. A test run is a real run.";
        }

        return drafts.WhyNotNow();
    }

    /// <summary>
    /// Run an automation on demand and stream what happens.
    /// </summary>
    /// <remarks>
    /// Re-checks the refusal immediately before running rather than trusting the caller's earlier
    /// answer. The folder is watched, so a plan can be edited — and thereby un-approved — between
    /// the window opening and the button being pressed.
    /// </remarks>
    public async Task<TestRunResult> TestRunAsync(
        string fileName, IProgress<RunStep> steps, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(steps);

        if (WhyNotTestable(fileName) is { } refusal)
        {
            return new TestRunResult(false, 0, refusal, "");
        }

        var plan = Find(fileName)?.Plan;

        if (plan is null)
        {
            return new TestRunResult(
                false, 0, $"{fileName} is no longer in the automations folder.", "");
        }

        var reporter = new StepReporter(
            plan,
            policy,
            (_, summary) => steps.Report(new RunStep(Now(), summary, StepMood.Running)),
            step => steps.Report(Line(step)));

        var (attempt, run) = await lastRuns
            .RunAsync(fileName, plan, "test run", reporter, cancellationToken)
            .ConfigureAwait(false);

        if (attempt.Refusal is { } why)
        {
            return new TestRunResult(false, 0, why, "");
        }

        reporter.Complete(run?.Stopped ?? false);

        return run is null
            ? new TestRunResult(false, 0, "It stopped unexpectedly. The log has the details.", "")
            : new TestRunResult(
                run.Succeeded,
                run.Unverified,
                run.Succeeded ? null
                : run.Stopped ? "Stopped."
                : run.Problem ?? "It stopped before it finished.",
                run.Transcript);
    }

    /// <summary>
    /// One finished step, as the window shows it.
    /// </summary>
    /// <remarks>
    /// The only place "it ran" and "it was checked" become a colour: a step that ran unchecked must
    /// never be the same green as one that was checked.
    /// </remarks>
    private static RunStep Line(StepReport step)
    {
        var (said, mood) = step.End switch
        {
            StepEnd.Checked => ("Done, and checked.", StepMood.Verified),
            StepEnd.PartlyChecked => ("Done. Part of it was checked.", StepMood.Unverified),
            StepEnd.NotChecked => ("Done, but it can't be checked.", StepMood.Unverified),
            StepEnd.SkippedFailure => ($"Didn't work, so it was skipped. {step.Reason}", StepMood.Failed),
            StepEnd.Failed => ($"Didn't work. {step.Reason}", StepMood.Failed),
            StepEnd.Stopped => ("Stopped here.", StepMood.Idle),
            _ => ("Done.", StepMood.Unverified),
        };

        return new RunStep(Now(), $"Step {step.Index + 1}: {step.Summary}", mood, said);
    }

    private static string Now() => DateTimeOffset.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    public IReadOnlyList<PlanVersionInfo> History(string fileName)
    {
        var current = ReadCurrent(fileName);
        var currentHash = current is null ? null : AutomationStore.HashOf(current);

        var history = new List<PlanVersionInfo>();
        var markedCurrent = false;
        var kept = versions.History(fileName);
        var texts = kept.Select(v => versions.Read(fileName, v.Id)).ToList();

        for (var i = 0; i < kept.Count; i++)
        {
            var v = kept[i];

            // Only the newest match is labelled as current. Reverting a plan leaves two snapshots
            // holding identical content, and marking both would offer two answers to "which one
            // is on disk" while making neither restorable.
            var isCurrent = !markedCurrent
                && currentHash is not null
                && string.Equals(v.ContentHash, currentHash, StringComparison.OrdinalIgnoreCase);

            markedCurrent |= isCurrent;

            history.Add(new PlanVersionInfo(
                v.Id,
                v.When,
                v.When.ToString("d MMM HH:mm", CultureInfo.InvariantCulture),
                isCurrent,
                i + 1 < kept.Count && texts[i] is { } now && texts[i + 1] is { } before
                    ? DescribeChanges(before, now)
                    : null,
                IsFirst: i == kept.Count - 1));
        }

        return history;
    }

    public IReadOnlyList<string>? DescribeChanges(string before, string after) =>
        PlanChanges.Describe(before, after, policy);

    public string? ReadVersion(string fileName, string versionId) =>
        versions.Read(fileName, versionId);

    public string? ReadCurrent(string fileName)
    {
        var automation = Find(fileName);

        if (automation is null)
        {
            return null;
        }

        try
        {
            return File.ReadAllText(automation.Path);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Put a past version back on disk.
    /// </summary>
    /// <remarks>
    /// Validated before it is written, exactly as a pasted plan is. A version was valid when it
    /// was captured, but the schema may have moved since, and restoring something the current
    /// validator rejects would leave an automation that cannot run and no obvious way back.
    /// <para>
    /// Approval is deliberately not carried over. Restoring changes what is on disk, and the
    /// point of the gate is that a person reads what is about to become live — including when
    /// what is about to become live is something they wrote last week.
    /// </para>
    /// </remarks>
    public string? RestoreVersion(string fileName, string versionId)
    {
        var content = versions.Read(fileName, versionId);

        return content is null
            ? "That version is no longer stored."
            : Write(fileName, content, "Restored");
    }

    public string? ReplacePlan(string fileName, string json) => Write(fileName, json, "Replaced");

    public string? ExistingFileFor(string json)
    {
        if (ValidatePlan(json).Count > 0)
        {
            return null;
        }

        try
        {
            var plan = JsonSerializer.Deserialize<Automation>(json, DslJson.Options);
            var fileName = $"{Slug(plan?.Name)}.json";

            return Find(fileName) is null ? null : fileName;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string? Write(string fileName, string json, string verb)
    {
        var problems = ValidatePlan(json);

        if (problems.Count > 0)
        {
            return string.Join(Environment.NewLine, problems.Take(5));
        }

        var automation = Find(fileName);

        if (automation is null)
        {
            return $"{fileName} is no longer in the automations folder.";
        }

        try
        {
            File.WriteAllText(automation.Path, json.Trim() + Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not write {fileName}: {ex.Message}";
        }

        AgentLog.Line($"{verb} {fileName}. It needs approving again before it can run.");
        rebind();
        return null;
    }

    private StoredAutomation? Find(string fileName) =>
        store.Load(AgentPaths.Automations)
            .FirstOrDefault(a =>
                string.Equals(a.FileName, fileName, StringComparison.OrdinalIgnoreCase));

    public RunReport? LastRun(string fileName)
    {
        if (lastRuns.Find(fileName) is not { } run)
        {
            return null;
        }

        var plan = Find(fileName)?.Plan;

        return new RunReport(
            Ago(run.When),
            run.Succeeded,
            run.Stopped,
            run.Problem,
            run.FailedStep,
            run.SkippedSteps,
            plan is null ? [] : [.. (StepLocator.Steps(plan, policy) ?? []).Select(Show)],
            plan is null || LastRuns.StepsKey(plan) != run.Steps,
            run.Transcript);
    }

    public IDisposable SuspendHotkeys() => suspendHotkeys();

    public bool AutostartEnabled
    {
        get => Autostart.IsEnabled();

        set
        {
            var error = value ? Autostart.Enable() : Autostart.Disable();

            if (error is not null)
            {
                AgentLog.Line($"Autostart change failed: {error}");
            }
        }
    }

    public IReadOnlyList<DashboardEntry> Load() =>
    [
        .. store.Load(AgentPaths.Automations).Select(a => new DashboardEntry(
            a.FileName,
            a.Plan?.Name is { Length: > 0 } name ? name : a.FileName,
            a.Plan is { } plan ? PlanRenderer.DescribeTrigger(plan.Trigger) : "—",
            StateOf(a),
            a.IsEnabled,
            a.IsRunnable,
            a.Status != ApprovalStatus.Approved && a.Validation.IsValid && a.Plan is not null,
            a.Plan is { } p ? PlanRenderer.Explain(p, policy.PickedApps) : Problems(a),
            a.Plan is { } s ? PlanSummary.Steps(s, policy) : [],
            a.Plan is { } o ? PlanSummary.OneLine(o, policy) : "",
            Describe(lastRuns.Find(a.FileName)),
            a.Health switch
            {
                AutomationHealth.Works => HealthState.Works,
                AutomationHealth.NotWorking => HealthState.NotWorking,
                _ => HealthState.Untested,
            },
            a.HealthNote,
            a.Validation.IsValid && a.Plan is not null && a.Status == ApprovalStatus.Approved,
            lastRuns.Find(a.FileName)?.Problem,
            a.Plan is { } t ? TakesOver(t.Trigger.Keys) : null)),
    ];

    public DeleteResult Delete(string fileName)
    {
        if (store.Delete(AgentPaths.Automations, fileName, out var deleted) is { } problem)
        {
            AgentLog.Line(problem);
            rebind();
            return new DeleteResult(problem, null);
        }

        // Kept by file name like the rest, so it would show up on the next one saved under it.
        var lastRun = lastRuns.Forget(fileName);

        AgentLog.Line($"Deleted {fileName}.");
        rebind();

        return new DeleteResult(null, () =>
        {
            var refusal = store.Undelete(deleted!);

            if (refusal is null && lastRun is not null)
            {
                lastRuns.Restore(fileName, lastRun);
            }

            AgentLog.Line(refusal ?? $"Put {fileName} back.");
            rebind();
            return refusal;
        });
    }

    public void SetHealth(string fileName, HealthState state, string? note)
    {
        var automation = store.Load(AgentPaths.Automations)
            .FirstOrDefault(a =>
                string.Equals(a.FileName, fileName, StringComparison.OrdinalIgnoreCase));

        if (automation is null)
        {
            return;
        }

        store.SetHealth(
            automation,
            state switch
            {
                HealthState.Works => AutomationHealth.Works,
                HealthState.NotWorking => AutomationHealth.NotWorking,
                _ => AutomationHealth.Untested,
            },
            note);

        AgentLog.Line($"{fileName} marked {state}{(note is { Length: > 0 } ? $": {note}" : "")}.");

        // No rebind. This is an opinion, not a permission — nothing about what may run changed.
    }

    public void SetEnabled(string fileName, bool enabled)
    {
        store.SetEnabled(fileName, enabled);
        rebind();
    }

    public void Approve(string fileName)
    {
        var automation = store.Load(AgentPaths.Automations)
            .FirstOrDefault(a => string.Equals(a.FileName, fileName, StringComparison.OrdinalIgnoreCase));

        if (automation is null)
        {
            return;
        }

        store.Approve(automation);
        rebind();
    }

    public void Reload() => rebind();

    public void OpenAutomationsFolder() => Shell.Open(AgentPaths.Automations);

    public void OpenLog() => Shell.Open(AgentLog.Path);

    public IReadOnlyList<string> ValidatePlan(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return ["Paste the JSON first."];
        }

        var result = PlanValidator.Validate(json, policy);
        return result.IsValid ? [] : [.. result.Errors.Select(e => e.ToPlainText())];
    }

    public string ExplainPlan(string json)
    {
        var problems = ValidatePlan(json);

        if (problems.Count > 0)
        {
            return string.Join(Environment.NewLine, problems.Take(5));
        }

        try
        {
            var plan = JsonSerializer.Deserialize<Automation>(json, DslJson.Options);
            return plan is null ? "The plan could not be read." : PlanRenderer.Explain(plan, policy.PickedApps);
        }
        catch (JsonException ex)
        {
            return $"The plan could not be read: {ex.Message}";
        }
    }

    /// <summary>
    /// Write a pasted plan into the automations folder.
    /// </summary>
    /// <remarks>
    /// Validated before it is written, never after. A file that lands in the watched folder is
    /// something the store must classify and the user must eventually approve, and writing
    /// something known to be broken just to report it back would leave litter behind on every
    /// mistake.
    /// </remarks>
    public string? SavePlan(string json)
    {
        var problems = ValidatePlan(json);

        if (problems.Count > 0)
        {
            return string.Join(Environment.NewLine, problems.Take(5));
        }

        Automation plan;

        try
        {
            plan = JsonSerializer.Deserialize<Automation>(json, DslJson.Options)!;
        }
        catch (JsonException ex)
        {
            return $"The plan could not be read: {ex.Message}";
        }

        var path = Path.Combine(AgentPaths.Automations, $"{Slug(plan.Name)}.json");

        if (File.Exists(path))
        {
            return $"{Path.GetFileName(path)} already exists. Rename the automation, or edit the "
                   + "existing file in the automations folder.";
        }

        try
        {
            Directory.CreateDirectory(AgentPaths.Automations);
            File.WriteAllText(path, json.Trim() + Environment.NewLine);
        }
        catch (IOException ex)
        {
            return $"Could not save: {ex.Message}";
        }
        catch (UnauthorizedAccessException ex)
        {
            return $"Could not save: {ex.Message}";
        }

        AgentLog.Line($"Saved a new automation: {Path.GetFileName(path)}");
        rebind();
        return null;
    }


    public HotkeyAvailability CheckHotkey(string fileName, IReadOnlyList<KeyName> keys)
    {
        var availability = CheckBinding(fileName, keys);

        if (!availability.CanBind || TakesOver(keys) is not { } warning)
        {
            return availability;
        }

        // Still bindable: it is the person's keyboard. They only have to know first.
        var free = CommonShortcuts.Alternatives(keys)
            .FirstOrDefault(c => CheckBinding(fileName, c).CanBind);

        return new HotkeyAvailability(
            true,
            free is null
                ? warning
                : $"{warning} {PlanRenderer.DescribeTrigger(new Trigger { Keys = free })} is free.",
            IsWarning: true,
            free);
    }

    /// <summary>What a hotkey on these keys takes from other apps, or null if nothing common.</summary>
    private static string? TakesOver(IReadOnlyList<KeyName> keys)
    {
        if (CommonShortcuts.NormalUse(keys) is not { } use)
        {
            return null;
        }

        var chord = PlanRenderer.DescribeTrigger(new Trigger { Keys = HotkeyChord.Normalise(keys) });

        return $"Most apps use {chord} for {use}. While this hotkey is on, {chord} won't do that "
            + "in any app.";
    }

    /// <summary>Whether a chord could be bound, with no opinion on whether it should be.</summary>
    private HotkeyAvailability CheckBinding(string fileName, IReadOnlyList<KeyName> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        if (keys.Count == 0)
        {
            return new HotkeyAvailability(false, "Press a combination.");
        }

        // The same rule the validator applies, so the answer here cannot disagree with the
        // answer on save.
        if (HotkeyChord.Problems(keys) is { Count: > 0 } problems)
        {
            return new HotkeyAvailability(false, problems[0]);
        }

        // No separate panic-chord test here any more: HotkeyChord.Problems above owns that rule
        // now, so the dashboard and the validator cannot disagree about it. They did — the
        // dashboard refused the panic chord while hand-authored JSON sailed through, which is the
        // drift HotkeyChord was extracted to prevent.
        var chord = HotkeyChord.Normalise(keys);
        var rendered = PlanRenderer.DescribeTrigger(new Trigger { Keys = chord });

        // Checked before probing, and load-bearing rather than a nicety. While the capture window
        // is open every hotkey is released, so a chord another automation owns probes as *free* —
        // the store is the only remaining source of truth about our own bindings, and naming the
        // automation is the one diagnosis the API structurally cannot give anyway.
        foreach (var other in store.Load(AgentPaths.Automations))
        {
            if (other.Plan is not { } plan
                || string.Equals(other.FileName, fileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (Same(chord, HotkeyChord.Normalise(plan.Trigger.Keys)))
            {
                var name = plan.Name is { Length: > 0 } n ? n : other.FileName;
                return new HotkeyAvailability(false, $"{rendered} is already used by {name}.");
            }
        }

        var current = store.Load(AgentPaths.Automations)
            .FirstOrDefault(a =>
                string.Equals(a.FileName, fileName, StringComparison.OrdinalIgnoreCase))
            ?.Plan;

        if (current is not null && Same(chord, HotkeyChord.Normalise(current.Trigger.Keys)))
        {
            return new HotkeyAvailability(true, $"{rendered} — already its hotkey.");
        }

        var result = probe(chord);

        // Deliberately not promising more than the OS knows. A chord held by a low-level
        // keyboard hook reports as free here and then never fires, so "available" is the
        // strongest honest word.
        return result.Registered
            ? new HotkeyAvailability(true, $"{rendered} is available.")
            : new HotkeyAvailability(false, $"{rendered} — {result.Describe()}");
    }

    /// <summary>
    /// Write a new trigger into the plan, carrying its approval across.
    /// </summary>
    /// <remarks>
    /// Approval is granted against the file's content hash, so changing the trigger revokes it —
    /// which is right when a file changes underneath the user, and wrong here. The user just
    /// asked for this change, in this window, and nothing about what the automation *does* has
    /// moved; making them re-read the whole plan to rebind a key would teach them to click past
    /// the one prompt that stops a dropped file running on a keypress. The approval is re-granted
    /// only because this code made the edit and knows it touched nothing else.
    /// </remarks>
    public string? SetHotkey(string fileName, IReadOnlyList<KeyName> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var availability = CheckHotkey(fileName, keys);

        if (!availability.CanBind)
        {
            return availability.Message;
        }

        var automation = store.Load(AgentPaths.Automations)
            .FirstOrDefault(a =>
                string.Equals(a.FileName, fileName, StringComparison.OrdinalIgnoreCase));

        if (automation is null)
        {
            return $"{fileName} is no longer in the automations folder.";
        }

        var wasApproved = automation.Status == ApprovalStatus.Approved;
        var chord = HotkeyChord.Normalise(keys);

        try
        {
            var onDisk = File.ReadAllText(automation.Path);

            // The bytes must still be the bytes whose approval was just checked.
            //
            // This used to read the file *after* recording wasApproved from an earlier snapshot,
            // then re-approve whatever it had written. The comment below claimed this code "knows
            // it touched nothing else" — it did not know that. Anything able to write the
            // automations folder, which is precisely the dropper trust-on-first-use exists to stop,
            // could swap an approved plan's body and win the race on the next rebind, and the
            // swapped body would be signed without the user ever seeing it.
            if (!string.Equals(
                    AutomationStore.HashOf(onDisk),
                    automation.ContentHash,
                    StringComparison.OrdinalIgnoreCase))
            {
                return $"{fileName} changed on disk while it was being rebound. Nothing was "
                     + "written. Reload and try again — and read the plan, because this is what a "
                     + "file being edited underneath you looks like.";
            }

            var node = JsonNode.Parse(onDisk)
                ?? throw new JsonException("The plan is empty.");

            node["trigger"]!["keys"] = new JsonArray(
                [.. chord.Select(k => JsonValue.Create(WireName.Of(k)))]);

            File.WriteAllText(
                automation.Path,
                node.ToJsonString(new JsonSerializerOptions { WriteIndented = true })
                + Environment.NewLine);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return $"Could not rewrite {fileName}: {ex.Message}";
        }

        if (wasApproved)
        {
            var rewritten = store.Load(AgentPaths.Automations)
                .FirstOrDefault(a =>
                    string.Equals(a.FileName, fileName, StringComparison.OrdinalIgnoreCase));

            if (rewritten is not null && rewritten.Validation.IsValid)
            {
                store.Approve(rewritten);
            }
        }

        AgentLog.Line(
            $"{fileName} rebound to {PlanRenderer.DescribeTrigger(new Trigger { Keys = chord })}.");

        rebind();
        return null;
    }

    // ----------------------------------------------------------------------------- builder
    //
    // Thin by design: the catalog, compile, decompile and error mapping are DraftCompiler's, in
    // Core and tested on Linux; approval-on-save is AutomationStore's. What is here is translation
    // between the UI's records and Core's, and the agent-only facts — which apps are installed,
    // the settings file, the folder, rebinding.

    public IReadOnlyList<BuilderActionGroup> BuilderActions() =>
    [
        .. ActionCatalog.All
            .GroupBy(e => e.Group)
            .OrderBy(g => g.Key)
            .Select(g => new BuilderActionGroup(
                g.Key.ToString(),
                [
                    .. g.Select(e => new BuilderAction(
                        e.Id,
                        e.Title,
                        e.Description,
                        [
                            .. e.Fields.Select(f => new BuilderField(
                                f.Name,
                                f.Label,
                                KindOf(f.Kind),
                                f.Required,
                                f.Default,
                                [
                                    .. f.Options.Select(o => new BuilderChoice(
                                        o.Value,
                                        o.Label,
                                        !f.OptionsAreApps
                                            || CatalogApps.Find(o.Value) is null
                                            || apps.Resolve(o.Value) is not null)),
                                ],
                                f.Help,
                                f.NeedsProcess,
                                f.TakesPath,
                                f.IsPicture)),
                        ],
                        e.Keywords)),
                ])),
    ];

    private static BuilderFieldKind KindOf(FieldKind kind) => kind switch
    {
        FieldKind.App => BuilderFieldKind.App,
        FieldKind.Folder => BuilderFieldKind.Folder,
        FieldKind.File => BuilderFieldKind.File,
        FieldKind.Path => BuilderFieldKind.Path,
        FieldKind.Url => BuilderFieldKind.Url,
        FieldKind.Text => BuilderFieldKind.Text,
        FieldKind.Seconds => BuilderFieldKind.Seconds,
        FieldKind.Choice => BuilderFieldKind.Choice,
        FieldKind.Bool => BuilderFieldKind.Bool,
        FieldKind.Keys => BuilderFieldKind.Keys,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A field kind the UI cannot show."),
    };

    public IReadOnlyList<BuilderApp> BuilderApps() =>
    [
        .. CatalogApps.All
            .Where(a => policy.KnownApps.Contains(a.Name))
            .OrderBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(a => new BuilderApp(
                a.Name, a.DisplayName, apps.Resolve(a.Name) is not null, a.ProcessName is not null)),
        .. AgentStore.PickedApps.All
            .OrderBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(a => Offer(a, AppFinder.IsInstalled(a))),
    ];

    /// <summary>
    /// Apps seen in this session but not on the list yet. The builder can preview a step that uses
    /// one, and the user can test that draft. Nothing else can run it until <see cref="SaveDraft"/> puts
    /// it on the list.
    /// </summary>
    private readonly ConcurrentDictionary<string, PickedApp> offered = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The policy for drafts only. Files from the folder or a paste use the real one.</summary>
    private PolicyOptions DraftPolicy => policy with { PickedApps = new WithOffered(policy.PickedApps, offered) };

    private sealed class WithOffered(
        IPickedApps saved, ConcurrentDictionary<string, PickedApp> offered) : IPickedApps
    {
        public PickedApp? Find(string? name) =>
            name is null ? null : saved.Find(name) ?? offered.GetValueOrDefault(name);
    }

    public async Task<IReadOnlyList<BuilderApp>> FindAppsAsync()
    {
        var found = await Task.Run(() => AppFinder.Find(AgentLog.Line)).ConfigureAwait(false);
        var offers = new List<BuilderApp>();

        foreach (var app in found)
        {
            var (known, repeats) = apps.CompareToKnown(app);

            if (!repeats)
            {
                offered[app.Name] = app;
                offers.Add(Offer(app, isInstalled: true) with { Replaces = known });
            }
        }

        return offers;
    }

    public BrowsedApp AddBrowsedApp(string path)
    {
        var (app, refusal) = AppFinder.FromFile(path);

        if (app is null)
        {
            return new BrowsedApp(null, refusal);
        }

        // The same program may already be in the list under its Start menu name. Use that entry
        // rather than add a second one.
        if (apps.CompareToKnown(app) is { Repeats: true, Known: { } known }
            && BuilderApps().FirstOrDefault(a => a.Name == known) is { } wellKnown)
        {
            return new BrowsedApp(wellKnown, null);
        }

        if (AgentStore.PickedApps.All.Concat(offered.Values).FirstOrDefault(app.IsSameProgramAs) is { } same)
        {
            return new BrowsedApp(Offer(same, isInstalled: true), null);
        }

        offered[app.Name] = app;
        return new BrowsedApp(Offer(app, isInstalled: true), null);
    }

    private static BuilderApp Offer(PickedApp app, bool isInstalled) =>
        new(
            app.Name,
            app.DisplayName,
            isInstalled,
            app.ProcessName is not null,
            app.Location,
            app.Kind == PickedAppKind.Desktop);

    /// <summary>
    /// Put the apps this draft's form steps open on this PC's list. Null, or why that failed.
    /// </summary>
    private string? KeepPickedApps(BuilderDraft draft) => AgentStore.PickedApps.Add(NewlyPicked(draft));

    /// <summary>Apps picked in this session that this draft's form steps open.</summary>
    /// <remarks>
    /// Form steps only. An app named in an advanced step's JSON was typed or pasted, not picked.
    /// </remarks>
    private List<PickedApp> NewlyPicked(BuilderDraft draft) =>
    [
        .. (draft.Steps ?? [])
            .Where(s => s.AdvancedJson is null)
            .SelectMany(s => (ActionCatalog.Find(s.ActionId)?.Fields ?? [])
                .Where(f => f.Kind == FieldKind.App)
                .Select(f => s.Values?.GetValueOrDefault(f.Name)))
            .OfType<string>()
            .Select(name => offered.GetValueOrDefault(name.Trim()))
            .OfType<PickedApp>(),
    ];

    public IReadOnlyList<string> AllowedRoots() => policy.Roots;

    public FolderOffer? FolderToAllow(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (!WindowsPath.IsAbsolute(path) || policy.Roots.Any(root => WindowsPath.IsUnder(path, root)))
        {
            return null;
        }

        var folder = AllowedFolderRules.Clean(path);

        if (AgentStore.Folders.Refuse(folder) is not { } refusal)
        {
            return new FolderOffer(folder, null);
        }

        // Perhaps a file. Offer the folder it is in. Not looked for on a network, where a computer that
        // is switched off can take a minute to say so.
        if (refusal != AllowedFolderRules.NetworkRefusal
            && File.Exists(folder)
            && Path.GetDirectoryName(folder) is { } parent)
        {
            return new FolderOffer(parent, AgentStore.Folders.Refuse(parent));
        }

        return new FolderOffer(folder, refusal);
    }

    public IReadOnlyList<string> AddedFolders() => policy.AddedFolders.All;

    public string? AllowFolder(string folder)
    {
        if (policy.Roots.Any(root => WindowsPath.IsUnder(folder, root)))
        {
            return "Hotkeys can use that folder already.";
        }

        return Changed(AgentStore.Folders.Add(folder), $"Allowed the folder {folder}.");
    }

    public string? RemoveFolder(string folder) =>
        Changed(AgentStore.Folders.Remove(folder), $"Stopped allowing the folder {folder}.");

    /// <summary>Record a change to the allowed folders and check every automation against it.</summary>
    private string? Changed(string? refusal, string done)
    {
        if (refusal is null)
        {
            AgentLog.Line(done);
            rebind();
        }

        return refusal;
    }

    public IReadOnlyList<BuilderExample> Examples() =>
    [
        .. Core.Catalog.Examples.All(policy.AllowedRoots[0])
            .Select(e => new BuilderExample(e.Description, ToBuilder(e.Draft, revision: null))),
    ];

    public DraftPreview PreviewDraft(BuilderDraft draft, string? replacingFileName)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var compiled = CompileDraft(draft, replacingFileName, out var problems);

        return new DraftPreview(
            compiled.Plan is { Actions.Count: > 0 } plan ? PlanRenderer.Explain(plan, DraftPolicy.PickedApps) : null,
            problems,
            [
                .. compiled.Steps.Select(Show),
            ],
            problems.Count == 0 && compiled.CanSave,
            problems.Count == 0 && IsTested(compiled, replacingFileName));
    }

    private static StepPreview Show(CompiledStep step) => new(
        step.Step,
        step.Summary,
        step.Verification switch
        {
            StepVerification.Verified => StepCheck.Verified,
            StepVerification.PartlyVerified => StepCheck.PartlyVerified,
            StepVerification.Unverified => StepCheck.Unverified,
            StepVerification.NothingToVerify => StepCheck.NothingToCheck,
            _ => StepCheck.Incomplete,
        });

    public DraftSaveResult SaveDraft(BuilderDraft draft, string? replacingFileName)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var compiled = CompileDraft(draft, replacingFileName, out var problems);

        if (problems.Count > 0 || !compiled.CanSave || compiled.Json is not { } json)
        {
            return new DraftSaveResult(
                null,
                problems.Count > 0 ? problems : [new DraftProblem(null, null, "The automation is not complete yet.")]);
        }

        var replacing = replacingFileName is not null;
        var fileName = replacingFileName ?? $"{Slug(draft.Name)}.json";

        if (replacing && Find(fileName) is null)
        {
            return Refused(null, null, $"{fileName} is no longer in the automations folder.");
        }

        if (!replacing && File.Exists(Path.Combine(AgentPaths.Automations, fileName)))
        {
            return Refused(null, "name", $"An automation saved as {fileName} already exists. Choose a different name.");
        }

        // The validator knows nothing about other automations or the OS, so a chord that clashes
        // is caught here, before saving, rather than discovered as a hotkey that never fires.
        var availability = CheckHotkey(fileName, draft.Hotkey ?? []);
        if (!availability.CanBind)
        {
            return Refused(null, "hotkey", availability.Message);
        }

        if (replacing && string.IsNullOrEmpty(draft.Revision))
        {
            return Refused(null, null, $"Open {fileName} again from the list before saving it.");
        }

        // Before the save, which checks the plan against this PC's list.
        if (KeepPickedApps(draft) is { } notKept)
        {
            return Refused(null, null, notKept);
        }

        if (store.SaveFromBuilderAndApprove(AgentPaths.Automations, fileName, json, replacing, draft.Revision) is { } why)
        {
            return Refused(null, null, why);
        }

        AgentLog.Line(
            $"{(replacing ? "Updated" : "Created")} {fileName} in the builder; approved on save.");
        CarryOverTested(fileName, json);
        rebind();
        return new DraftSaveResult(fileName, []);

        static DraftSaveResult Refused(int? step, string? field, string message) =>
            new(null, [new DraftProblem(step, field, message)]);
    }

    /// <summary>
    /// Open an approved automation in the builder.
    /// </summary>
    /// <remarks>
    /// Only approved ones. Saving from the builder approves what it saves, so opening a dropped,
    /// never-reviewed file here and pressing Save would turn the builder into a way around
    /// trust-on-first-use — the risk PLAN.md control 4 guards against. A plan has to pass the ordinary
    /// approval once before the builder will touch it.
    /// </remarks>
    public DraftLoadResult LoadDraft(string fileName)
    {
        var automation = Find(fileName);

        if (automation is null)
        {
            return new DraftLoadResult(null, $"{fileName} is no longer in the automations folder.", 0);
        }

        if (!automation.Validation.IsValid || automation.Plan is null)
        {
            return new DraftLoadResult(
                null, "There is a problem in this automation's file, so it can't be edited here. Open the automations folder to fix the file.", 0);
        }

        if (automation.Status != ApprovalStatus.Approved)
        {
            return new DraftLoadResult(
                null,
                "Review and approve this automation first. The builder edits automations you have "
                + "already read and approved.",
                0);
        }

        var draft = DraftCompiler.Decompile(automation.Plan, policy);

        var form = ToBuilder(draft, automation.ContentHash);

        return new DraftLoadResult(form, null, form.Steps.Count(s => s.IsAdvanced));
    }

    private static BuilderDraft ToBuilder(Draft draft, string? revision) => new(
        draft.Name,
        draft.Description,
        draft.Hotkey,
        [.. draft.Steps.Select(step => step switch
        {
            CatalogStep c => new BuilderStep(c.CatalogId, c.Values, c.KeepGoing),
            AdvancedStep a => new BuilderStep(
                null,
                new Dictionary<string, string>(),
                false,
                JsonSerializer.Serialize(a.Actions, DslJson.Indented)),
            _ => throw new InvalidOperationException($"Unknown draft step {step.GetType().Name}."),
        })],
        draft.ExtraVariables.Count == 0 ? null : JsonSerializer.Serialize(draft.ExtraVariables, DslJson.Options),
        revision);

    public StepLimit GetStepLimit() =>
        new(
            settings.Read().MaxSteps,
            BuilderSettings.MaxStepsRange.Min,
            BuilderSettings.MaxStepsRange.Max,
            BuilderSettings.DefaultMaxSteps);

    public string? SetMaxSteps(int value)
    {
        var refusal = settings.Write(settings.Read() with { MaxSteps = value });

        if (refusal is null)
        {
            AgentLog.Line($"Maximum steps per automation set to {value}.");
        }

        return refusal;
    }

    /// <summary>
    /// Turn the UI's draft into Core's and compile it, collecting every problem in the UI's terms.
    /// </summary>
    private DraftCompilation CompileDraft(
        BuilderDraft draft, string? replacingFileName, out IReadOnlyList<DraftProblem> problems) =>
        CompileDraft(draft, replacingFileName, out problems, out _);

    private DraftCompilation CompileDraft(
        BuilderDraft draft,
        string? replacingFileName,
        out IReadOnlyList<DraftProblem> problems,
        out Draft source)
    {
        var found = new List<DraftProblem>();
        var unreadable = new HashSet<int>();
        var steps = new List<DraftStep>();

        for (var i = 0; i < (draft.Steps ?? []).Count; i++)
        {
            var step = draft.Steps![i];

            if (step.AdvancedJson is not { } raw)
            {
                steps.Add(new CatalogStep(
                    step.ActionId ?? "",
                    step.Values ?? new Dictionary<string, string>(),
                    step.KeepGoingOnError));
                continue;
            }

            try
            {
                var actions = JsonSerializer.Deserialize<List<HotkeyAction>>(raw, DslJson.Options);
                steps.Add(new AdvancedStep(actions ?? []));
            }
            catch (JsonException ex)
            {
                unreadable.Add(i);
                found.Add(new DraftProblem(i, null, $"This step's JSON could not be read: {ex.Message}"));
                steps.Add(new AdvancedStep([]));
            }
        }

        IReadOnlyList<VariableDeclaration> extra = [];

        if (draft.AdvancedVariables is { Length: > 0 } variables)
        {
            try
            {
                extra = JsonSerializer.Deserialize<List<VariableDeclaration>>(variables, DslJson.Options) ?? [];
            }
            catch (JsonException ex)
            {
                found.Add(new DraftProblem(null, null, $"The advanced variables could not be read: {ex.Message}"));
            }
        }

        source = new Draft
        {
            Name = draft.Name ?? "",
            Description = draft.Description,
            Hotkey = draft.Hotkey ?? [],
            Steps = steps,
            ExtraVariables = extra,
        };

        var compiled = DraftCompiler.Compile(
            source,
            new CompileOptions
            {
                Policy = DraftPolicy,
                MaxSteps = settings.Read().MaxSteps,
                BaselineStepCount = BaselineSteps(replacingFileName),
                MaxRunDuration = ExecutionLimits.Default.MaxDuration,
            });

        found.AddRange(compiled.Errors
            .Where(e => !(e.Step is { } s && unreadable.Contains(s) && e.Field is null))
            .Select(e => new DraftProblem(e.Step, e.Field, e.Message)));

        problems = found;
        return compiled;
    }

    /// <summary>How many steps the automation being edited has now, so the limit never locks it.</summary>
    private int BaselineSteps(string? fileName) =>
        fileName is not null && Find(fileName)?.Plan is { } plan
            ? DraftCompiler.Decompile(plan, policy).Steps.Count
            : 0;

    private static bool Same(IReadOnlyList<KeyName> a, IReadOnlyList<KeyName> b) =>
        a.Count == b.Count && a.SequenceEqual(b);

    /// <summary>How long ago, in a few words.</summary>
    private static string Ago(DateTimeOffset when)
    {
        var ago = DateTimeOffset.Now - when;

        return ago.TotalMinutes switch
        {
            < 1 => "just now",
            < 60 => $"{(int)ago.TotalMinutes} min ago",
            < 24 * 60 => $"{(int)ago.TotalHours} h ago",
            _ => when.ToLocalTime().ToString("d MMM", CultureInfo.InvariantCulture),
        };
    }

    /// <summary>The last run in a few words, for the row.</summary>
    private static string? Describe(LastRun? run)
    {
        if (run is null)
        {
            return null;
        }

        var when = Ago(run.When);

        // Unchecked steps are still called out rather than folded into "ran", because an
        // automation that reports success while doing nothing is the failure this product is most
        // prone to — but in words, not as "unverified".
        return run switch
        {
            { Stopped: true } => $"Stopped · {when}",
            { Succeeded: false } => $"Didn't finish · {when}",
            { SkippedSteps.Count: > 0 } => $"Ran {when} · skipped a step that didn't work",
            // No count: the run counts actions, and a wait is one, while the builder says a wait
            // has nothing to check. A number here would disagree with the preview.
            { Unverified: > 0 } => $"Ran {when} · some steps couldn't be checked",
            _ => $"Ran {when}",
        };
    }

    /// <summary>
    /// Why an automation is or is not running, for the dashboard row.
    /// </summary>
    /// <remarks>
    /// Deliberately not <see cref="StoredAutomation.Blocker"/>, which the CLI and the agent log
    /// share and which can stay terse and technical ("invalid — 2 problem(s)"). The row is read
    /// by someone who built this in a form and has never seen the plan.
    /// </remarks>
    private static string StateOf(StoredAutomation a)
    {
        if (!a.Validation.IsValid || a.Plan is null)
        {
            var n = a.Validation.Errors.Count;
            return !a.IsEnabled ? "Off"
                : n <= 1 ? "Something in it needs fixing before it can run"
                : $"{n} things in it need fixing before it can run";
        }

        // One state, whichever way the switch is: nobody has said yet that this version may run.
        return a.Status switch
        {
            ApprovalStatus.New => "Waiting for review",
            ApprovalStatus.Changed => "Waiting for review. It was changed outside the app",
            _ => a.IsEnabled ? "Ready" : "Off",
        };
    }

    private static string Problems(StoredAutomation automation) =>
        automation.Validation.Errors.Count == 0
            ? "This file could not be read."
            : string.Join(
                Environment.NewLine,
                automation.Validation.Errors.Select(e => e.ToPlainText()));

    /// <summary>Turn a plan name into a safe file name.</summary>
    private static string Slug(string? name)
    {
        var text = (name ?? "").Trim();
        var slug = new StringBuilder(text.Length);

        foreach (var character in text)
        {
            if (char.IsLetterOrDigit(character))
            {
                slug.Append(char.ToLowerInvariant(character));
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var result = slug.ToString().Trim('-');
        return result.Length == 0 ? "automation" : result;
    }
}
