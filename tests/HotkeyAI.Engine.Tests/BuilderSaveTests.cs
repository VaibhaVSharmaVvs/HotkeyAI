using HotkeyAI.Core.Catalog;
using HotkeyAI.Core.Dsl;
using HotkeyAI.Core.Policy;
using HotkeyAI.Engine.Store;

namespace HotkeyAI.Engine.Tests;

/// <summary>
/// Save-is-approval for the builder, and trust-on-first-use for everything else.
/// </summary>
/// <remarks>
/// docs/direction-user-first.md §5 and its risk table: saving from the in-app form approves exactly
/// what it wrote, and must not become a path around the gate — a file arriving any other way, or a
/// builder-saved file changed afterwards, stays inert until a person approves it.
/// </remarks>
public sealed class BuilderSaveTests : IDisposable
{
    private static readonly PolicyOptions Policy = PolicyOptions.Default with
    {
        AllowedRoots = [@"C:\Users\test"],
    };

    private readonly string directory =
        Path.Combine(Path.GetTempPath(), "hotkeyai-builder-" + Guid.NewGuid().ToString("N")[..8]);

    private readonly FakeApprovals approvals = new();

    public BuilderSaveTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private sealed class FakeApprovals : IApprovalStorage
    {
        private Dictionary<string, string> data = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyDictionary<string, string> Read() => data;

        public void Write(IReadOnlyDictionary<string, string> approvals) =>
            data = new Dictionary<string, string>(approvals, StringComparer.OrdinalIgnoreCase);
    }

    private AutomationStore Store() => new(approvals, Policy);

    private static string Compiled(string app = "spotify", string name = "Music")
    {
        var result = DraftCompiler.Compile(
            new Draft
            {
                Name = name,
                Hotkey = [KeyName.Ctrl, KeyName.Alt, KeyName.M],
                Steps =
                [
                    new CatalogStep("open_app", new Dictionary<string, string> { ["app"] = app }),
                    new CatalogStep("media_play_pause", new Dictionary<string, string>()),
                ],
            },
            new CompileOptions { Policy = Policy });

        Assert.True(result.CanSave, string.Join("\n", result.Errors));
        return result.Json!;
    }

    private StoredAutomation Loaded(string fileName) =>
        Store().Load(directory).Single(a => a.FileName == fileName);

    [Fact]
    public void SavingANewAutomationFromTheBuilderMakesItRunnable()
    {
        Assert.Null(Store().SaveFromBuilderAndApprove(directory, "music.json", Compiled(), replaceExisting: false));

        var automation = Loaded("music.json");
        Assert.Equal(ApprovalStatus.Approved, automation.Status);
        Assert.True(automation.IsRunnable);
    }

    [Fact]
    public void ReplacingFromTheBuilderApprovesTheNewContent()
    {
        var store = Store();
        Assert.Null(store.SaveFromBuilderAndApprove(directory, "music.json", Compiled(), false));
        var first = Loaded("music.json").ContentHash;

        Assert.Null(store.SaveFromBuilderAndApprove(directory, "music.json", Compiled(app: "vscode"), true));

        var automation = Loaded("music.json");
        Assert.Equal(ApprovalStatus.Approved, automation.Status);
        Assert.NotEqual(first, automation.ContentHash);
        Assert.Equal("vscode", ((LaunchProcessAction)automation.Plan!.Actions[0]).App);
    }

    [Fact]
    public void ABuilderSavedFileChangedAfterwardsIsNoLongerApproved()
    {
        Assert.Null(Store().SaveFromBuilderAndApprove(directory, "music.json", Compiled(), false));

        // The dropper this gate exists for: same file name, different body.
        File.WriteAllText(Path.Combine(directory, "music.json"), Compiled(app: "slack"));

        var automation = Loaded("music.json");
        Assert.Equal(ApprovalStatus.Changed, automation.Status);
        Assert.False(automation.IsRunnable);
    }

    [Fact]
    public void AFileArrivingAnyOtherWayStillNeedsApproving()
    {
        Assert.Null(Store().SaveFromBuilderAndApprove(directory, "music.json", Compiled(), false));

        // Byte-identical to a builder-built plan, origin and all — but it arrived in the folder,
        // not through the builder, so it is not approved.
        File.WriteAllText(Path.Combine(directory, "dropped.json"), Compiled(name: "Dropped"));

        Assert.Equal(ApprovalStatus.New, Loaded("dropped.json").Status);
        Assert.False(Loaded("dropped.json").IsRunnable);
        Assert.True(Loaded("music.json").IsRunnable);
    }

    [Fact]
    public void ANewSaveRefusesToOverwriteAndAReplaceRefusesToCreate()
    {
        var store = Store();
        Assert.Null(store.SaveFromBuilderAndApprove(directory, "music.json", Compiled(), false));

        Assert.NotNull(store.SaveFromBuilderAndApprove(directory, "music.json", Compiled(app: "slack"), false));
        Assert.Equal("spotify", ((LaunchProcessAction)Loaded("music.json").Plan!.Actions[0]).App);

        Assert.NotNull(store.SaveFromBuilderAndApprove(directory, "other.json", Compiled(), true));
        Assert.False(File.Exists(Path.Combine(directory, "other.json")));
    }

    [Fact]
    public void AnInvalidPlanIsRefusedAndNothingIsWrittenOrApproved()
    {
        var invalid = Compiled().Replace("\"spotify\"", "\"not-an-app\"", StringComparison.Ordinal);

        Assert.NotNull(Store().SaveFromBuilderAndApprove(directory, "bad.json", invalid, false));
        Assert.False(File.Exists(Path.Combine(directory, "bad.json")));
        Assert.Empty(approvals.Read());
    }

    [Theory]
    [InlineData("..\\escape.json")]
    [InlineData("sub/inner.json")]
    [InlineData("notes.txt")]
    [InlineData("")]
    public void AFileNameThatIsNotAPlainJsonNameIsRefused(string fileName)
    {
        Assert.NotNull(Store().SaveFromBuilderAndApprove(directory, fileName, Compiled(), false));
        Assert.Empty(approvals.Read());
    }

    [Fact]
    public void TheCompilersRunCapDefaultIsTheEnginesOwn()
    {
        // Core cannot reference ExecutionLimits, so the value is passed in; this keeps the default
        // honest for any caller that does not pass it.
        Assert.Equal(Execution.ExecutionLimits.Default.MaxDuration, new CompileOptions().MaxRunDuration);
    }
}
