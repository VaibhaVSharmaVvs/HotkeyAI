using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Execution;
using Thirdkey.Engine.Platform;

namespace Thirdkey.Engine.Tests;

/// <summary>
/// <c>origin</c> is bookkeeping for the builder and must change nothing about a run.
/// </summary>
public sealed class OriginExecutionTests
{
    private static readonly PolicyOptions Policy = PolicyOptions.Default with
    {
        AllowedRoots = [@"C:\Users\test"],
    };

    private static FakeDesktop Desktop()
    {
        var desktop = new FakeDesktop();
        desktop.InstalledApps["spotify"] = @"C:\Users\test\AppData\Roaming\Spotify\Spotify.exe";
        desktop.OpenWindows.Add(new WindowRef(1, "Spotify", "Spotify Premium"));
        return desktop;
    }

    private static async Task<(ExecutionResult Result, List<string> Effects)> RunAsync(Automation plan)
    {
        var desktop = Desktop();
        var result = await new PlanExecutor(desktop, new PathGuard(Policy.AllowedRoots))
            .RunAsync(plan, CancellationToken.None);
        return (result, desktop.Effects);
    }

    [Fact]
    public async Task APlanRunsTheSameWithAndWithoutItsOrigins()
    {
        var compiled = DraftCompiler.Compile(
            new Draft
            {
                Name = "Music",
                Hotkey = [KeyName.Ctrl, KeyName.Shift, KeyName.P],
                Steps =
                [
                    new CatalogStep("open_app", new Dictionary<string, string> { ["app"] = "spotify" }),
                    new CatalogStep("wait", new Dictionary<string, string> { ["seconds"] = "0.01" }),
                    new CatalogStep("media_play_pause", new Dictionary<string, string>()),
                ],
            },
            new CompileOptions { Policy = Policy });

        Assert.True(compiled.CanSave, string.Join("\n", compiled.Errors));

        var withOrigins = compiled.Plan!;
        Assert.Contains(withOrigins.Actions, a => a.Origin is not null);

        var without = withOrigins with { Actions = [.. withOrigins.Actions.Select(a => a with { Origin = null })] };

        var (a, effectsA) = await RunAsync(withOrigins);
        var (b, effectsB) = await RunAsync(without);

        Assert.True(a.Succeeded, a.ToTranscript());
        Assert.Equal(b.Succeeded, a.Succeeded);
        Assert.Equal(effectsB, effectsA);
        Assert.Equal(
            b.Entries.Select(e => (e.ActionId, e.ActionType, e.Outcome, e.Verification, e.Detail)),
            a.Entries.Select(e => (e.ActionId, e.ActionType, e.Outcome, e.Verification, e.Detail)));
        Assert.DoesNotContain("open_app", a.ToTranscript(), StringComparison.Ordinal);
    }
}
