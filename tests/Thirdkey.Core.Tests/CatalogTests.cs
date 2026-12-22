using System.Text.Json;
using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Core.Policy;
using Thirdkey.Tests;

namespace Thirdkey.Core.Tests;

/// <summary>
/// The builder's catalog: every entry compiles to a valid plan, round-trips through decompile,
/// and anything decompile cannot match exactly becomes an Advanced step rather than a guess.
/// </summary>
public sealed class CatalogTests
{
    internal static readonly PolicyOptions Policy = PolicyOptions.Default with
    {
        AllowedRoots = [@"C:\Users\test"],
    };

    internal static readonly KeyName[] Chord = [KeyName.Ctrl, KeyName.Alt, KeyName.P];

    /// <summary>A fully specified, canonical set of values for every catalog entry.</summary>
    internal static readonly Dictionary<string, Dictionary<string, string>> Samples = new(StringComparer.Ordinal)
    {
        ["open_app"] = new() { ["app"] = "spotify", ["waitUntilReady"] = "true" },
        ["open_app_with_path"] = new()
        {
            ["app"] = "vscode", ["path"] = @"C:\Users\test\Projects\site", ["waitUntilReady"] = "false",
        },
        ["switch_to_app"] = new() { ["app"] = "slack" },
        ["close_app"] = new() { ["app"] = "discord", ["force"] = "false" },
        ["maximize_window"] = new() { ["app"] = "chrome" },
        ["minimize_window"] = new() { ["app"] = "edge" },
        ["snap_window"] = new() { ["app"] = "notepad", ["position"] = "right_half", ["monitor"] = "secondary" },
        ["open_folder"] = new() { ["folder"] = @"C:\Users\test\Downloads" },
        ["open_file"] = new() { ["file"] = @"C:\Users\test\Documents\notes.txt" },
        ["pick_project_and_open"] = new() { ["folder"] = @"C:\Users\test\Projects", ["app"] = "vscode" },
        ["open_website"] = new() { ["url"] = "https://example.com/docs?q=1", ["browser"] = "firefox" },
        ["media_play_pause"] = [],
        ["media_next"] = [],
        ["media_previous"] = [],
        ["volume_up"] = [],
        ["volume_down"] = [],
        ["volume_mute"] = [],
        ["paste_snippet"] = new() { ["text"] = "Kind regards,\nThe team" },
        ["type_text"] = new() { ["line"] = "me@example.com" },
        ["press_keys"] = new() { ["keys"] = "CTRL+SHIFT+T" },
        ["ask_and_type"] = new() { ["prompt"] = "Ticket number?" },
        ["notify"] = new() { ["message"] = "Done", ["level"] = "warning" },
        ["change_wallpaper"] = new() { ["picture"] = @"C:\Users\test\Pictures\hills.jpg" },
        ["next_wallpaper"] = [],
        ["lock_pc"] = [],
        ["wait"] = new() { ["seconds"] = "1.5" },
    };

    public static TheoryData<string> EntryIds()
    {
        var data = new TheoryData<string>();
        foreach (var entry in ActionCatalog.All)
        {
            data.Add(entry.Id);
        }

        return data;
    }

    internal static Draft DraftOf(params DraftStep[] steps) =>
        new() { Name = "Test", Hotkey = Chord, Steps = steps };

    internal static CatalogStep Sample(string id, bool keepGoing = false) =>
        new(id, Samples[id], keepGoing);

    internal static DraftCompilation Compile(Draft draft, int maxSteps = 50, int baseline = 0) =>
        DraftCompiler.Compile(
            draft, new CompileOptions { Policy = Policy, MaxSteps = maxSteps, BaselineStepCount = baseline });

    /// <summary>Drafts compared as data: step kind, id, values (order-free), keep-going.</summary>
    private static string Shape(Draft draft) =>
        JsonSerializer.Serialize(new
        {
            draft.Name,
            draft.Description,
            Hotkey = draft.Hotkey.Select(k => WireName.Of(k)).ToArray(),
            Steps = draft.Steps.Select(s => s switch
            {
                CatalogStep c => (object)new
                {
                    c.CatalogId,
                    Values = c.Values.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                        .Select(kv => $"{kv.Key}={kv.Value}").ToArray(),
                    c.KeepGoing,
                },
                AdvancedStep a => new { Advanced = JsonSerializer.Serialize(a.Actions, DslJson.Options) },
                _ => "?",
            }).ToArray(),
            Extra = draft.ExtraVariables.Select(v => $"{v.Name}:{WireName.Of(v.Type)}").ToArray(),
        });

    private static Automation Parse(string json) =>
        JsonSerializer.Deserialize<Automation>(json, DslJson.Options)!;

    // ------------------------------------------------------------------ the catalog itself

    [Fact]
    public void EveryEntryHasASample()
    {
        Assert.Equal(
            ActionCatalog.All.Select(e => e.Id).Order(StringComparer.Ordinal),
            Samples.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EntriesAreWellFormed()
    {
        Assert.Equal(ActionCatalog.All.Count, ActionCatalog.All.Select(e => e.Id).Distinct().Count());

        foreach (var entry in ActionCatalog.All)
        {
            Assert.True(entry.Version >= 1, entry.Id);
            Assert.False(string.IsNullOrWhiteSpace(entry.Title), entry.Id);
            Assert.False(string.IsNullOrWhiteSpace(entry.Description), entry.Id);
            Assert.Equal(entry.Fields.Count, entry.Fields.Select(f => f.Name).Distinct().Count());

            foreach (var field in entry.Fields.Where(f => f.Kind == FieldKind.Choice))
            {
                Assert.NotEmpty(field.Options);
                Assert.True(
                    field.Default is null || field.Options.Any(o => o.Value == field.Default),
                    $"{entry.Id}.{field.Name} defaults to a value that is not an option.");
            }
        }
    }

    [Fact]
    public void EveryKnownAppHasADisplayEntryAndNoOthers()
    {
        Assert.Equal(
            AppRegistry.KnownApps.Order(StringComparer.Ordinal),
            CatalogApps.All.Select(a => a.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryEntryIsInTheGroupThePickerExpects()
    {
        Assert.Equal(CatalogGroup.Flow, ActionCatalog.Find("wait")!.Group);
        Assert.Equal(CatalogGroup.Media, ActionCatalog.Find("media_play_pause")!.Group);
        Assert.Null(ActionCatalog.Find("no_such_thing"));
    }

    // ------------------------------------------------------------------ compile

    [Theory]
    [MemberData(nameof(EntryIds))]
    public void EachEntryCompilesToAValidPlan(string id)
    {
        var result = Compile(DraftOf(Sample(id)));

        Assert.True(result.CanSave, string.Join("\n", result.Errors));
        Assert.True(PlanValidator.Validate(result.Json!, Policy).IsValid);
        Assert.NotNull(result.Plan!.Actions[0].Origin);
    }

    [Theory]
    [MemberData(nameof(EntryIds))]
    public void EachEntryRoundTrips(string id)
    {
        var draft = DraftOf(Sample(id));
        var plan = Parse(Compile(draft).Json!);

        Assert.Equal(Shape(draft), Shape(DraftCompiler.Decompile(plan, Policy)));
    }

    [Fact]
    public void AnAutomationUsingEveryEntryRoundTrips()
    {
        var draft = DraftOf([.. ActionCatalog.All.Select((e, i) => Sample(e.Id, keepGoing: i % 3 == 0))]);
        var result = Compile(draft);

        Assert.True(result.CanSave, string.Join("\n", result.Errors));
        Assert.Equal(Shape(draft), Shape(DraftCompiler.Decompile(Parse(result.Json!), Policy)));
    }

    [Fact]
    public void DefaultsAreFilledInAndRoundTripAsExplicitValues()
    {
        var draft = DraftOf(new CatalogStep("open_app", new Dictionary<string, string> { ["app"] = "Spotify" }));
        var decompiled = DraftCompiler.Decompile(Parse(Compile(draft).Json!), Policy);

        var step = Assert.IsType<CatalogStep>(Assert.Single(decompiled.Steps));
        Assert.Equal("spotify", step.Values["app"]);
        Assert.Equal("true", step.Values["waitUntilReady"]);
    }

    [Fact]
    public void SpotifyThenWaitThenPlayIsTheExpectedPlan()
    {
        var result = Compile(DraftOf(
            new CatalogStep("open_app", new Dictionary<string, string> { ["app"] = "spotify" }),
            new CatalogStep("wait", new Dictionary<string, string> { ["seconds"] = "1.5" }),
            new CatalogStep("media_play_pause", new Dictionary<string, string>())));

        Assert.True(result.CanSave, string.Join("\n", result.Errors));
        var actions = result.Plan!.Actions;

        var launch = Assert.IsType<LaunchProcessAction>(actions[0]);
        Assert.Equal("spotify", launch.App);
        Assert.Equal("Spotify", Assert.IsType<ProcessRunningExpectation>(launch.Expect).ProcessName);

        var ready = Assert.IsType<WaitForWindowAction>(actions[1]);
        Assert.Equal("Spotify", ready.Selector.ProcessName);
        Assert.Null(ready.Origin);

        Assert.Equal(1500, Assert.IsType<WaitAction>(actions[2]).DurationMs);
        Assert.Equal(AppCommand.MediaPlayPause, Assert.IsType<SendAppCommandAction>(actions[3]).Command);

        Assert.Equal(["s1", "s1b", "s2", "s3"], actions.Select(a => a.Id));
        Assert.Equal([0, 1, 2], actions.Where(a => a.Origin is not null).Select(a => a.Origin!.Step));
        Assert.Equal(
            [StepVerification.Verified, StepVerification.NothingToVerify, StepVerification.Unverified],
            result.Steps.Select(s => s.Verification));
    }

    [Fact]
    public void KeepGoingSetsContinueOnEveryPrimitiveOfTheStep()
    {
        var result = Compile(DraftOf(Sample("open_app", keepGoing: true), Sample("wait")));
        var actions = result.Plan!.Actions;

        Assert.All(actions.Take(2), a => Assert.Equal(OnErrorBehaviour.Continue, ((VerifiableAction)a).OnError));
        Assert.Equal(OnErrorBehaviour.Abort, Assert.IsType<WaitAction>(actions[2]).OnError);
    }

    [Fact]
    public void IdsAndVariablesAreUniqueAcrossSteps()
    {
        var result = Compile(DraftOf(
            Sample("ask_and_type"), Sample("ask_and_type"),
            Sample("pick_project_and_open"), Sample("pick_project_and_open")));

        Assert.True(result.CanSave, string.Join("\n", result.Errors));

        var ids = result.Plan!.Actions.Select(a => a.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());

        var names = result.Plan.Variables.Select(v => v.Name).ToList();
        Assert.Equal(["s1_text", "s2_text", "s3_folders", "s3_chosen", "s4_folders", "s4_chosen"], names);
    }

    [Fact]
    public void EveryTimeoutIsInsideThePolicyBounds()
    {
        var result = Compile(DraftOf([.. ActionCatalog.All.Select(e => Sample(e.Id))]));

        foreach (var action in result.Plan!.Actions.OfType<VerifiableAction>())
        {
            if (action.TimeoutMs is { } timeout)
            {
                Assert.True(Policy.Timeout.Contains(timeout), $"{action.Id}: {timeout}");
            }

            if (action.Expect?.WithinMs is { } within)
            {
                Assert.True(Policy.Within.Contains(within), $"{action.Id}: {within}");
            }
        }
    }

    [Fact]
    public void ARenderedPreviewIsUnaffectedByOrigin()
    {
        var plan = Compile(DraftOf([.. ActionCatalog.All.Select(e => Sample(e.Id))])).Plan!;
        var stripped = plan with { Actions = [.. plan.Actions.Select(a => a with { Origin = null })] };

        Assert.Equal(PlanRenderer.Explain(stripped), PlanRenderer.Explain(plan));
        Assert.DoesNotContain("open_app", PlanRenderer.Explain(plan), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ decompile honesty

    private static Automation CompiledSpotify() =>
        Parse(Compile(DraftOf(Sample("open_app"), Sample("media_play_pause"))).Json!);

    private static Automation WithAction(Automation plan, int index, HotkeyAction action) =>
        plan with { Actions = [.. plan.Actions.Select((a, i) => i == index ? action : a)] };

    private static void AssertAdvancedAt(Draft draft, params int[] indices)
    {
        foreach (var i in indices)
        {
            Assert.IsType<AdvancedStep>(draft.Steps[i]);
        }
    }

    [Fact]
    public void AHandEditedPrimitiveOpensAsAdvanced()
    {
        var plan = CompiledSpotify();
        var launch = (LaunchProcessAction)plan.Actions[0];
        var edited = WithAction(plan, 0, launch with { TimeoutMs = 99_000 });

        var draft = DraftCompiler.Decompile(edited, Policy);

        // The launch and the wait that belongs to it become one raw step; the media step after it
        // still matches rather than being dragged into Advanced too.
        Assert.Equal(2, draft.Steps.Count);
        AssertAdvancedAt(draft, 0);
        Assert.Equal(2, ((AdvancedStep)draft.Steps[0]).Actions.Count);
        Assert.Equal("media_play_pause", Assert.IsType<CatalogStep>(draft.Steps[1]).CatalogId);

        // And re-saving changes only what was hand-edited.
        var resaved = Compile(draft);
        Assert.Equal(JsonSerializer.Serialize(edited, DslJson.Indented), resaved.Json);
    }

    [Fact]
    public void AnEditedOriginParamOpensAsAdvanced()
    {
        var plan = CompiledSpotify();
        var launch = (LaunchProcessAction)plan.Actions[0];
        var origin = launch.Origin! with
        {
            Params = [new OriginParam { Name = "app", Value = "slack" }, new OriginParam { Name = "waitUntilReady", Value = "true" }],
        };

        var draft = DraftCompiler.Decompile(WithAction(plan, 0, launch with { Origin = origin }), Policy);
        AssertAdvancedAt(draft, 0);
    }

    [Theory]
    [InlineData("no_such_entry", 1, 0)]
    [InlineData("open_app", 2, 0)]
    [InlineData("open_app", 1, 5)]
    public void AnUnknownCatalogIdVersionOrStepIndexOpensAsAdvanced(string catalog, int version, int step)
    {
        var plan = CompiledSpotify();
        var launch = (LaunchProcessAction)plan.Actions[0];
        var origin = launch.Origin! with { Catalog = catalog, Version = version, Step = step };

        AssertAdvancedAt(DraftCompiler.Decompile(WithAction(plan, 0, launch with { Origin = origin }), Policy), 0);
    }

    [Fact]
    public void APlanWithNoOriginsOpensAsOneAdvancedStepPerAction()
    {
        var plan = Parse(File.ReadAllText(Path.Combine(RepoPaths.Examples, "media-play-pause.json")));
        var draft = DraftCompiler.Decompile(plan, Policy);

        Assert.Equal(plan.Actions.Count, draft.Steps.Count);
        Assert.All(draft.Steps, s => Assert.IsType<AdvancedStep>(s));
    }

    [Fact]
    public void IfAndForEachAlwaysOpenAsAdvanced()
    {
        foreach (var file in RepoPaths.CorpusFiles().Where(f => f.Contains("nesting", StringComparison.Ordinal)))
        {
            var plan = Parse(File.ReadAllText(file));
            var draft = DraftCompiler.Decompile(plan, Policy);

            Assert.All(draft.Steps, s => Assert.IsType<AdvancedStep>(s));
            Assert.Contains(draft.Steps, s => ((AdvancedStep)s).Actions[0] is IfAction or ForEachAction);
        }
    }

    [Fact]
    public void AControlFlowActionCarryingAnOriginIsStillAdvanced()
    {
        var plan = CompiledSpotify();
        var sneaky = new IfAction
        {
            Id = "s1",
            Origin = plan.Actions[0].Origin,
            Condition = new ProcessRunningPredicate { ProcessName = "Spotify" },
            Then = [plan.Actions[0] with { Origin = null }],
        };

        AssertAdvancedAt(DraftCompiler.Decompile(WithAction(plan, 0, sneaky), Policy), 0);
    }

    [Fact]
    public void AHandAppendedActionBecomesItsOwnAdvancedStep()
    {
        var plan = CompiledSpotify();
        var appended = plan with
        {
            Actions = [.. plan.Actions, new NotifyAction { Id = "mine", Message = "hi" }],
        };

        var draft = DraftCompiler.Decompile(appended, Policy);

        Assert.Equal(["open_app", "media_play_pause"], draft.Steps.OfType<CatalogStep>().Select(s => s.CatalogId));
        Assert.IsType<AdvancedStep>(draft.Steps[^1]);
    }

    [Fact]
    public void OpeningAndSavingAnyCorpusPlanChangesNothing()
    {
        // Advanced steps are compiled back out verbatim, so a plan the builder cannot understand
        // survives a round trip through it byte for byte — and so does the builder-made corpus
        // plan, whose steps all reopen as forms. Under the corpus's own policy: with different
        // allowed roots a form step can turn Advanced, and its variables then move to the end of
        // the declarations, which changes their order but not their meaning.
        var corpus = PolicyOptions.Default with { AllowedRoots = [@"C:\Corpus"] };

        foreach (var file in RepoPaths.CorpusFiles())
        {
            var plan = Parse(File.ReadAllText(file));
            var recompiled = DraftCompiler.Compile(
                DraftCompiler.Decompile(plan, corpus),
                new CompileOptions { Policy = corpus, MaxSteps = 50, BaselineStepCount = plan.Actions.Count });

            var canonical = plan with { Trigger = new Trigger { Keys = HotkeyChord.Normalise(plan.Trigger.Keys) } };
            Assert.Equal(JsonSerializer.Serialize(canonical, DslJson.Indented), recompiled.Json);
        }
    }

    [Fact]
    public void TheBuilderCorpusPlanReopensEntirelyAsForms()
    {
        var corpus = PolicyOptions.Default with { AllowedRoots = [@"C:\Corpus"] };
        var plan = Parse(File.ReadAllText(Path.Combine(RepoPaths.CorpusPlans, "catalog-every-entry.json")));
        var draft = DraftCompiler.Decompile(plan, corpus);

        Assert.Equal(
            ActionCatalog.All.Select(e => e.Id),
            draft.Steps.Select(s => Assert.IsType<CatalogStep>(s).CatalogId));
    }

    [Fact]
    public void TheBuilderExampleReopensAsAFormAndRecompilesToItself()
    {
        var plan = Parse(File.ReadAllText(Path.Combine(RepoPaths.Examples, "spotify-play.json")));
        var draft = DraftCompiler.Decompile(plan, Policy);

        Assert.Equal(
            ["open_app", "wait", "media_play_pause"],
            draft.Steps.Select(s => Assert.IsType<CatalogStep>(s).CatalogId));

        var recompiled = Compile(draft);
        Assert.True(recompiled.CanSave, string.Join("\n", recompiled.Errors));
        Assert.Equal(JsonSerializer.Serialize(plan, DslJson.Indented), recompiled.Json);
    }

    // ------------------------------------------------------------------ errors, placed

    private static DraftError Only(DraftCompilation result) => Assert.Single(result.Errors);

    [Fact]
    public void ARequiredFieldLeftEmptyIsReportedUnderThatField()
    {
        var error = Only(Compile(DraftOf(new CatalogStep("open_app", new Dictionary<string, string>()))));
        Assert.Equal((0, "app"), (error.Step, error.Field));
    }

    [Fact]
    public void WhitespaceDoesNotCountAsFillingARequiredTextField()
    {
        var error = Only(Compile(DraftOf(new CatalogStep("notify", new Dictionary<string, string> { ["message"] = "   " }))));
        Assert.Equal((0, "message"), (error.Step, error.Field));
    }

    [Fact]
    public void ANameAndAHotkeyAreRequiredAndReportedOnce()
    {
        var result = Compile(new Draft { Steps = [Sample("wait")] });

        Assert.Contains(result.Errors, e => e is { Step: null, Field: "name" });
        Assert.Single(result.Errors, e => e is { Step: null, Field: "hotkey" });
    }

    [Fact]
    public void AnEmptyDraftAsksForAStepOnce()
    {
        var result = Compile(DraftOf());
        Assert.Single(result.Errors);
        Assert.Equal((null, null), (result.Errors[0].Step, result.Errors[0].Field));
    }

    [Fact]
    public void ABadHotkeyIsPlacedOnTheHotkeyField()
    {
        var error = Only(Compile(DraftOf(Sample("wait")) with { Hotkey = [KeyName.P] }));
        Assert.Equal((null, "hotkey"), (error.Step, error.Field));
    }

    [Fact]
    public void APolicyErrorIsMappedThroughItsPointerToTheField()
    {
        // Only the validator knows an .exe may not be shell-opened; its pointer is
        // /actions/1/path, which the compile mapping turns back into step 1's "file" field.
        var result = Compile(DraftOf(
            Sample("wait"),
            new CatalogStep("open_file", new Dictionary<string, string> { ["file"] = @"C:\Users\test\setup.exe" })));

        var error = Only(result);
        Assert.Equal((1, "file"), (error.Step, error.Field));
        Assert.NotNull(result.Plan);
        Assert.False(result.CanSave);
    }

    [Fact]
    public void AnErrorInAnAdvancedStepIsPlacedOnThatStep()
    {
        var raw = new TypeTextAction { Id = "raw", Text = "${ghost}" };
        var error = Only(Compile(DraftOf(Sample("wait"), new AdvancedStep([raw]))));

        Assert.Equal((1, (string?)null), (error.Step, error.Field));
    }

    [Fact]
    public void AFormStepSteersAroundAnIdAnAdvancedStepKept()
    {
        // The raw action kept id "s2"; the form step now at position 2 takes the next free prefix
        // in the fixed sequence instead of clashing, and reopens as a form from that id.
        var raw = new NotifyAction { Id = "s2", Message = "x" };
        var result = Compile(DraftOf(new AdvancedStep([raw]), Sample("wait")));

        Assert.True(result.CanSave, string.Join("\n", result.Errors));
        Assert.Equal("s2r2", result.Plan!.Actions[1].Id);

        var reopened = DraftCompiler.Decompile(Parse(result.Json!), Policy);
        Assert.IsType<CatalogStep>(reopened.Steps[1]);
        Assert.Equal(result.Json, Compile(reopened).Json);
    }

    [Fact]
    public void APathOutsideTheAllowedRootsIsReportedUnderTheField()
    {
        var error = Only(Compile(DraftOf(
            new CatalogStep("open_app_with_path", new Dictionary<string, string> { ["app"] = "vscode", ["path"] = @"D:\elsewhere" }))));

        Assert.Equal((0, "path"), (error.Step, error.Field));
    }

    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("http://intranet.local/wiki?page=1#top", true)]
    [InlineData("HTTPS://EXAMPLE.COM", true)]
    [InlineData("example.com", false)]
    [InlineData("ftp://example.com", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("https://exa mple.com", false)]
    [InlineData("--new-window", false)]
    [InlineData("https://", false)]
    public void OnlyHttpAndHttpsAddressesAreAccepted(string url, bool accepted)
    {
        Assert.Equal(accepted, DraftCompiler.IsWebAddress(url));

        var result = Compile(DraftOf(
            new CatalogStep("open_website", new Dictionary<string, string> { ["url"] = url })));

        if (accepted)
        {
            Assert.True(result.CanSave, string.Join("\n", result.Errors));
        }
        else
        {
            Assert.Equal((0, "url"), (Only(result).Step, Only(result).Field));
        }
    }

    [Theory]
    [InlineData("0.001")]
    [InlineData("31")]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("1e3")]
    public void SecondsOutsideTheWaitBoundsAreRefused(string seconds)
    {
        var error = Only(Compile(DraftOf(new CatalogStep("wait", new Dictionary<string, string> { ["seconds"] = seconds }))));
        Assert.Equal((0, "seconds"), (error.Step, error.Field));
    }

    [Fact]
    public void SecondsAreNormalised()
    {
        var draft = DraftOf(new CatalogStep("wait", new Dictionary<string, string> { ["seconds"] = " 2.50 " }));
        var step = (CatalogStep)DraftCompiler.Decompile(Parse(Compile(draft).Json!), Policy).Steps[0];

        Assert.Equal("2.5", step.Values["seconds"]);
    }

    [Fact]
    public void TextThatLooksLikeAVariableIsRefusedAtTheField()
    {
        var error = Only(Compile(DraftOf(
            new CatalogStep("paste_snippet", new Dictionary<string, string> { ["text"] = "cost: ${price}" }))));

        Assert.Equal((0, "text"), (error.Step, error.Field));
    }

    [Fact]
    public void AnActionThatTargetsAWindowRefusesAnAppWhoseProcessIsUnknown()
    {
        var error = Only(Compile(DraftOf(
            new CatalogStep("switch_to_app", new Dictionary<string, string> { ["app"] = "explorer" }))));

        Assert.Equal((0, "app"), (error.Step, error.Field));
    }

    [Fact]
    public void WaitingForAnAppWhoseWindowIsUnknownIsRefusedButLaunchingItIsNot()
    {
        var waiting = Only(Compile(DraftOf(
            new CatalogStep("open_app", new Dictionary<string, string> { ["app"] = "powershell" }))));
        Assert.Equal((0, "waitUntilReady"), (waiting.Step, waiting.Field));

        var result = Compile(DraftOf(new CatalogStep(
            "open_app", new Dictionary<string, string> { ["app"] = "powershell", ["waitUntilReady"] = "false" })));

        Assert.True(result.CanSave, string.Join("\n", result.Errors));
        var launch = Assert.Single(result.Plan!.Actions);

        // No process name, so no check — reported unverified rather than given a fake one.
        Assert.Null(((LaunchProcessAction)launch).Expect);
        Assert.Equal(StepVerification.Unverified, result.Steps[0].Verification);
    }

    [Fact]
    public void UnknownFieldsAndUnknownOrMissingActionsAreReported()
    {
        var unknownField = Only(Compile(DraftOf(
            new CatalogStep("wait", new Dictionary<string, string> { ["seconds"] = "1", ["colour"] = "red" }))));
        Assert.Equal((0, "colour"), (unknownField.Step, unknownField.Field));

        var unknownAction = Only(Compile(DraftOf(new CatalogStep("teleport", new Dictionary<string, string>()))));
        Assert.Equal((0, (string?)null), (unknownAction.Step, unknownAction.Field));

        var notPicked = Only(Compile(DraftOf(new CatalogStep("", new Dictionary<string, string>()))));
        Assert.Contains("Choose an action", notPicked.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AStepWithErrorsStillLetsTheRestPreview()
    {
        var result = Compile(DraftOf(Sample("media_next"), new CatalogStep("open_app", new Dictionary<string, string>())));

        Assert.False(result.CanSave);
        Assert.Single(result.Plan!.Actions);
        Assert.Equal(StepVerification.NotCompiled, result.Steps[1].Verification);
    }

    // ------------------------------------------------------------------ the two limits

    [Fact]
    public void TheStepLimitCountsUserSteps()
    {
        var eleven = DraftOf([.. Enumerable.Repeat(Sample("media_next"), 11)]);

        var refused = Only(Compile(eleven, maxSteps: 10));
        Assert.Equal((null, null), (refused.Step, refused.Field));
        Assert.Contains("limit is 10", refused.Message, StringComparison.Ordinal);

        Assert.True(Compile(DraftOf([.. Enumerable.Repeat(Sample("media_next"), 10)]), maxSteps: 10).CanSave);
    }

    [Fact]
    public void LoweringTheLimitNeverLocksAnExistingAutomation()
    {
        var twelve = DraftOf([.. Enumerable.Repeat(Sample("media_next"), 12)]);

        // It had 12 when opened: it stays saveable at 12, and may shrink…
        Assert.True(Compile(twelve, maxSteps: 5, baseline: 12).CanSave);
        Assert.True(Compile(twelve with { Steps = twelve.Steps.Take(11).ToList() }, maxSteps: 5, baseline: 12).CanSave);

        // …but may not grow past both the limit and what it had.
        var thirteen = twelve with { Steps = [.. twelve.Steps, Sample("media_next")] };
        Assert.False(Compile(thirteen, maxSteps: 5, baseline: 12).CanSave);
    }

    [Fact]
    public void TheEngineActionCapNamesTheStepThatCrossedIt()
    {
        // Three primitives per step: 66 steps is 198 actions, the 67th takes it to 201.
        var draft = DraftOf([.. Enumerable.Repeat(Sample("pick_project_and_open"), 67)]);
        var result = Compile(draft, maxSteps: 1000);

        var error = Only(result);
        Assert.Equal(66, error.Step);
        Assert.Contains("Step 67", error.Message, StringComparison.Ordinal);
        Assert.Contains(Policy.MaxActions.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(10, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void TheStepSettingHasBounds(int value, bool allowed)
    {
        Assert.Equal(allowed, BuilderSettings.CheckMaxSteps(value) is null);
        Assert.Equal(10, BuilderSettings.DefaultMaxSteps);
    }
}
