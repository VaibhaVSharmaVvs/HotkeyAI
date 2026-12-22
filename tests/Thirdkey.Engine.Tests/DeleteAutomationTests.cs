using Thirdkey.Core.Policy;
using Thirdkey.Engine.Store;

namespace Thirdkey.Engine.Tests;

/// <summary>Deleting an automation, and putting it back.</summary>
public sealed class DeleteAutomationTests : IDisposable
{
    private const string Name = "music.json";

    private const string Content = """
        {
          "schemaVersion": 1, "name": "Music",
          "trigger": { "type": "hotkey", "keys": ["CTRL","ALT","M"] },
          "variables": [], "actions": [ { "type": "wait", "durationMs": 10 } ]
        }
        """;

    private readonly string directory =
        Path.Combine(Path.GetTempPath(), "thirdkey-delete-" + Guid.NewGuid().ToString("N")[..8]);

    private readonly Approvals approvals = new();
    private readonly AutomationStore store;

    public DeleteAutomationTests()
    {
        Directory.CreateDirectory(directory);
        Directory.CreateDirectory(directory + "-state");
        store = new AutomationStore(
            approvals,
            PolicyOptions.Default,
            new JsonDisabledStorage(Path.Combine(directory + "-state", "disabled.json")),
            new JsonHealthStorage(Path.Combine(directory + "-state", "health.json")));
    }

    public void Dispose()
    {
        Directory.Delete(directory, recursive: true);
        Directory.Delete(directory + "-state", recursive: true);
    }

    private sealed class Approvals : IApprovalStorage
    {
        private Dictionary<string, string> data = new(StringComparer.OrdinalIgnoreCase);

        public bool FailWrites { get; set; }

        public IReadOnlyDictionary<string, string> Read() => data;

        public void Write(IReadOnlyDictionary<string, string> approvals)
        {
            if (FailWrites)
            {
                throw new IOException("disk full");
            }

            data = new Dictionary<string, string>(approvals, StringComparer.OrdinalIgnoreCase);
        }
    }

    private string FilePath => Path.Combine(directory, Name);

    private StoredAutomation? Loaded() => store.Load(directory).SingleOrDefault();

    private void Install(bool approve = true)
    {
        File.WriteAllText(FilePath, Content);

        if (approve)
        {
            store.Approve(Loaded()!);
        }
    }

    [Fact]
    public void DeletingRemovesTheFileAndItsApproval()
    {
        Install();

        Assert.Null(store.Delete(directory, Name, out var deleted));

        Assert.NotNull(deleted);
        Assert.False(File.Exists(FilePath));
        Assert.Empty(store.Load(directory));
        Assert.Empty(approvals.Read());
    }

    [Fact]
    public void ANewAutomationUnderTheSameNameInheritsNothing()
    {
        // It would arrive switched off, or already approved, with no visible reason.
        Install();
        store.SetHealth(Loaded()!, AutomationHealth.NotWorking, "wrong app");
        store.SetEnabled(Name, enabled: false);

        store.Delete(directory, Name, out _);
        File.WriteAllText(FilePath, Content);

        var fresh = Loaded()!;
        Assert.True(fresh.IsEnabled);
        Assert.Equal(ApprovalStatus.New, fresh.Status);
        Assert.Equal(AutomationHealth.Untested, fresh.Health);
        Assert.False(fresh.IsRunnable);
    }

    [Fact]
    public void UndoBringsBackTheFileApprovalSwitchAndVerdict()
    {
        Install();
        store.SetHealth(Loaded()!, AutomationHealth.NotWorking, "wrong app");
        store.SetEnabled(Name, enabled: false);
        var before = File.ReadAllBytes(FilePath);

        store.Delete(directory, Name, out var deleted);
        Assert.Null(store.Undelete(deleted!));

        var back = Loaded()!;
        Assert.Equal(before, File.ReadAllBytes(FilePath));
        Assert.Equal(ApprovalStatus.Approved, back.Status);
        Assert.False(back.IsEnabled);
        Assert.Equal("wrong app", back.HealthNote);
    }

    [Fact]
    public void UndoDoesNotApproveWhatWasNeverApproved()
    {
        // Safety control 4: delete and undo must not be a way past the review.
        Install(approve: false);

        store.Delete(directory, Name, out var deleted);
        store.Undelete(deleted!);

        Assert.Equal(ApprovalStatus.New, Loaded()!.Status);
    }

    [Fact]
    public void UndoDoesNotApproveAFileChangedAfterItsApproval()
    {
        Install();
        File.WriteAllText(FilePath, Content.Replace("10", "20", StringComparison.Ordinal));

        store.Delete(directory, Name, out var deleted);
        store.Undelete(deleted!);

        Assert.Equal(ApprovalStatus.Changed, Loaded()!.Status);
    }

    [Fact]
    public void UndoNeverOverwritesSomethingSavedSince()
    {
        Install();
        store.Delete(directory, Name, out var deleted);
        File.WriteAllText(FilePath, "something newer");

        Assert.NotNull(store.Undelete(deleted!));
        Assert.Equal("something newer", File.ReadAllText(FilePath));
        Assert.Empty(approvals.Read());
    }

    [Fact]
    public void AFileThatIsAlreadyGoneIsReported()
    {
        Assert.NotNull(store.Delete(directory, Name, out var deleted));
        Assert.Null(deleted);
    }

    [Fact]
    public void ABrokenFileCanBeDeleted()
    {
        File.WriteAllText(FilePath, "{ not json");

        Assert.Null(store.Delete(directory, Name, out _));
        Assert.Empty(store.Load(directory));
    }

    [Fact]
    public void ANameThatPointsOutsideTheFolderIsRefused()
    {
        var outside = directory + "-state/keep.json";
        File.WriteAllText(outside, "{}");

        Assert.NotNull(store.Delete(directory, $"../{Path.GetFileName(directory)}-state/keep.json", out _));
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public void FailingToForgetTheApprovalStillDeletes()
    {
        Install();
        approvals.FailWrites = true;

        Assert.Null(store.Delete(directory, Name, out var deleted));
        Assert.NotNull(deleted);
        Assert.False(File.Exists(FilePath));
    }
}
