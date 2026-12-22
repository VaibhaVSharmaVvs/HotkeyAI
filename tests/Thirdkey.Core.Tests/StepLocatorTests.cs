using System.Text.Json;
using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;

namespace Thirdkey.Core.Tests;

/// <summary>An action in a plan, back to the step number its author sees in the form.</summary>
public sealed class StepLocatorTests
{
    private static Automation Built()
    {
        var result = DraftCompiler.Compile(new Draft
        {
            Name = "Music",
            Hotkey = [KeyName.Ctrl, KeyName.Alt, KeyName.M],
            Steps =
            [
                // Compiles to a launch and a wait, so later steps are not at their own index.
                new CatalogStep("open_app", new Dictionary<string, string>
                {
                    ["app"] = "spotify",
                    ["waitUntilReady"] = "true",
                }),
                new CatalogStep("media_play_pause", new Dictionary<string, string>()),
            ],
        });

        Assert.True(result.CanSave);
        Assert.Equal(3, result.Plan!.Actions.Count);
        return result.Plan;
    }

    [Fact]
    public void EveryActionOfAStepPointsAtThatStep()
    {
        var plan = Built();

        Assert.Equal(0, StepLocator.Find(plan, plan.Actions[0].Id)!.Index);
        Assert.Equal(0, StepLocator.Find(plan, plan.Actions[1].Id)!.Index);
        Assert.Equal(1, StepLocator.Find(plan, plan.Actions[2].Id)!.Index);
    }

    [Fact]
    public void TheSummaryIsTheBuildersWording() =>
        Assert.StartsWith("Open Spotify", StepLocator.Find(Built(), Built().Actions[1].Id)!.Summary, StringComparison.Ordinal);

    [Fact]
    public void ANestedActionPointsAtTheStepAroundIt()
    {
        var plan = JsonSerializer.Deserialize<Automation>(
            """
            {
              "schemaVersion": 1, "name": "T",
              "trigger": { "type": "hotkey", "keys": ["CTRL","ALT","P"] },
              "variables": [],
              "actions": [
                { "type": "wait", "id": "first", "durationMs": 10 },
                { "type": "if", "id": "check",
                  "condition": { "type": "process_running", "processName": "Code" },
                  "then": [ { "type": "notify", "id": "inner", "message": "hi" } ], "else": [] }
              ]
            }
            """,
            DslJson.Options)!;

        Assert.Equal(1, StepLocator.Find(plan, "inner")!.Index);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nothing-has-this-id")]
    public void AnUnknownActionIsNotGuessedAt(string? id) =>
        Assert.Null(StepLocator.Find(Built(), id));
}
