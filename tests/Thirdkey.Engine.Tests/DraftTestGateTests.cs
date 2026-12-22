using Thirdkey.Core;
using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Execution;
using Thirdkey.Engine.Platform;
using Thirdkey.Engine.Store;

namespace Thirdkey.Engine.Tests;

/// <summary>
/// The one exception to safety control 4, and how narrow it is.
/// </summary>
public sealed class DraftTestGateTests
{
    private static readonly PolicyOptions Policy = PolicyOptions.Default with
    {
        AllowedRoots = [@"C:\Users\test"],
    };

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly FakeDesktop desktop = new();
    private readonly List<string> remembered = [];
    private readonly AutomationRunner runner;
    private readonly DraftTestGate gate;
    private PanicKeyState panic = PanicKeyState.Live;

    public DraftTestGateTests()
    {
        runner = new AutomationRunner(
            new PlanExecutor(desktop, new PathGuard(Policy.AllowedRoots)),
            _ => { },
            _ => { },
            (name, _) => remembered.Add(name));
        gate = new DraftTestGate(runner, () => panic, Policy);
    }

    private static CatalogStep Play => new("media_play_pause", new Dictionary<string, string>());

    private static CatalogStep Next => new("media_next", new Dictionary<string, string>());

    private static CatalogStep Wait(string seconds) =>
        new("wait", new Dictionary<string, string> { ["seconds"] = seconds });

    private static CatalogStep Open(bool keepGoing = false) =>
        new("open_app", new Dictionary<string, string> { ["app"] = "spotify" }, keepGoing);

    private static AdvancedStep Raw(string message) =>
        new([new NotifyAction { Message = message }]);

    private static Draft Form(params DraftStep[] steps) => new()
    {
        Name = "Music",
        Hotkey = [KeyName.Ctrl, KeyName.Alt, KeyName.M],
        Steps = steps,
    };

    private static DraftCompilation Compile(Draft draft) =>
        DraftCompiler.Compile(draft, new CompileOptions { Policy = Policy });

    private DraftTestPermit Offer(Draft draft, DraftSource? source = null) =>
        gate.Offer(draft, Compile(draft), source);

    private static StoredAutomation File(Draft draft, ApprovalStatus status = ApprovalStatus.Approved)
    {
        var compiled = Compile(draft);
        Assert.True(compiled.CanSave, string.Join("\n", compiled.Errors));
        return new("music.json", "music.json", compiled.Plan, status,
            new ValidationResult([]), AutomationStore.HashOf(compiled.Json!));
    }

    private static DraftSource Opened(StoredAutomation file) => new(file, file.ContentHash);

    private int Sent => desktop.Effects.Count(e => e.StartsWith("appcommand:", StringComparison.Ordinal));

    [Fact]
    public async Task OfferingRunsNothingAndTheTicketRunsItExactlyOnce()
    {
        var permit = Offer(Form(Play));
        Assert.Null(permit.Refusal);
        Assert.Empty(desktop.Effects);

        var first = await gate.RunAsync(permit.Ticket!);
        var again = await gate.RunAsync(permit.Ticket!);

        Assert.True(first.Succeeded);
        Assert.NotNull(again.Refusal);
        Assert.Equal(1, Sent);
    }

    [Fact]
    public async Task OnlyTheLatestVersionOfferedCanRun()
    {
        var old = Offer(Form(Play));
        var current = Offer(Form(Next));

        Assert.NotNull((await gate.RunAsync(old.Ticket!)).Refusal);
        Assert.True((await gate.RunAsync(current.Ticket!)).Succeeded);
        Assert.Equal(1, Sent);
    }

    [Fact]
    public async Task ARefusedOfferAlsoCancelsTheOneBeforeIt()
    {
        var old = Offer(Form(Play));
        Assert.NotNull(Offer(Form()).Refusal);

        Assert.NotNull((await gate.RunAsync(old.Ticket!)).Refusal);
        Assert.Empty(desktop.Effects);
    }

    [Fact]
    public async Task ACancelledOrInventedTicketRunsNothing()
    {
        var permit = Offer(Form(Play));
        gate.Withdraw();

        Assert.NotNull((await gate.RunAsync(permit.Ticket!)).Refusal);
        Assert.NotNull((await gate.RunAsync("made-up")).Refusal);
        Assert.Empty(desktop.Effects);
    }

    [Fact]
    public async Task AnAppJustPickedRunsInItsOwnTestAndNowhereElse()
    {
        var paint = new PickedApp("Paint", PickedAppKind.Desktop, @"C:\Apps\paint.exe", [], "paint");
        var trials = new TrialPickedApps(PickedAppList.Empty);
        desktop.Picked = trials;
        var picking = new DraftTestGate(runner, () => panic, Policy, trials);

        var draft = Form(new CatalogStep("open_app", new Dictionary<string, string>
        {
            ["app"] = paint.Name,
            ["waitUntilReady"] = "false",
        }));
        var compiled = DraftCompiler.Compile(draft, new CompileOptions
        {
            Policy = Policy with { PickedApps = new PickedAppList([paint]) },
        });
        Assert.True(compiled.CanSave, string.Join("\n", compiled.Errors));

        // Named in the plan, but not one the form says was picked.
        Assert.Null(picking.Offer(draft, compiled, null).Ticket);

        var permit = picking.Offer(draft, compiled, null, [paint]);
        Assert.Null(permit.Refusal);
        Assert.Null(trials.Find(paint.Name));

        Assert.True((await picking.RunAsync(permit.Ticket!)).Succeeded);
        Assert.Equal([@"launch:C:\Apps\paint.exe:"], desktop.Effects);
        Assert.Null(trials.Find(paint.Name));
    }

    [Fact]
    public void AnIncompleteDraftIsRefused() =>
        Assert.Null(Offer(Form(new CatalogStep("", new Dictionary<string, string>()))).Ticket);

    [Fact]
    public void AnEditedDraftOfAnApprovedFileIsAllowed()
    {
        var file = File(Form(Play));
        Assert.NotNull(Offer(Form(Play, Next), Opened(file)).Ticket);
    }

    [Theory]
    [InlineData(ApprovalStatus.New)]
    [InlineData(ApprovalStatus.Changed)]
    public void ADraftOfAnUnapprovedFileIsRefused(ApprovalStatus status) =>
        Assert.Null(Offer(Form(Play), Opened(File(Form(Play), status))).Ticket);

    [Fact]
    public void ADraftWhoseFileChangedOrWentAwayIsRefused()
    {
        var now = File(Form(Next));

        Assert.Null(Offer(Form(Play), new DraftSource(now, File(Form(Play)).ContentHash)).Ticket);
        Assert.Null(Offer(Form(Play), new DraftSource(now, null)).Ticket);
        Assert.Null(Offer(Form(Play), new DraftSource(null, "anything")).Ticket);
    }

    [Fact]
    public void RawActionsRunOnlyIfTheApprovedFileHoldsThem()
    {
        var file = File(Form(Raw("approved"), Play));

        // Moved, with a form step added, but the raw step itself is what was approved.
        Assert.NotNull(Offer(Form(Play, Next, Raw("approved")), Opened(file)).Ticket);

        var edited = Offer(Form(Play, Raw("pasted")), Opened(file));
        Assert.Null(edited.Ticket);
        Assert.Equal(1, edited.Step);

        Assert.Null(Offer(Form(Raw("approved"))).Ticket);
    }

    [Fact]
    public async Task NothingStartsWhileThePanicKeyIsPaused()
    {
        panic = PanicKeyState.Paused;
        Assert.Null(Offer(Form(Play)).Ticket);

        // Paused between the list of steps and Start.
        panic = PanicKeyState.Live;
        var permit = Offer(Form(Play));
        panic = PanicKeyState.Paused;

        Assert.NotNull((await gate.RunAsync(permit.Ticket!)).Refusal);
        Assert.Empty(desktop.Effects);
    }

    [Fact]
    public async Task ThePanicKeyStopsATestAndNoStepIsBlamed()
    {
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var permit = Offer(Form(Play, Wait("30"), Next));
        var run = gate.RunAsync(permit.Ticket!, step =>
        {
            if (step == 1)
            {
                waiting.TrySetResult();
            }
        });
        await waiting.Task.WaitAsync(Patience);

        // One run at a time holds for tests too.
        Assert.NotNull(Offer(Form(Play)).Refusal);

        runner.Panic();
        var outcome = await run.WaitAsync(Patience);

        Assert.True(outcome.Stopped);
        Assert.Null(outcome.FailedStep);
        Assert.Equal(1, Sent);
        Assert.Null(gate.Confirm(permit.Ticket!));
    }

    [Fact]
    public async Task AFailureNamesTheFormStepNotTheAction()
    {
        // "Open an app" compiles to more than one action, so step and action numbers differ after it.
        desktop.InstalledApps["spotify"] = @"C:\Spotify\Spotify.exe";
        desktop.OpenWindows.Add(new WindowRef(7, "Spotify", "Spotify"));
        var draft = Form(Open(), Wait("0.1"), new CatalogStep("open_app", new Dictionary<string, string> { ["app"] = "vscode" }), Play);
        Assert.True(Compile(draft).Steps[0].ActionCount > 1);

        var outcome = await gate.RunAsync(Offer(draft).Ticket!);

        Assert.False(outcome.Succeeded);
        Assert.False(outcome.Stopped);
        Assert.Equal(2, outcome.FailedStep);
        Assert.False(string.IsNullOrEmpty(outcome.Reason));
        Assert.Equal(0, Sent);
    }

    [Fact]
    public async Task AStepSetToKeepGoingIsReportedEvenThoughTheRunFinished()
    {
        // Not installed, so launching fails; the window is there, so waiting for it does not poll.
        desktop.OpenWindows.Add(new WindowRef(7, "Spotify", "Spotify"));

        var outcome = await gate.RunAsync(
            Offer(Form(Play, new CatalogStep("close_app", new Dictionary<string, string> { ["app"] = "spotify" }), Open(keepGoing: true), Next)).Ticket!);

        Assert.True(outcome.Succeeded, outcome.Reason);
        Assert.Equal([2], outcome.SkippedFailures);
    }

    [Fact]
    public async Task ClosingAnAppStillAsks()
    {
        desktop.RunningProcesses.Add("Spotify");
        desktop.ConfirmAnswer = false;

        await gate.RunAsync(Offer(Form(
            new CatalogStep("close_app", new Dictionary<string, string> { ["app"] = "spotify" }))).Ticket!);

        Assert.NotNull(desktop.ConfirmQuestion);
        Assert.DoesNotContain(desktop.Effects, e => e.StartsWith("terminate:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OnlyAYesAfterAFinishedRunMarksThatVersionTested()
    {
        var draft = Form(Play);
        var json = Compile(draft).Json!;
        var permit = Offer(draft);

        Assert.Null(gate.Confirm(permit.Ticket!));
        await gate.RunAsync(permit.Ticket!);
        Assert.False(gate.WasTested(json));

        Assert.Equal(AutomationStore.HashOf(json), gate.Confirm(permit.Ticket!));
        Assert.True(gate.WasTested(json));
        Assert.True(gate.WasTested(json + Environment.NewLine));

        // Any edit is another version.
        Assert.False(gate.WasTested(Compile(Form(Play, Next)).Json!));
        Assert.False(gate.WasTested(Compile(draft with { Name = "Other" }).Json!));
    }

    [Fact]
    public async Task AFailedRunCannotBeConfirmed()
    {
        var permit = Offer(Form(Open()));
        Assert.False((await gate.RunAsync(permit.Ticket!)).Succeeded);

        Assert.Null(gate.Confirm(permit.Ticket!));
    }

    [Fact]
    public async Task ATestIsNotRecordedAsTheLastRunOfAnySavedAutomation()
    {
        await gate.RunAsync(Offer(Form(Play)).Ticket!);

        Assert.Empty(remembered);
    }
}
