using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;

namespace Thirdkey.Core.Tests;

/// <summary>How a change to a plan reads in the history.</summary>
public sealed class PlanChangesTests
{
    private static readonly CatalogStep Play = new("media_play_pause", new Dictionary<string, string>());
    private static readonly CatalogStep Mute = new("volume_mute", new Dictionary<string, string>());
    private static readonly CatalogStep Louder = new("volume_up", new Dictionary<string, string>());

    private static CatalogStep Wait(string seconds) =>
        new("wait", new Dictionary<string, string> { ["seconds"] = seconds });

    private static Draft Of(params DraftStep[] steps) => new()
    {
        Name = "Music",
        Hotkey = [KeyName.Ctrl, KeyName.Alt, KeyName.M],
        Steps = steps,
    };

    private static string Json(Draft draft) => CatalogTests.Compile(draft).Json!;

    private static IReadOnlyList<string> Changes(Draft before, Draft after) =>
        PlanChanges.Describe(Json(before), Json(after))!;

    [Fact]
    public void TheSamePlanHasNoChanges() => Assert.Empty(Changes(Of(Play, Mute), Of(Play, Mute)));

    [Fact]
    public void ReformattingTheFileIsNotAChange() =>
        Assert.Empty(PlanChanges.Describe(Json(Of(Play)), Json(Of(Play)).Replace("\n", "\n  ", StringComparison.Ordinal))!);

    [Fact]
    public void ARemovedStepIsNamed() =>
        Assert.Equal(["Step 2 removed: Mute or unmute the sound"], Changes(Of(Play, Mute, Louder), Of(Play, Louder)));

    [Fact]
    public void AnAddedStepIsNamed() =>
        Assert.Equal(["Step 1 added: Mute or unmute the sound"], Changes(Of(Play), Of(Mute, Play)));

    [Fact]
    public void AMovedStepIsNotARemovalAndAnAddition() =>
        Assert.Equal(["Step 1 moved to 3: Play or pause what's playing"], Changes(Of(Play, Mute, Louder), Of(Mute, Louder, Play)));

    [Fact]
    public void AnEditedStepSaysBothVersions() =>
        Assert.Equal(["Step 2 changed. It was: Wait 1 second. Now: Wait 3 seconds"], Changes(Of(Play, Wait("1")), Of(Play, Wait("3"))));

    [Fact]
    public void AStepSwappedForAnotherIsOneChange() =>
        Assert.Equal(
            ["Step 1 changed. It was: Play or pause what's playing. Now: Turn the volume up"],
            Changes(Of(Play, Mute), Of(Louder, Mute)));

    [Fact]
    public void AnEditThatTheSummaryCutsOffIsStillReported()
    {
        CatalogStep Paste(string end) => new(
            "paste_snippet", new Dictionary<string, string> { ["text"] = new string('a', 60) + end });

        Assert.StartsWith("Step 1 changed: Paste ", Assert.Single(Changes(Of(Paste("x")), Of(Paste("y")))), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatAFailureDoesIsAChange()
    {
        Assert.Equal(
            ["Step 1 now keeps going if it fails: Play or pause what's playing"],
            Changes(Of(Play), Of(Play with { KeepGoing = true })));
        Assert.Equal(
            ["Step 1 now stops the automation if it fails: Play or pause what's playing"],
            Changes(Of(Play with { KeepGoing = true }), Of(Play)));
    }

    [Fact]
    public void NameAndHotkeyComeFirst() =>
        Assert.Equal(
            [
                "Renamed from \u201cMusic\u201d to \u201cSongs\u201d",
                "Hotkey changed from Ctrl + Alt + M to Ctrl + Alt + S",
                "Step 1 removed: Play or pause what's playing",
            ],
            Changes(Of(Play, Mute), Of(Mute) with { Name = "Songs", Hotkey = [KeyName.Ctrl, KeyName.Alt, KeyName.S] }));

    [Fact]
    public void AHandWrittenStepThatOnlyMovedIsNotAnEdit()
    {
        const string Raw = """{ "type": "abort", "id": "ID", "reason": "x" }""";
        static string Plan(string actions) => $$"""
            { "schemaVersion": 1, "name": "T", "trigger": { "type": "hotkey", "keys": ["CTRL","ALT","P"] },
              "variables": [], "actions": [{{actions}}] }
            """;

        var wait = """{ "type": "wait", "id": "w", "durationMs": 5 }""";

        Assert.Equal(
            "moved",
            Assert.Single(PlanChanges.Describe(
                Plan(Raw.Replace("ID", "one", StringComparison.Ordinal) + "," + wait),
                Plan(wait + "," + Raw.Replace("ID", "two", StringComparison.Ordinal)))!).Split(' ')[2]);
    }

    [Fact]
    public void ADifferenceWithNoWordsIsAdmitted()
    {
        const string Plan = """
            { "schemaVersion": 1, "name": "T", "trigger": { "type": "hotkey", "keys": ["CTRL","ALT","P"] },
              "variables": [], "actions": [{ "type": "wait", "id": "ID", "durationMs": 5 }] }
            """;

        var said = Assert.Single(PlanChanges.Describe(Plan, Plan.Replace("ID", "other", StringComparison.Ordinal))!);
        Assert.Contains("exact text", said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    public void AVersionThatCannotBeReadGivesNoAnswer(string broken)
    {
        Assert.Null(PlanChanges.Describe(broken, Json(Of(Play))));
        Assert.Null(PlanChanges.Describe(Json(Of(Play)), broken));
    }

    [Fact]
    public void ThePlanReadsAsOneLine() =>
        Assert.Equal(
            "Play or pause what's playing, then wait 2 seconds, then turn the volume up",
            PlanSummary.OneLine(CatalogTests.Compile(Of(Play, Wait("2"), Louder)).Plan!));

    [Fact]
    public void ALongSnippetIsNotSaidToBeShownBelow()
    {
        // The full description prints the text under the step. One line has nothing under it.
        var snippet = new CatalogStep(
            "paste_snippet", new Dictionary<string, string> { ["text"] = new string('a', 150) });

        var line = PlanSummary.OneLine(CatalogTests.Compile(Of(snippet)).Plan!);

        Assert.DoesNotContain("below", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "", "Bad")]
    [InlineData("/name", "Name: ", "Bad")]
    [InlineData("/trigger/keys", "Trigger keys: ", "Bad")]
    [InlineData("/actions", "Actions: ", "Bad")]
    [InlineData("/actions/1", "Action 2: ", "Bad")]
    [InlineData("/actions/1/app", "Action 2, app: ", "Bad")]
    [InlineData("/actions/1/then/0/app", "Action 2.1, app: ", "Bad")]
    [InlineData("/actions/1/else/0", "Action 2e.1: ", "Bad")]
    [InlineData("/actions/0/argv/2", "Action 1, argv 2: ", "Bad")]
    public void AProblemSaysWhereItIsWithoutAPointer(string path, string where, string message) =>
        Assert.Equal(where + message, new ValidationError(ValidationLayer.Schema, path, message).ToPlainText());
}
