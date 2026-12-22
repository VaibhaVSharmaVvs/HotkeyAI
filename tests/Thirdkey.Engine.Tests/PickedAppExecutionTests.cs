using System.Text;
using System.Text.Json;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Policy;
using Thirdkey.Engine.Execution;
using Thirdkey.Engine.Platform;
using Thirdkey.Engine.Store;

namespace Thirdkey.Engine.Tests;

/// <summary>Starting picked apps, and reading the list they are kept in.</summary>
public sealed class PickedAppExecutionTests
{
    private readonly FakeDesktop desktop = new();

    private async Task<ExecutionResult> Run(params string[] argv)
    {
        var executor = new PlanExecutor(desktop, new PathGuard([@"C:\Users\me"]));

        return await executor.RunAsync(
            new Automation
            {
                Name = "x",
                Trigger = new Trigger { Keys = [KeyName.Ctrl, KeyName.K] },
                Variables = [],
                Actions = [new LaunchProcessAction { Id = "a", App = "picked", Argv = argv }],
            },
            CancellationToken.None);
    }

    [Fact]
    public async Task FixedOptionsComeBeforeThePlansOwn()
    {
        desktop.PickedApps["picked"] = AppResolution.At(@"C:\a\paint.exe") with
        {
            DisplayName = "Paint",
            FixedArguments = ["--profile", "Work"],
        };

        Assert.True((await Run("file")).Succeeded);
        Assert.Contains(@"launch:C:\a\paint.exe:--profile|Work|file", desktop.Effects);
    }

    [Fact]
    public async Task AnAppsOwnOptionsAreKeptWhereThePlansWouldBeRefused()
    {
        desktop.PickedApps["picked"] = AppResolution.At(@"C:\a\Update.exe") with
        {
            DisplayName = "Discord",
            FixedArguments = ["--processStart", "Discord.exe"],
        };

        Assert.True((await Run()).Succeeded);
        Assert.Contains(@"launch:C:\a\Update.exe:--processStart|Discord.exe", desktop.Effects);

        desktop.Effects.Clear();

        Assert.False((await Run("--processStart=other.exe")).Succeeded);
        Assert.Empty(desktop.Effects);
    }

    [Fact]
    public async Task AStoreAppIsStartedByItsId()
    {
        desktop.PickedApps["picked"] = AppResolution.None with { DisplayName = "Calculator", StoreId = "c!App" };

        Assert.True((await Run()).Succeeded);
        Assert.Equal(["launch-store:c!App"], desktop.Effects);
    }

    [Fact]
    public async Task AStoreAppIsNotOpenedWithoutTheOptionsThePlanGave()
    {
        desktop.PickedApps["picked"] = AppResolution.None with { DisplayName = "Calculator", StoreId = "c!App" };

        Assert.False((await Run("file")).Succeeded);
        Assert.Empty(desktop.Effects);
    }

    [Fact]
    public async Task AMissingAppIsNamedAndNothingIsStarted()
    {
        desktop.PickedApps["picked"] = AppResolution.None with { DisplayName = "Photoshop" };

        var result = await Run();

        Assert.False(result.Succeeded);
        Assert.Empty(desktop.Effects);
        Assert.Contains("Photoshop was not found", result.ToTranscript(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusedAppIsNamedAndNothingIsStarted()
    {
        desktop.PickedApps["picked"] = AppResolution.Refused("it moved.") with { DisplayName = "Photoshop" };

        var result = await Run();

        Assert.False(result.Succeeded);
        Assert.Empty(desktop.Effects);
        Assert.Contains("Refused to launch \"Photoshop\": it moved.", result.ToTranscript(), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------- the list

    private static readonly PickedApp Paint =
        new("Paint", PickedAppKind.Desktop, @"C:\Apps\paint.exe", ["-a", "b c"], "paint");

    private static readonly PickedApp Calculator =
        new("Calculator", PickedAppKind.Store, "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", [], null);

    [Fact]
    public void TheListSurvivesBeingWrittenAndRead()
    {
        var read = PickedAppsFile.Read(PickedAppsFile.Write([Paint, Calculator]));

        Assert.Equal([Paint.Name, Calculator.Name], read.Select(a => a.Name));
        Assert.Equal("paint", read[0].ProcessName);
    }

    [Fact]
    public void AnEditedEntryNoLongerAnswersToItsOldName()
    {
        var edited = Encoding.UTF8.GetString(PickedAppsFile.Write([Paint]))
            .Replace("paint.exe", "other.exe", StringComparison.Ordinal);

        var read = PickedAppsFile.Read(Encoding.UTF8.GetBytes(edited));

        Assert.Single(read);
        Assert.Null(new PickedAppList(read).Find(Paint.Name));
    }

    [Theory]
    [InlineData("""[null]""")]
    [InlineData("""[{"DisplayName":"x","Kind":"Desktop"}]""")]
    [InlineData("""[{"DisplayName":"x","Kind":"Desktop","Target":"C:\\Windows\\System32\\cmd.exe","Arguments":["/c"]}]""")]
    [InlineData("""[{"DisplayName":"x","Kind":"Desktop","Target":"C:\\a.exe","Arguments":[null]}]""")]
    [InlineData("null")]
    public void EntriesThatCannotBeUsedAreLeftOut(string json) =>
        Assert.Empty(PickedAppsFile.Read(Encoding.UTF8.GetBytes(json)));

    [Theory]
    [InlineData("nonsense")]
    [InlineData("""[{"Kind":7}]""")]
    public void AListThatIsNotOneThrowsRatherThanGuessing(string json) =>
        Assert.ThrowsAny<JsonException>(() => PickedAppsFile.Read(Encoding.UTF8.GetBytes(json)));
}
