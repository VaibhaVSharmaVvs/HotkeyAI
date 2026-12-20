using System.Text.Json;
using HotkeyAI.Core.Catalog;
using HotkeyAI.Core.Dsl;
using HotkeyAI.Core.Json;
using HotkeyAI.Core.Policy;

namespace HotkeyAI.Core.Tests;

/// <summary>
/// QA pass over the builder's compiler and decompiler: inputs a form, a hand edit or a corrupted
/// plan could plausibly produce, beyond the cases <see cref="CatalogTests"/> pins.
/// </summary>
/// <remarks>
/// Tests marked <c>Skip = "BUG: …"</c> describe behaviour that is wrong today. They are written
/// against the behaviour that should hold, so removing the Skip is the regression test for the fix.
/// </remarks>
public sealed class CatalogAdversarialTests
{
    private static readonly PolicyOptions Policy = CatalogTests.Policy;

    private static Draft DraftOf(params DraftStep[] steps) => CatalogTests.DraftOf(steps);

    private static CatalogStep Sample(string id, bool keepGoing = false) => CatalogTests.Sample(id, keepGoing);

    private static DraftCompilation Compile(Draft draft, int maxSteps = 50, int baseline = 0) =>
        CatalogTests.Compile(draft, maxSteps, baseline);

    private static CatalogStep Step(string id, params (string Name, string Value)[] values) =>
        new(id, values.ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal));

    private static Automation Parse(string json) =>
        JsonSerializer.Deserialize<Automation>(json, DslJson.Options)!;

    private static Automation RoundTrip(DraftCompilation result) => Parse(result.Json!);

    private static string Errors(DraftCompilation result) => string.Join("\n", result.Errors);

    // ------------------------------------------------------------------ round trip

    public static TheoryData<string> EntryIds() => CatalogTests.EntryIds();

    [Theory]
    [MemberData(nameof(EntryIds))]
    public void EveryEntryRoundTripsWithKeepGoingOn(string id)
    {
        var draft = DraftOf(Sample(id, keepGoing: true));
        var result = Compile(draft);
        Assert.True(result.CanSave, Errors(result));

        var step = Assert.IsType<CatalogStep>(Assert.Single(DraftCompiler.Decompile(RoundTrip(result), Policy).Steps));
        Assert.True(step.KeepGoing, id);
        Assert.Equal(result.Json, Compile(DraftOf(step)).Json);
    }

    [Theory]
    [MemberData(nameof(EntryIds))]
    public void EveryEntryRoundTripsAtAHighStepIndex(string id)
    {
        // Ten media steps first, so the entry under test compiles to s11 / s11b / s11_* — the ids
        // and variable names a two-digit index produces must still match on decompile.
        var steps = Enumerable.Repeat<DraftStep>(Sample("media_next"), 10).Append(Sample(id)).ToArray();
        var result = Compile(DraftOf(steps));
        Assert.True(result.CanSave, Errors(result));

        var draft = DraftCompiler.Decompile(RoundTrip(result), Policy);
        Assert.Equal(11, draft.Steps.Count);
        Assert.All(draft.Steps, s => Assert.IsType<CatalogStep>(s));
        Assert.Equal(result.Json, Compile(draft).Json);
    }

    [Theory]
    [InlineData("Grüße aus München — ünïcödé ✓")]
    [InlineData("emoji 🎵🎶 and CJK 音楽")]
    [InlineData("  leading and trailing spaces  ")]
    [InlineData("line one\r\nline two\nline three\n")]
    [InlineData("tab\tseparated")]
    [InlineData("quotes \" and backslashes \\ and $dollar and {braces}")]
    [InlineData("$ {not a variable} and $$ and }{")]
    public void TextIsCarriedVerbatimAndRoundTrips(string text)
    {
        var result = Compile(DraftOf(Step("paste_snippet", ("text", text))));
        Assert.True(result.CanSave, Errors(result));

        var plan = RoundTrip(result);
        Assert.Equal(text, ((SetClipboardAction)plan.Actions[0]).Text);

        var step = Assert.IsType<CatalogStep>(Assert.Single(DraftCompiler.Decompile(plan, Policy).Steps));
        Assert.Equal(text, step.Values["text"]);
    }

    [Fact]
    public void VeryLongTextCompilesOrIsRefusedAtTheField()
    {
        // Whatever the policy decides about length, the answer must land on the text field, not
        // as an unplaced plan-level error or an exception.
        var text = new string('x', 200_000);
        var result = Compile(DraftOf(Step("paste_snippet", ("text", text))));

        if (result.CanSave)
        {
            Assert.Equal(text, ((SetClipboardAction)RoundTrip(result).Actions[0]).Text);
        }
        else
        {
            Assert.All(result.Errors, e => Assert.Equal((0, "text"), (e.Step, e.Field)));
        }
    }

    [Theory]
    [InlineData("${")]
    [InlineData("abc${x}")]
    [InlineData("${}")]
    public void TemplateSyntaxIsRefusedInEveryFreeTextField(string text)
    {
        foreach (var (id, field) in new[] { ("paste_snippet", "text"), ("notify", "message"), ("ask_and_type", "prompt") })
        {
            var result = Compile(DraftOf(Step(id, (field, text))));
            var error = Assert.Single(result.Errors);
            Assert.Equal((0, field), (error.Step, error.Field));
        }
    }

    [Fact]
    public void TemplateSyntaxIsRefusedInAPathField()
    {
        var result = Compile(DraftOf(Step("open_folder", ("folder", @"C:\Users\test\${x}"))));
        var error = Assert.Single(result.Errors);
        Assert.Equal((0, "folder"), (error.Step, error.Field));
    }

    // ------------------------------------------------------------------ seconds

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1,5")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e3")]
    [InlineData("30.001")]
    [InlineData("0.0049")]
    [InlineData("+1")]
    [InlineData("1 000")]
    [InlineData("0x10")]
    [InlineData("99999999999999999999999999999999")]
    [InlineData("١")] // Arabic-Indic digit one
    public void SecondsThatAreNotAPlainInRangeNumberAreRefusedAtTheField(string seconds)
    {
        var error = Assert.Single(Compile(DraftOf(Step("wait", ("seconds", seconds)))).Errors);
        Assert.Equal((0, "seconds"), (error.Step, error.Field));
    }

    [Theory]
    [InlineData("30", 30_000, "30")]
    [InlineData("0.01", 10, "0.01")]
    [InlineData(".5", 500, "0.5")]
    [InlineData("5.", 5_000, "5")]
    [InlineData("0.0149", 15, "0.015")]
    [InlineData("1.0000", 1_000, "1")]
    [InlineData("29.9995", 30_000, "30")]
    public void SecondsAtTheEdgesAreAcceptedAndNormalised(string seconds, int ms, string normalised)
    {
        var result = Compile(DraftOf(Step("wait", ("seconds", seconds))));
        Assert.True(result.CanSave, Errors(result));
        Assert.Equal(ms, ((WaitAction)result.Plan!.Actions[0]).DurationMs);
        Assert.Equal(normalised, result.Plan.Actions[0].Origin!.Params.Single().Value);
    }

    [Fact]
    public void FixedWaitsOverTheRunCapAreReported()
    {
        // builder.md §5.4: "These steps wait 130 seconds in total. An automation can run for at
        // most 120 seconds." Five 30-second waits is 150 s of fixed waiting: a plan that can never
        // finish inside the engine's run cap should not be saveable as if it could.
        var result = Compile(DraftOf([.. Enumerable.Repeat<DraftStep>(Step("wait", ("seconds", "30")), 5)]));

        Assert.False(result.CanSave, "150 s of fixed waits saved although the run cap is 120 s.");
    }

    // ------------------------------------------------------------------ urls

    [Theory]
    [InlineData("HTTP://EXAMPLE.COM/path", true)]
    [InlineData("https://bücher.de", true)]
    [InlineData("https://xn--bcher-kva.de", true)]
    [InlineData("http://localhost:8080/x", true)]
    [InlineData("https://example.com/a%20b", true)]
    [InlineData("file://server/share", false)]
    [InlineData("JAVASCRIPT:alert(1)", false)]
    [InlineData("data:text/html,<script>", false)]
    [InlineData("https:\\\\example.com", false)]
    [InlineData("https:example.com", false)]
    [InlineData("//example.com", false)]
    [InlineData("https://example.com/a b", false)]
    [InlineData("https://example.com\t", true)] // trimmed: URL fields are not verbatim text
    [InlineData("https://example.com/\u00a0x", false)]
    [InlineData("ms-settings:display", false)]
    [InlineData("chrome://settings", false)]
    public void WebAddressEdgeCases(string url, bool accepted)
    {
        var result = Compile(DraftOf(Step("open_website", ("url", url))));

        if (accepted)
        {
            Assert.True(result.CanSave, Errors(result));
        }
        else
        {
            var error = Assert.Single(result.Errors);
            Assert.Equal((0, "url"), (error.Step, error.Field));
        }
    }

    // ------------------------------------------------------------------ paths

    [Theory]
    [InlineData(@"C:\Users\test\Projects", true)]
    [InlineData(@"c:/users/TEST/projects", true)]
    [InlineData(@"C:\Users\test\Projects\", true)]
    [InlineData(@"C:\Users\test.", true)] // Windows strips the trailing dot: this is the root itself
    [InlineData(@"C:\Users\testing", false)] // a prefix of the root is not inside it
    [InlineData(@"C:\Users\test\..\other", false)]
    [InlineData(@"C:\Users\test\..\..\Windows\System32", false)]
    [InlineData(@"C:\Users\test\..", false)]
    [InlineData(@"C:\Users\test\...\..\..\Windows", false)]
    [InlineData(@"\\server\share\Users\test", false)]
    [InlineData(@"\\?\C:\Users\test\Projects", false)]
    [InlineData(@"\\.\C:\Users\test\Projects", false)]
    [InlineData(@"D:\Users\test", false)]
    [InlineData(@"Users\test", false)]
    [InlineData(@"C:Users\test", false)]
    [InlineData(@"~\Projects", false)]
    public void FolderFieldsAreCheckedAgainstTheAllowedRoots(string folder, bool accepted)
    {
        var result = Compile(DraftOf(Step("open_folder", ("folder", folder))));

        if (accepted)
        {
            Assert.True(result.CanSave, Errors(result));
        }
        else
        {
            Assert.False(result.CanSave, $"{folder} was accepted.");
            Assert.All(result.Errors, e => Assert.Equal((0, "folder"), (e.Step, e.Field)));
        }
    }

    [Theory]
    [InlineData(@"C:\Users\test\..\..\Windows\System32")]
    [InlineData(@"\\?\C:\Windows")]
    [InlineData(@"\\attacker\share\payload")]
    [InlineData(@"C:\Users\testing\x")]
    public void APathPassedAsAnArgumentIsCheckedByTheCompiler(string path)
    {
        // open_app_with_path puts the path in argv, which the validator does not treat as a path,
        // so the compile's own root check is the only one. It must hold against the same tricks.
        var result = Compile(DraftOf(Step("open_app_with_path", ("app", "vscode"), ("path", path), ("waitUntilReady", "false"))));

        var error = Assert.Single(result.Errors);
        Assert.Equal((0, "path"), (error.Step, error.Field));
    }

    [Theory]
    [InlineData("C:\\Users\\test\\a\"b")]
    [InlineData(@"C:\Users\test\a|b")]
    [InlineData(@"C:\Users\test\a<b>")]
    [InlineData(@"C:\Users\test\a*")]
    [InlineData(@"C:\Users\test\a?")]
    [InlineData(@"C:\Users\test\file.txt:stream")]
    public void PathsWithCharactersWindowsForbidsAreRefusedAtTheField(string path)
    {
        var result = Compile(DraftOf(Step("open_app_with_path", ("app", "vscode"), ("path", path), ("waitUntilReady", "false"))));

        var error = Assert.Single(result.Errors);
        Assert.Equal((0, "path"), (error.Step, error.Field));
    }

    [Fact]
    public void WithNoAllowedRootsAnArgumentPathIsRefusedLikeEveryOtherPath()
    {
        // PolicyOptions: "Empty means no path is allowed". The validator refuses launch_process.path
        // outright in that case; argv is the compile's to check, and it should agree.
        var result = DraftCompiler.Compile(
            DraftOf(Step("open_app_with_path", ("app", "vscode"), ("path", @"D:\anywhere"), ("waitUntilReady", "false"))),
            new CompileOptions { Policy = PolicyOptions.Default });

        Assert.False(result.CanSave, "An argv path was accepted under a policy that allows no paths.");
    }

    // ------------------------------------------------------------------ choice, bool, app

    [Theory]
    [InlineData("Edge")]
    [InlineData("EDGE")]
    [InlineData("msedge")]
    [InlineData("opera")]
    public void ChoiceValuesMustMatchAnOptionExactly(string browser)
    {
        var error = Assert.Single(Compile(DraftOf(Step("open_website", ("url", "https://x.com"), ("browser", browser)))).Errors);
        Assert.Equal((0, "browser"), (error.Step, error.Field));
    }

    [Theory]
    [InlineData("TRUE", "true")]
    [InlineData(" False ", "false")]
    public void BoolValuesAreNormalised(string given, string stored)
    {
        var result = Compile(DraftOf(Step("close_app", ("app", "slack"), ("force", given))));
        Assert.True(result.CanSave, Errors(result));
        Assert.Equal(stored, result.Plan!.Actions[0].Origin!.Params.Single(p => p.Name == "force").Value);
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("1")]
    [InlineData("on")]
    public void BoolValuesOtherThanTrueOrFalseAreRefused(string given)
    {
        var error = Assert.Single(Compile(DraftOf(Step("close_app", ("app", "slack"), ("force", given)))).Errors);
        Assert.Equal((0, "force"), (error.Step, error.Field));
    }

    [Theory]
    [InlineData("notepad.exe")]
    [InlineData(@"C:\Windows\notepad.exe")]
    [InlineData("cmd")]
    [InlineData("spotify ; calc")]
    public void AnAppMustBeALogicalNameFromTheList(string app)
    {
        var error = Assert.Single(Compile(DraftOf(Step("open_app", ("app", app)))).Errors);
        Assert.Equal((0, "app"), (error.Step, error.Field));
    }

    [Fact]
    public void AnAppTheRegistryNoLongerKnowsIsRefused()
    {
        var narrowed = Policy with { KnownApps = new HashSet<string>(StringComparer.Ordinal) { "vscode" } };
        var result = DraftCompiler.Compile(DraftOf(Step("open_app", ("app", "spotify"))), new CompileOptions { Policy = narrowed });

        var error = Assert.Single(result.Errors);
        Assert.Equal((0, "app"), (error.Step, error.Field));
    }

    // ------------------------------------------------------------------ name, hotkey

    [Fact]
    public void ANameIsTrimmedAndADescriptionOfWhitespaceIsDropped()
    {
        var result = Compile(DraftOf(Sample("media_next")) with { Name = "  Music  ", Description = " \t " });

        Assert.True(result.CanSave, Errors(result));
        Assert.Equal("Music", result.Plan!.Name);
        Assert.Null(result.Plan.Description);
    }

    [Fact]
    public void ThePanicChordIsRefusedAsAHotkey()
    {
        var result = Compile(DraftOf(Sample("media_next")) with { Hotkey = [.. HotkeyChord.Panic] });

        Assert.Contains(result.Errors, e => e is { Step: null, Field: "hotkey" });
        Assert.False(result.CanSave);
    }

    // ------------------------------------------------------------------ ids and variables

    [Fact]
    public void ReorderingAroundAHandEditedStepDoesNotBreakTheAutomation()
    {
        // A builder plan with two notify steps; the second was hand-edited in the JSON, so it reopens
        // as an Advanced step still carrying id "s2". The user presses "Move up" on it — nothing
        // else. The catalog step that is now second compiles to "s2" as well.
        var original = Compile(DraftOf(
            Step("notify", ("message", "first")),
            Step("notify", ("message", "second"))));
        var plan = RoundTrip(original);
        var edited = plan with
        {
            Actions = [plan.Actions[0], ((NotifyAction)plan.Actions[1]) with { Message = "edited by hand" }],
        };

        var draft = DraftCompiler.Decompile(edited, Policy);
        Assert.IsType<CatalogStep>(draft.Steps[0]);
        Assert.IsType<AdvancedStep>(draft.Steps[1]);

        var moved = draft with { Steps = [draft.Steps[1], draft.Steps[0]] };
        var result = Compile(moved);

        Assert.True(result.CanSave, Errors(result));
    }

    [Fact]
    public void InsertingAStepBeforeAHandEditedAskAndTypeDoesNotCollideOnVariables()
    {
        // The hand-edited ask_and_type keeps its id s2 / s2b and its variable s2_text as an
        // Advanced step. Inserting any step at the top pushes the catalog step that was first into
        // second place, where it compiles to s2.
        var original = Compile(DraftOf(Sample("ask_and_type"), Sample("ask_and_type")));
        var plan = RoundTrip(original);
        var input = (ShowInputAction)plan.Actions[2];
        var edited = plan with
        {
            Actions = [plan.Actions[0], plan.Actions[1], input with { Prompt = "edited" }, plan.Actions[3]],
        };

        var draft = DraftCompiler.Decompile(edited, Policy);
        Assert.IsType<AdvancedStep>(draft.Steps[1]);

        var inserted = draft with { Steps = [Sample("media_next"), .. draft.Steps] };
        var result = Compile(inserted);

        Assert.True(result.CanSave, Errors(result));
    }

    [Fact(Skip = "SUPERSEDED by the fix for InsertingAStepBeforeAHandEditedAskAndTypeDoesNotCollideOnVariables: the form step now compiles to s1r2_text, so this draft no longer collides and is legitimately saveable. Placement of a clash the compiler cannot avoid is pinned by AClashBetweenTwoAdvancedStepsIsPlacedOnAStep.")]
    public void ACollisionWithAnAdvancedStepIsReportedOnTheAdvancedStepOrTheFormButNeverUnplaced()
    {
        var raw = new ShowInputAction { Id = "x", Prompt = "p", Into = "s1_text", TimeoutMs = 1000 };
        var draft = DraftOf(Sample("ask_and_type"), new AdvancedStep([raw])) with
        {
            ExtraVariables = [new VariableDeclaration { Name = "s1_text", Type = VariableType.Text }],
        };

        var result = Compile(draft);

        Assert.False(result.CanSave);
        Assert.All(result.Errors, e => Assert.NotNull(e.Step));
    }

    [Fact]
    public void AClashBetweenTwoAdvancedStepsIsPlacedOnAStep()
    {
        // Raw actions keep their ids and variables verbatim, so a clash between two Advanced steps
        // is the one the compiler cannot steer around. It must still land on a step.
        var first = new ShowInputAction { Id = "x", Prompt = "p", Into = "shared", TimeoutMs = 1000 };
        var second = new ShowInputAction { Id = "x", Prompt = "q", Into = "shared", TimeoutMs = 1000 };
        var draft = DraftOf(Sample("ask_and_type"), new AdvancedStep([first]), new AdvancedStep([second])) with
        {
            ExtraVariables =
            [
                new VariableDeclaration { Name = "shared", Type = VariableType.Text },
                new VariableDeclaration { Name = "shared", Type = VariableType.Text },
            ],
        };

        var result = Compile(draft);

        Assert.False(result.CanSave);
        Assert.Contains(result.Errors, e => e.Step == 2);
    }

    // ------------------------------------------------------------------ origin tampering

    private static Automation SpotifyPlan() =>
        RoundTrip(Compile(DraftOf(
            Step("open_app", ("app", "spotify")),
            Step("wait", ("seconds", "1.5")),
            Sample("media_play_pause"))));

    private static Automation WithOrigin(Automation plan, int action, ActionOrigin? origin) =>
        plan with { Actions = [.. plan.Actions.Select((a, i) => i == action ? a with { Origin = origin } : a)] };

    private static void AssertForms(Draft draft, params string?[] expected) =>
        Assert.Equal(expected, draft.Steps.Select(s => (s as CatalogStep)?.CatalogId));

    [Fact]
    public void AnOriginMissingAParamWithADefaultOpensAsAdvanced()
    {
        var plan = SpotifyPlan();
        var origin = plan.Actions[0].Origin! with { Params = [new OriginParam { Name = "app", Value = "spotify" }] };

        AssertForms(DraftCompiler.Decompile(WithOrigin(plan, 0, origin), Policy), null, "wait", "media_play_pause");
    }

    [Fact]
    public void AnOriginWithAnExtraOrDuplicatedParamOpensAsAdvanced()
    {
        var plan = SpotifyPlan();
        var good = plan.Actions[0].Origin!;

        var extra = good with { Params = [.. good.Params, new OriginParam { Name = "colour", Value = "red" }] };
        AssertForms(DraftCompiler.Decompile(WithOrigin(plan, 0, extra), Policy), null, "wait", "media_play_pause");

        var duplicated = good with { Params = [.. good.Params, good.Params[0]] };
        AssertForms(DraftCompiler.Decompile(WithOrigin(plan, 0, duplicated), Policy), null, "wait", "media_play_pause");
    }

    [Fact]
    public void AnOriginWithParamsInADifferentOrderOpensAsAdvanced()
    {
        // Canonical comparison includes the origin, so a reordered params list is not the builder's
        // output. Advanced is the safe reading; pinned so a change to it is deliberate.
        var plan = SpotifyPlan();
        var good = plan.Actions[0].Origin!;
        var reordered = good with { Params = [.. good.Params.Reverse()] };

        AssertForms(DraftCompiler.Decompile(WithOrigin(plan, 0, reordered), Policy), null, "wait", "media_play_pause");
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(1000)]
    public void AnOriginWithAnExtremeStepIndexDoesNotThrowAndOpensAsAdvanced(int step)
    {
        var plan = SpotifyPlan();
        var origin = plan.Actions[0].Origin! with { Step = step };

        AssertForms(DraftCompiler.Decompile(WithOrigin(plan, 0, origin), Policy), null, "wait", "media_play_pause");
    }

    [Fact]
    public void AnOriginFromAFutureCatalogVersionOpensAsAdvanced()
    {
        var plan = SpotifyPlan();
        var origin = plan.Actions[2].Origin! with { Version = 999 };

        AssertForms(DraftCompiler.Decompile(WithOrigin(plan, 2, origin), Policy), "open_app", null, "media_play_pause");
    }

    [Fact]
    public void AnOriginMovedToTheSecondPrimitiveOfAStepMatchesNothing()
    {
        var plan = SpotifyPlan();
        var origin = plan.Actions[0].Origin;
        var moved = WithOrigin(WithOrigin(plan, 0, null), 1, origin);

        var draft = DraftCompiler.Decompile(moved, Policy);
        AssertForms(draft, null, null, "wait", "media_play_pause");
    }

    [Fact]
    public void ACopiedOriginOnADifferentActionMatchesNothing()
    {
        // The media step's action carries the launch's origin: recompiling the origin produces a
        // launch, which is not what is there.
        var plan = SpotifyPlan();
        var stolen = WithOrigin(plan, 3, plan.Actions[0].Origin);

        AssertForms(DraftCompiler.Decompile(stolen, Policy), "open_app", "wait", null);
    }

    [Fact]
    public void AnOriginWhoseParamsAreValidButDifferFromTheActionMatchesNothing()
    {
        // The origin says "open Slack" (and recompiles cleanly), but the action launches Spotify.
        // Showing the form would show Slack, and saving it would silently swap the app.
        var plan = SpotifyPlan();
        var lie = plan.Actions[0].Origin! with
        {
            Params = [new OriginParam { Name = "app", Value = "slack" }, new OriginParam { Name = "waitUntilReady", Value = "true" }],
        };

        AssertForms(DraftCompiler.Decompile(WithOrigin(plan, 0, lie), Policy), null, "wait", "media_play_pause");
    }

    [Fact]
    public void AnOriginInsideAnIfDoesNotChangeHowItOpensOrValidates()
    {
        var plan = SpotifyPlan();
        var branch = new IfAction
        {
            Id = "branch",
            Condition = new ProcessRunningPredicate { ProcessName = "Spotify" },
            Then = [plan.Actions[3]],
        };
        var nested = plan with { Actions = [.. plan.Actions.Take(3), branch] };

        var json = JsonSerializer.Serialize(nested, DslJson.Indented);
        Assert.True(PlanValidator.Validate(json, Policy).IsValid, string.Join("\n", PlanValidator.Validate(json, Policy).Errors));

        AssertForms(DraftCompiler.Decompile(nested, Policy), "open_app", "wait", null);
    }

    [Fact]
    public void GarbageInAnOriginDoesNotChangeTheValidatorVerdictOrThePreview()
    {
        var plan = SpotifyPlan();
        var garbage = new ActionOrigin
        {
            Catalog = "${evil}",
            Version = -5,
            Step = -1,
            Params = [.. Enumerable.Range(0, 500).Select(i => new OriginParam { Name = "${p" + i + "}", Value = "C:\\Windows\\${x}" })],
        };

        var clean = plan with { Actions = [.. plan.Actions.Select(a => a with { Origin = null })] };
        var dirty = plan with { Actions = [.. plan.Actions.Select(a => a with { Origin = garbage })] };

        var cleanJson = JsonSerializer.Serialize(clean, DslJson.Indented);
        var dirtyJson = JsonSerializer.Serialize(dirty, DslJson.Indented);

        Assert.True(PlanValidator.Validate(cleanJson, Policy).IsValid);
        Assert.True(PlanValidator.Validate(dirtyJson, Policy).IsValid, string.Join("\n", PlanValidator.Validate(dirtyJson, Policy).Errors));
        Assert.Equal(PlanRenderer.Explain(clean), PlanRenderer.Explain(dirty));
        Assert.All(DraftCompiler.Decompile(dirty, Policy).Steps, s => Assert.IsType<AdvancedStep>(s));
    }

    [Fact]
    public void AnOriginWithMissingRequiredMembersIsASchemaError()
    {
        var json = JsonSerializer.Serialize(SpotifyPlan(), DslJson.Indented)
            .Replace("\"catalog\": \"open_app\",", "", StringComparison.Ordinal);

        Assert.False(PlanValidator.Validate(json, Policy).IsValid);
    }

    [Fact]
    public void AnOriginWithAnUnknownMemberIsASchemaError()
    {
        var json = JsonSerializer.Serialize(SpotifyPlan(), DslJson.Indented)
            .Replace("\"catalog\": \"open_app\",", "\"catalog\": \"open_app\", \"run\": \"calc\",", StringComparison.Ordinal);

        Assert.False(PlanValidator.Validate(json, Policy).IsValid);
    }

    // ------------------------------------------------------------------ advanced steps from JSON

    [Theory]
    [InlineData("[{}]")]
    [InlineData("[1]")]
    [InlineData("[\"wait\"]")]
    [InlineData("[{\"type\":\"teleport\"}]")]
    [InlineData("[{\"type\":5}]")]
    [InlineData("{\"type\":\"wait\",\"durationMs\":10}")]
    [InlineData("[{\"type\":\"wait\",\"durationMs\":\"ten\"}]")]
    [InlineData("[{\"type\":\"if\",\"condition\":{\"type\":\"nope\"},\"then\":[]}]")]
    public void ReadingAnAdvancedStepsJsonFailsOnlyWithJsonException(string json)
    {
        // DashboardHost.CompileDraft turns an Advanced step's JSON back into actions and catches
        // JsonException only. Anything else thrown here would take down the agent's UI thread.
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<List<HotkeyAction>>(json, DslJson.Options));
    }

    [Fact]
    public void AnAdvancedStepHoldingANullActionIsAnErrorNotACrash()
    {
        // "[null]" deserialises without error to a list holding null — STJ never calls the
        // converter for a JSON null — so it reaches the compiler from the Edit-as-JSON box.
        var actions = JsonSerializer.Deserialize<List<HotkeyAction>>("[null]", DslJson.Options)!;
        Assert.Null(Assert.Single(actions));

        var result = Compile(DraftOf(Sample("media_next"), new AdvancedStep(actions)));

        Assert.False(result.CanSave);
        Assert.Contains(result.Errors, e => e.Step == 1);
    }

    [Fact]
    public void AnAdvancedStepThatSmugglesAForbiddenActionIsStillValidated()
    {
        // Advanced JSON is saved with approval, so it must face the same validator as everything
        // else: a launch by path outside the roots is refused, and placed on that step.
        var raw = new LaunchProcessAction { Id = "x", Path = @"C:\Windows\System32\cmd.exe", TimeoutMs = 1000 };
        var result = Compile(DraftOf(Sample("media_next"), new AdvancedStep([raw])));

        Assert.False(result.CanSave);
        Assert.All(result.Errors, e => Assert.Equal(1, e.Step));
    }

    // ------------------------------------------------------------------ the limits

    [Theory]
    [InlineData(0, 10, false)]
    [InlineData(1, 1, true)]
    [InlineData(10, 10, true)]
    [InlineData(11, 10, false)]
    [InlineData(50, 50, true)]
    [InlineData(51, 50, false)]
    public void TheStepLimitAtItsEdges(int steps, int max, bool saveable)
    {
        var draft = DraftOf([.. Enumerable.Repeat<DraftStep>(Sample("media_next"), steps)]);
        Assert.Equal(saveable, Compile(draft, maxSteps: max).CanSave);
    }

    [Fact]
    public void AdvancedStepsCountTowardTheStepLimit()
    {
        var raw = new NotifyAction { Id = "raw", Message = "x" };
        var draft = DraftOf([.. Enumerable.Repeat<DraftStep>(Sample("media_next"), 2), new AdvancedStep([raw])]);

        Assert.False(Compile(draft, maxSteps: 2).CanSave);
    }

    [Fact]
    public void ExactlyTwoHundredActionsIsAllowedAndTwoHundredAndOneIsNot()
    {
        // open_app with waitUntilReady compiles to two actions: 100 steps is exactly 200.
        var two = Step("open_app", ("app", "spotify"));
        var atCap = Compile(DraftOf([.. Enumerable.Repeat<DraftStep>(two, 100)]), maxSteps: 1000);
        Assert.True(atCap.CanSave, Errors(atCap));
        Assert.Equal(200, atCap.Plan!.Actions.Count);

        var over = Compile(DraftOf([.. Enumerable.Repeat<DraftStep>(two, 100), Sample("media_next")]), maxSteps: 1000);
        var error = Assert.Single(over.Errors);
        Assert.Equal(100, error.Step);
    }

    [Fact]
    public void NestedActionsInAnAdvancedStepCountTowardTheEngineCap()
    {
        var body = Enumerable.Range(0, 10).Select(i => (HotkeyAction)new NotifyAction { Id = $"n{i}", Message = "x" }).ToList();
        var branch = new IfAction { Id = "b", Condition = new ProcessRunningPredicate { ProcessName = "x" }, Then = body };
        var two = Step("open_app", ("app", "spotify"));

        // 95 × 2 = 190, plus an if with ten inside = 201.
        var result = Compile(DraftOf([.. Enumerable.Repeat<DraftStep>(two, 95), new AdvancedStep([branch])]), maxSteps: 1000);

        Assert.False(result.CanSave);
        Assert.Contains(result.Errors, e => e.Step == 95);
    }

    [Fact]
    public void ANegativeOrZeroStepSettingNeverLetsAnEmptyDraftSave()
    {
        Assert.False(Compile(DraftOf(), maxSteps: 0).CanSave);
        Assert.False(Compile(DraftOf(Sample("media_next")), maxSteps: 0).CanSave);
    }
}
