using Thirdkey.Core.Dsl;

namespace Thirdkey.Ui;

/// <summary>One row in the dashboard.</summary>
/// <param name="FileName">Identity, and what the store keys on.</param>
/// <param name="Name">The plan's human name, or the file name if it has none.</param>
/// <param name="Chord">Rendered trigger, for display.</param>
/// <param name="State">Why it is or is not running, phrased for a person.</param>
/// <param name="IsEnabled">The user's switch.</param>
/// <param name="IsLive">Enabled, approved, valid, and holding its hotkey right now.</param>
/// <param name="NeedsApproval">True when reading and approving is what unblocks it.</param>
/// <param name="Preview">The rendered plan, shown before approving.</param>
/// <param name="Steps">What it does, one plain line per step. Empty if it cannot be read.</param>
/// <param name="Summary">The same on one line.</param>
/// <param name="LastRun">A short description of the last run, or null if it has not run.</param>
/// <param name="Health">The user's verdict on whether it works.</param>
/// <param name="HealthNote">What they said was wrong, if they said anything.</param>
/// <param name="CanTestRun">
/// Whether running it on demand is possible: valid, and approved. Deliberately ignores whether
/// something else is running, which changes by the second and would make the button flicker in
/// and out; that case is caught when the button is pressed instead.
/// </param>
/// <param name="LastProblem">Why the last run did not finish, in plain words, or null.</param>
/// <param name="HotkeyWarning">What its hotkey takes from other apps, or null.</param>
public sealed record DashboardEntry(
    string FileName,
    string Name,
    string Chord,
    string State,
    bool IsEnabled,
    bool IsLive,
    bool NeedsApproval,
    string Preview,
    IReadOnlyList<string> Steps,
    string Summary,
    string? LastRun = null,
    HealthState Health = HealthState.Untested,
    string? HealthNote = null,
    bool CanTestRun = false,
    string? LastProblem = null,
    string? HotkeyWarning = null);

/// <summary>
/// Whether a person has confirmed an automation does what they meant.
/// </summary>
/// <remarks>
/// Not the same claim as the engine's "unverified", which is about whether a single action could
/// be checked. This is about whether the automation as a whole did the right thing, which no
/// amount of postconditions can establish.
/// </remarks>
public enum HealthState
{
    /// <summary>Never confirmed, or confirmed against a version that has since changed.</summary>
    Untested,

    /// <summary>The user has run it and says it does what they wanted.</summary>
    Works,

    /// <summary>The user has run it and says it does not.</summary>
    NotWorking,
}

/// <summary>One past version of a plan, for the history list.</summary>
/// <param name="Id">Opaque identifier, passed back to read or restore it.</param>
/// <param name="When">When this content was first seen.</param>
/// <param name="Summary">When that was, for the list.</param>
/// <param name="IsCurrent">True if this is what is on disk right now.</param>
/// <param name="Changes">
/// What it changed from the version before it, one line each. Null for the first version kept, or
/// when the two cannot be compared.
/// </param>
/// <param name="IsFirst">True for the oldest version kept.</param>
public sealed record PlanVersionInfo(
    string Id,
    DateTimeOffset When,
    string Summary,
    bool IsCurrent,
    IReadOnlyList<string>? Changes = null,
    bool IsFirst = false);

/// <summary>How an automation's last run went, for the Repair window.</summary>
/// <param name="When">When it ended, such as "5 min ago".</param>
/// <param name="Succeeded">Whether it got to the end.</param>
/// <param name="Stopped">Whether the person ended it.</param>
/// <param name="Problem">Why it did not finish, in plain words, or null.</param>
/// <param name="FailedStep">The zero-based step it stopped at, or null if not known.</param>
/// <param name="SkippedSteps">Zero-based steps that failed and were set to keep going.</param>
/// <param name="Steps">The automation's steps as they are now, with how far each can be checked.</param>
/// <param name="StepsChanged">Whether the steps were changed since, so step numbers may not match.</param>
/// <param name="Transcript">The execution log. Empty for a run from before the app last started.</param>
public sealed record RunReport(
    string When,
    bool Succeeded,
    bool Stopped,
    string? Problem,
    int? FailedStep,
    IReadOnlyList<int> SkippedSteps,
    IReadOnlyList<StepPreview> Steps,
    bool StepsChanged,
    string Transcript);

/// <summary>What deleting an automation did.</summary>
/// <param name="Problem">Why it was not deleted, or null if it was.</param>
/// <param name="Undo">
/// Puts it back as it was, approval and switch included. Returns null on success, or the reason it
/// could not. Null when nothing was deleted.
/// </param>
public sealed record DeleteResult(string? Problem, Func<string?>? Undo);

/// <summary>How one line of a live run should read.</summary>
public enum StepMood
{
    /// <summary>An action that has started and not yet finished. A caption, not a log line.</summary>
    Running,

    /// <summary>Finished, and the engine confirmed its effect.</summary>
    Verified,

    /// <summary>Finished without throwing, but nothing checked that it did anything.</summary>
    Unverified,

    /// <summary>Failed, or its postcondition did not hold.</summary>
    Failed,

    /// <summary>Not run, or stopped.</summary>
    Idle,
}

/// <summary>One line of a run as it happens.</summary>
/// <param name="Time">Clock time, for the timestamped transcript.</param>
/// <param name="Text">The line itself.</param>
/// <param name="Mood">How to colour the result.</param>
/// <param name="Result">How it ended, or null while it runs.</param>
public sealed record RunStep(string Time, string Text, StepMood Mood, string? Result = null);

/// <summary>How a test run ended.</summary>
/// <param name="Succeeded">True only if every action completed and no postcondition failed.</param>
/// <param name="Unverified">Actions that ran with nothing confirming they did anything.</param>
/// <param name="FailureReason">Why it stopped, when it did not finish.</param>
/// <param name="Transcript">The full log, verbatim.</param>
public sealed record TestRunResult(
    bool Succeeded, int Unverified, string? FailureReason, string Transcript);

/// <summary>What probing a chord found out.</summary>
/// <param name="CanBind">Whether saving this chord would work.</param>
/// <param name="Message">What to tell the user, whether or not it can be bound.</param>
/// <param name="IsWarning">
/// It can be bound, but other apps already use it for something people rely on, such as Ctrl+C.
/// </param>
/// <param name="Suggestion">A free combination to offer instead, or null.</param>
public sealed record HotkeyAvailability(
    bool CanBind,
    string Message,
    bool IsWarning = false,
    IReadOnlyList<KeyName>? Suggestion = null);

// ------------------------------------------------------------------------------------------
// The automation builder: hotkey + an ordered list of steps (docs/decisions.md).
// These records describe the form and carry what the user typed; they deliberately expose no DSL
// beyond the key names a hotkey is made of. Advanced steps carry their raw JSON as an opaque
// string, because showing and editing it as JSON is the whole of what the form does with them.
// ------------------------------------------------------------------------------------------

/// <summary>How the builder should ask for a field's value.</summary>
public enum BuilderFieldKind
{
    /// <summary>An app from <see cref="IDashboardHost.BuilderApps"/>; the value is its <c>Name</c>.</summary>
    App,

    /// <summary>A full folder path. Start the dialog in an allowed root.</summary>
    Folder,

    /// <summary>A full file path. Start the dialog in an allowed root.</summary>
    File,

    /// <summary>A full path to a file or a folder.</summary>
    Path,

    /// <summary>A web address starting with <c>https://</c> or <c>http://</c>.</summary>
    Url,

    /// <summary>Free text, taken verbatim (not trimmed).</summary>
    Text,

    /// <summary>Seconds as a decimal number with a dot, such as <c>1.5</c>.</summary>
    Seconds,

    /// <summary>One of <see cref="BuilderField.Choices"/>; the value is the choice's <c>Value</c>.</summary>
    Choice,

    /// <summary><c>true</c> or <c>false</c>, shown as a toggle.</summary>
    Bool,

    /// <summary>Keys to press together, as <c>KeyPress.Format</c> writes them, such as <c>CTRL+T</c>.</summary>
    Keys,
}

/// <summary>One option of a choice field.</summary>
/// <param name="Value">What to put in <see cref="BuilderStep.Values"/>.</param>
/// <param name="Label">What to show.</param>
/// <param name="IsInstalled">False if this is an app that was not found on this PC.</param>
public sealed record BuilderChoice(string Value, string Label, bool IsInstalled = true);

/// <summary>One field of an action's form.</summary>
/// <param name="Name">Key into <see cref="BuilderStep.Values"/>, and into <see cref="DraftProblem.Field"/>.</param>
/// <param name="Label">Shown next to the field.</param>
/// <param name="Kind">Which picker to show.</param>
/// <param name="Required">Whether it may be left empty.</param>
/// <param name="DefaultValue">Pre-fill with this, as text. Null for none.</param>
/// <param name="Choices">The options of a <see cref="BuilderFieldKind.Choice"/> field; empty otherwise.</param>
/// <param name="Help">One line of help under the field, or null.</param>
/// <param name="NeedsTargetableApp">
/// For an App field: offer only apps with <see cref="BuilderApp.CanTarget"/>, because this action
/// acts on the app's window or process rather than launching it. For a Bool field: it can only be on
/// for such an app.
/// </param>
/// <param name="NeedsPathApp">For an App field: offer only apps with <see cref="BuilderApp.TakesPath"/>.</param>
/// <param name="IsPicture">For a File field: offer only pictures.</param>
public sealed record BuilderField(
    string Name,
    string Label,
    BuilderFieldKind Kind,
    bool Required,
    string? DefaultValue,
    IReadOnlyList<BuilderChoice> Choices,
    string? Help,
    bool NeedsTargetableApp,
    bool NeedsPathApp = false,
    bool IsPicture = false);

/// <summary>One action the user can pick for a step.</summary>
/// <param name="Id">Stable id; what <see cref="BuilderStep.ActionId"/> holds.</param>
/// <param name="Title">What the picker shows, such as "Open an app".</param>
/// <param name="Description">One line under the title.</param>
/// <param name="Fields">The form, in display order. Empty for actions that need no target.</param>
/// <param name="Keywords">Other words the picker's search finds it by. Never shown.</param>
public sealed record BuilderAction(
    string Id,
    string Title,
    string Description,
    IReadOnlyList<BuilderField> Fields,
    IReadOnlyList<string> Keywords);

/// <summary>A heading in the action picker and the actions under it, in display order.</summary>
public sealed record BuilderActionGroup(string Name, IReadOnlyList<BuilderAction> Actions);

/// <summary>An app the App picker can offer.</summary>
/// <param name="Name">What to put in the field's value, such as <c>spotify</c>.</param>
/// <param name="DisplayName">What to show, such as "Spotify".</param>
/// <param name="IsInstalled">Whether it was found on this machine. Show the rest dimmed, not hidden.</param>
/// <param name="CanTarget">
/// Whether actions that switch to, close, maximize or wait for the app can use it. False where the
/// app's process cannot be named reliably (File Explorer, PowerShell, Teams, Outlook).
/// </param>
/// <param name="Location">What will be started, for an app found on this PC. Null for a known app.</param>
/// <param name="TakesPath">Whether it can be opened with a file or folder.</param>
/// <param name="Replaces">
/// The <c>Name</c> of a known app this is a working copy of. Offer this one in its place.
/// </param>
public sealed record BuilderApp(
    string Name,
    string DisplayName,
    bool IsInstalled,
    bool CanTarget,
    string? Location = null,
    bool TakesPath = true,
    string? Replaces = null);

/// <summary>The outcome of choosing a program file.</summary>
/// <param name="App">The app to select, or null if it cannot be used.</param>
/// <param name="Problem">Why not, phrased for the user.</param>
public sealed record BrowsedApp(BuilderApp? App, string? Problem);

/// <summary>One step of the form.</summary>
/// <param name="ActionId">
/// A <see cref="BuilderAction.Id"/>, or null for an Advanced step, or for a new step whose action
/// has not been picked yet (which is reported as an error until it is).
/// </param>
/// <param name="Values">Field name to the text entered. Missing fields take their default.</param>
/// <param name="KeepGoingOnError">"If this step fails: Keep going". False is Stop, the default.</param>
/// <param name="AdvancedJson">
/// For an Advanced step: its actions as a JSON array, shown read-only and editable as JSON. Pass
/// it back unchanged to keep the step as it was. Null for a form step.
/// </param>
public sealed record BuilderStep(
    string? ActionId,
    IReadOnlyDictionary<string, string> Values,
    bool KeepGoingOnError = false,
    string? AdvancedJson = null)
{
    /// <summary>True for a step the form will not edit field by field.</summary>
    public bool IsAdvanced => AdvancedJson is not null;
}

/// <summary>An automation as the builder form holds it.</summary>
/// <param name="Name">Required.</param>
/// <param name="Description">Optional.</param>
/// <param name="Hotkey">As captured by the hotkey field. Empty until one is pressed.</param>
/// <param name="Steps">Top to bottom, which is the order they run.</param>
/// <param name="AdvancedVariables">
/// Opaque: variables an opened automation's Advanced steps use. Pass back what
/// <see cref="IDashboardHost.LoadDraft"/> returned, or null for a new automation.
/// </param>
/// <param name="Revision">
/// Opaque: which version of the file an opened automation was read from. Pass back what
/// <see cref="IDashboardHost.LoadDraft"/> returned. Saving refuses if the file has changed since,
/// rather than overwriting a change the user has not seen. Null for a new automation.
/// </param>
public sealed record BuilderDraft(
    string Name,
    string? Description,
    IReadOnlyList<KeyName> Hotkey,
    IReadOnlyList<BuilderStep> Steps,
    string? AdvancedVariables = null,
    string? Revision = null);

/// <summary>A problem with the draft, placed where the form can show it.</summary>
/// <param name="StepIndex">Zero-based step, or null for the automation as a whole.</param>
/// <param name="Field">
/// With a step: the <see cref="BuilderField.Name"/> to show it under, or null for the whole step.
/// Without one: <c>name</c>, <c>description</c> or <c>hotkey</c>, or null for a banner.
/// </param>
/// <param name="Message">What is wrong, phrased for the user.</param>
public sealed record DraftProblem(int? StepIndex, string? Field, string Message);

/// <summary>How much of a step the engine can confirm worked — the step's badge.</summary>
public enum StepCheck
{
    /// <summary>Everything in it is checked: show ✓.</summary>
    Verified,

    /// <summary>Part of it is checked.</summary>
    PartlyVerified,

    /// <summary>It will run, but nothing confirms it had any effect: show "unverified".</summary>
    Unverified,

    /// <summary>Nothing to check, such as a wait. Show no badge.</summary>
    NothingToCheck,

    /// <summary>It has errors and compiled to nothing.</summary>
    Incomplete,
}

/// <summary>What one step compiles to, for its badge and, for Advanced steps, its read-only text.</summary>
/// <param name="StepIndex">Zero-based.</param>
/// <param name="Summary">Its actions in one line, the way the preview describes them.</param>
/// <param name="Check">Its badge.</param>
public sealed record StepPreview(int StepIndex, string Summary, StepCheck Check);

/// <summary>The live preview of a draft.</summary>
/// <param name="Rendered">
/// The same text approval and <c>cli explain</c> show, for whatever compiled so far; null if
/// nothing could be built.
/// </param>
/// <param name="Problems">Everything that stops it saving.</param>
/// <param name="Steps">One per draft step, in order.</param>
/// <param name="CanSave">True when there are no problems.</param>
/// <param name="Tested">True when the user ran exactly this version and said it worked.</param>
public sealed record DraftPreview(
    string? Rendered,
    IReadOnlyList<DraftProblem> Problems,
    IReadOnlyList<StepPreview> Steps,
    bool CanSave,
    bool Tested = false);

/// <summary>The outcome of saving a draft.</summary>
/// <param name="FileName">The automation's file name when it saved; null when it did not.</param>
/// <param name="Problems">Why it did not save. Empty on success.</param>
public sealed record DraftSaveResult(string? FileName, IReadOnlyList<DraftProblem> Problems)
{
    public bool Saved => FileName is not null && Problems.Count == 0;
}

/// <summary>An existing automation, opened in the builder.</summary>
/// <param name="Draft">The form's contents. Null when the file could not be opened.</param>
/// <param name="Problem">Why it could not be opened, or null.</param>
/// <param name="AdvancedSteps">
/// How many steps opened as Advanced — raw actions the form shows read-only rather than guessing
/// at. Worth a line in the UI when non-zero.
/// </param>
public sealed record DraftLoadResult(BuilderDraft? Draft, string? Problem, int AdvancedSteps);

/// <summary>A ready-made automation to start from. Its hotkey is empty.</summary>
/// <param name="Description">What it does, and what is left to fill in.</param>
/// <param name="Draft">Open this in the builder as a new automation.</param>
public sealed record BuilderExample(string Description, BuilderDraft Draft);

/// <summary>What to offer for a path that hotkeys can't use yet.</summary>
/// <param name="Folder">The folder to ask about.</param>
/// <param name="Problem">Why it can't be allowed, phrased for the user, or null if it can.</param>
public sealed record FolderOffer(string Folder, string? Problem);

/// <summary>The "Maximum steps per automation" setting.</summary>
/// <param name="Value">The current setting.</param>
/// <param name="Min">Lowest allowed.</param>
/// <param name="Max">Highest allowed.</param>
/// <param name="Default">The value it starts at.</param>
public sealed record StepLimit(int Value, int Min, int Max, int Default);

/// <summary>
/// What the dashboard needs from the agent.
/// </summary>
/// <remarks>
/// An interface so the window stays a renderer. Everything here — the store, the hotkey host, the
/// registry — belongs to the agent, and none of it should be reachable from a WPF file. It also
/// means the dashboard can be driven by a fake in a test, which a window wired directly to
/// <c>AutomationStore</c> could not be.
/// </remarks>
public interface IDashboardHost : IDraftTester
{
    /// <summary>Read the current state of every automation.</summary>
    IReadOnlyList<DashboardEntry> Load();

    /// <summary>Switch one on or off, and rebind hotkeys to match.</summary>
    void SetEnabled(string fileName, bool enabled);

    /// <summary>Delete one: its hotkey stops at once, and its file goes.</summary>
    DeleteResult Delete(string fileName);

    /// <summary>Record approval for the plan as it currently stands, and rebind.</summary>
    void Approve(string fileName);

    /// <summary>Re-read the folder and rebind everything.</summary>
    void Reload();

    /// <summary>Open the automations folder in Explorer.</summary>
    void OpenAutomationsFolder();

    /// <summary>Open today's log.</summary>
    void OpenLog();

    /// <summary>Whether Thirdkey starts at login.</summary>
    bool AutostartEnabled { get; set; }

    /// <summary>
    /// Validate a pasted plan without saving it.
    /// </summary>
    /// <returns>An empty list when it is valid, otherwise the problems.</returns>
    IReadOnlyList<string> ValidatePlan(string json);

    /// <summary>Render a pasted plan the way the preview and `cli explain` do.</summary>
    /// <returns>The rendered plan, or the reason it could not be rendered.</returns>
    string ExplainPlan(string json);

    /// <summary>
    /// Save a pasted plan into the automations folder.
    /// </summary>
    /// <returns>Null on success, or the reason it was refused.</returns>
    string? SavePlan(string json);

    /// <summary>
    /// Report whether a chord could be bound, without binding it.
    /// </summary>
    /// <remarks>
    /// Called on every keypress while capturing, so the user finds out before committing rather
    /// than after saving.
    /// </remarks>
    HotkeyAvailability CheckHotkey(string fileName, IReadOnlyList<KeyName> keys);

    /// <summary>
    /// Rebind an automation to a new chord.
    /// </summary>
    /// <returns>Null on success, or the reason it was refused.</returns>
    string? SetHotkey(string fileName, IReadOnlyList<KeyName> keys);

    /// <summary>Past versions of a plan, newest first.</summary>
    IReadOnlyList<PlanVersionInfo> History(string fileName);

    /// <summary>The content of one past version, or null if it has been pruned.</summary>
    string? ReadVersion(string fileName, string versionId);

    /// <summary>The plan exactly as it is on disk right now.</summary>
    string? ReadCurrent(string fileName);

    /// <summary>What changed between two versions of a plan, one plain line each.</summary>
    /// <returns>Null if either cannot be read. Empty if they are the same.</returns>
    IReadOnlyList<string>? DescribeChanges(string before, string after);

    /// <summary>
    /// Put a past version back.
    /// </summary>
    /// <returns>Null on success, or the reason it was refused.</returns>
    string? RestoreVersion(string fileName, string versionId);

    /// <summary>
    /// The automation a pasted plan would collide with, or null if it would be new.
    /// </summary>
    /// <remarks>
    /// Asked before saving, so an edited plan is offered as a reviewable
    /// replacement rather than refused for having the same name as the one it came from.
    /// </remarks>
    string? ExistingFileFor(string json);

    /// <summary>
    /// Replace an existing automation with pasted JSON.
    /// </summary>
    /// <returns>Null on success, or the reason it was refused.</returns>
    string? ReplacePlan(string fileName, string json);

    /// <summary>
    /// Record whether the user says this automation works.
    /// </summary>
    /// <remarks>
    /// Deliberately does not affect whether it runs. You have to run an automation to find out
    /// whether it still misbehaves, and this must never become another reason a hotkey quietly
    /// stops firing.
    /// </remarks>
    void SetHealth(string fileName, HealthState state, string? note);

    /// <summary>How this automation's last run went, or null if it has not run.</summary>
    RunReport? LastRun(string fileName);

    /// <summary>
    /// Why this automation cannot be test-run right now, or null if it can.
    /// </summary>
    /// <remarks>
    /// Approval is required, and that ordering is deliberate rather than awkward. Approving says
    /// "I have read what this does"; testing asks "does it do what I meant". The second question
    /// is only worth asking once the first is answered, and letting a test run skip the gate would
    /// turn a dropped file into one click from running.
    /// <para>
    /// Being switched off is not a reason to refuse. Off means the hotkey does not fire it, and
    /// the user asking for a run in this window has been considerably more explicit than a
    /// keypress.
    /// </para>
    /// </remarks>
    string? WhyNotTestable(string fileName);

    /// <summary>
    /// Run an automation now, reporting each step as it happens.
    /// </summary>
    /// <param name="fileName">Which automation.</param>
    /// <param name="steps">
    /// Told about every action as it starts and as it finishes. Called from the executor's thread,
    /// so an implementation that touches the UI has to marshal.
    /// </param>
    /// <param name="cancellationToken">The Stop button. The panic key works regardless.</param>
    /// <remarks>
    /// This is a real run against the real desktop, identical to the one the hotkey performs. A
    /// dry run would be a different and much less useful thing to watch.
    /// </remarks>
    Task<TestRunResult> TestRunAsync(
        string fileName, IProgress<RunStep> steps, CancellationToken cancellationToken);

    /// <summary>
    /// Release every hotkey until the returned handle is disposed.
    /// </summary>
    /// <remarks>
    /// Required for capture to work at all. Windows delivers a registered chord to the thread
    /// that registered it, never to the focused window — so while the agent holds Ctrl+Alt+X,
    /// pressing it runs that automation instead of reaching the capture box. The window would be
    /// blind to precisely the combinations it most needs to recognise: the ones already in use.
    /// <para>
    /// The panic key goes too, for the same reason: it has to be pressable to be reported as
    /// reserved. Capture is modal and brief, and everything comes back on dispose.
    /// </para>
    /// </remarks>
    IDisposable SuspendHotkeys();

    // ----------------------------------------------------------------------------- builder

    /// <summary>The actions a step can be, grouped and ordered for the picker.</summary>
    IReadOnlyList<BuilderActionGroup> BuilderActions();

    /// <summary>The apps the App picker can offer, with whether each is installed here.</summary>
    IReadOnlyList<BuilderApp> BuilderApps();

    /// <summary>
    /// Look through the Start menu for more apps. Runs in the background. Nothing found can be opened
    /// by a hotkey until a step using it is saved.
    /// </summary>
    Task<IReadOnlyList<BuilderApp>> FindAppsAsync();

    /// <summary>Offer a program file the user browsed to.</summary>
    BrowsedApp AddBrowsedApp(string path);

    /// <summary>
    /// The folders automations may use. Start folder and file dialogs in one of these; a path
    /// outside them is refused.
    /// </summary>
    IReadOnlyList<string> AllowedRoots();

    /// <summary>
    /// The folder to offer to allow, for a file or folder that hotkeys can't use yet. Null if there is
    /// nothing to offer: the path is not complete, or can be used already.
    /// </summary>
    FolderOffer? FolderToAllow(string path);

    /// <summary>Folders the user has allowed besides their own.</summary>
    IReadOnlyList<string> AddedFolders();

    /// <summary>
    /// Let hotkeys use a folder and everything in it. Call only when the user has said yes to this
    /// folder by name.
    /// </summary>
    /// <returns>Null on success, or the reason it was refused.</returns>
    string? AllowFolder(string folder);

    /// <summary>Stop hotkeys using a folder that was allowed.</summary>
    /// <returns>Null on success, or the reason it was refused.</returns>
    string? RemoveFolder(string folder);

    /// <summary>Ready-made automations to start from.</summary>
    IReadOnlyList<BuilderExample> Examples();

    /// <summary>
    /// Compile and validate a draft without saving it, for the live preview and inline errors.
    /// </summary>
    /// <param name="draft">The form's contents.</param>
    /// <param name="replacingFileName">
    /// The automation being edited, or null for a new one. Used so an existing automation already
    /// over the step limit stays editable.
    /// </param>
    /// <remarks>Does not probe the hotkey; call <see cref="CheckHotkey"/> for that.</remarks>
    DraftPreview PreviewDraft(BuilderDraft draft, string? replacingFileName);

    /// <summary>
    /// Save a draft, as a new automation or replacing the one being edited.
    /// </summary>
    /// <param name="draft">The form's contents.</param>
    /// <param name="replacingFileName">The automation being edited, or null to create one.</param>
    /// <remarks>
    /// Saving from the builder approves the automation: the user built and read it here, so it is
    /// live as soon as it saves (PLAN.md control 4). Every other way in still needs approving.
    /// Also refuses a hotkey another automation already uses.
    /// </remarks>
    DraftSaveResult SaveDraft(BuilderDraft draft, string? replacingFileName);

    /// <summary>Open an existing automation in the builder.</summary>
    DraftLoadResult LoadDraft(string fileName);

    /// <summary>The "Maximum steps per automation" setting and its bounds.</summary>
    StepLimit GetStepLimit();

    /// <summary>
    /// Change the "Maximum steps per automation" setting.
    /// </summary>
    /// <returns>Null on success, or why it was refused (out of bounds, or not writable).</returns>
    /// <remarks>Never affects whether an existing automation runs.</remarks>
    string? SetMaxSteps(int value);
}
