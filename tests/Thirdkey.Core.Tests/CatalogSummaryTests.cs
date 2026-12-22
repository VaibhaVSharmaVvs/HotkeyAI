using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;

namespace Thirdkey.Core.Tests;

/// <summary>
/// The builder preview's plain-language step lines. Pinned as text because wording that drifts
/// back to plan vocabulary ("Launch spotify", "Wait 1000 ms") looks fine in a screenshot.
/// </summary>
public sealed class CatalogSummaryTests
{
    private static string SummaryOf(DraftStep step) =>
        CatalogTests.Compile(CatalogTests.DraftOf(step)).Steps.Single().Summary;

    private static CatalogStep Step(string id, params (string Field, string Value)[] values) =>
        new(id, values.ToDictionary(v => v.Field, v => v.Value, StringComparer.Ordinal));

    [Fact]
    public void EveryCatalogEntryHasAPlainSummary()
    {
        foreach (var entry in ActionCatalog.All)
        {
            Assert.NotNull(CatalogSummaries.Describe(entry.Id, _ => ""));
        }
    }

    [Theory]
    [InlineData("open_app", "Open Spotify and wait until it's ready")]
    [InlineData("open_app_with_path", "Open site in Visual Studio Code")]
    [InlineData("media_play_pause", "Play or pause what's playing")]
    [InlineData("volume_up", "Turn the volume up")]
    public void SampleStepsReadAsPlainWords(string id, string expected) =>
        Assert.Equal(expected, SummaryOf(CatalogTests.Sample(id)));

    [Fact]
    public void AnUnsetWaitUntilReadyUsesItsDefault() =>
        Assert.Equal(
            "Open Spotify and wait until it's ready",
            SummaryOf(Step("open_app", ("app", "spotify"))));

    [Theory]
    [InlineData("1", "Wait 1 second")]
    [InlineData("1.5", "Wait 1.5 seconds")]
    [InlineData("0.25", "Wait 0.25 seconds")]
    public void WaitsAreInSecondsNotMilliseconds(string seconds, string expected) =>
        Assert.Equal(expected, SummaryOf(Step("wait", ("seconds", seconds))));

    [Fact]
    public void AWebsiteIsNamedByItsHost() =>
        Assert.Equal(
            "Open github.com in Google Chrome",
            SummaryOf(Step("open_website", ("url", "https://www.github.com/anthropics"), ("browser", "chrome"))));

    [Fact]
    public void LongOrMultiLineTextIsShortenedToOneLine()
    {
        var text = "first line\nsecond line that keeps going well past the limit we allow";

        var summary = SummaryOf(Step("paste_snippet", ("text", text)));

        Assert.DoesNotContain('\n', summary);
        Assert.EndsWith("\u2026\u201d", summary, StringComparison.Ordinal);
        Assert.StartsWith("Paste \u201cfirst line second line", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void ClosingAnAppSaysItAsksFirst() =>
        Assert.Equal(
            "Force Spotify closed (asks you first)",
            CatalogSummaries.Describe("close_app", f => f switch { "app" => "spotify", "force" => "true", _ => "" }));

    [Fact]
    public void EmptyFieldsStillReadAsASentence()
    {
        Assert.Equal("Open an app", CatalogSummaries.Describe("open_app", _ => ""));
        Assert.Equal("Open a website in your default browser", CatalogSummaries.Describe("open_website", _ => ""));
        Assert.Equal("Wait a moment", CatalogSummaries.Describe("wait", _ => "soon"));
    }

    [Fact]
    public void AnUnknownEntryHasNoSummary() =>
        Assert.Null(CatalogSummaries.Describe("not_an_entry", _ => ""));

    [Fact]
    public void AnAdvancedStepKeepsThePlanWording()
    {
        var advanced = new AdvancedStep([new WaitAction { Id = "w", DurationMs = 1000 }]);

        Assert.Equal(PlanRenderer.DescribeAction(advanced.Actions[0]), SummaryOf(advanced));
    }
}
