using Thirdkey.Engine.Store;

namespace Thirdkey.Engine.Tests;

/// <summary>
/// The rename from Hotkey AI must not cost anyone their automations, approvals or off switches.
/// </summary>
public sealed class StoreMigrationTests : IDisposable
{
    private readonly string root =
        Path.Combine(Path.GetTempPath(), "thirdkey-migration-" + Guid.NewGuid().ToString("N")[..8]);

    private string Old => Path.Combine(root, "HotkeyAI");

    private string New => Path.Combine(root, "Thirdkey");

    public StoreMigrationTests()
    {
        Directory.CreateDirectory(Old);
        Directory.CreateDirectory(New);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static void Write(string folder, string name, string text)
    {
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private string Read(string name) => File.ReadAllText(Path.Combine(New, name));

    [Fact]
    public void EverythingIsBroughtOverUnchanged()
    {
        string[] names =
        [
            "approvals.dat", "disabled.json", "health.json", "settings.json", "hotkeys.json",
            Path.Combine("automations", "a.json"), Path.Combine("versions", "a", "1.json"),
            Path.Combine("logs", "agent-2026-12-01.log"),
        ];

        foreach (var name in names)
        {
            Write(Old, name, "was " + name);
        }

        Assert.True(StoreMigration.IsNeeded(Old, New));

        var result = StoreMigration.Run(Old, New);

        Assert.Null(result.Error);
        Assert.Empty(result.Kept);
        Assert.All(names, name => Assert.Equal("was " + name, Read(name)));
        Assert.False(Directory.Exists(Old));
        Assert.False(StoreMigration.IsNeeded(Old, New));
    }

    [Fact]
    public void AnAppAlreadyInstalledInTheNewFolderDoesNotStopIt()
    {
        // The documented install puts the program in a subfolder of the store, so the new folder
        // exists before the new app first runs. The old program stays where it is.
        Write(New, Path.Combine("app", "thirdkey-agent.exe"), "new");
        Write(Old, Path.Combine("app", "hotkeyai-agent.exe"), "old");
        Write(Old, Path.Combine("automations", "a.json"), "plan");

        Assert.Null(StoreMigration.Run(Old, New).Error);

        Assert.Equal("plan", Read(Path.Combine("automations", "a.json")));
        Assert.True(File.Exists(Path.Combine(Old, "app", "hotkeyai-agent.exe")));
        Assert.False(StoreMigration.IsNeeded(Old, New));
    }

    [Fact]
    public void NothingInTheNewStoreIsOverwritten()
    {
        Write(Old, "approvals.dat", "old");
        Write(New, "approvals.dat", "new");
        Write(Old, Path.Combine("automations", "same.json"), "old");
        Write(New, Path.Combine("automations", "same.json"), "new");
        Write(Old, Path.Combine("automations", "other.json"), "other");

        var result = StoreMigration.Run(Old, New);

        Assert.Equal("new", Read("approvals.dat"));
        Assert.Equal("new", Read(Path.Combine("automations", "same.json")));
        Assert.Equal("other", Read(Path.Combine("automations", "other.json")));
        Assert.Equal(["approvals.dat", Path.Combine("automations", "same.json")], result.Kept);
        Assert.Equal("old", File.ReadAllText(Path.Combine(Old, "approvals.dat")));
        Assert.False(StoreMigration.IsNeeded(Old, New));
    }

    [Fact]
    public void ALogFromTheSameDayKeepsItsDateSoRetentionStillFindsIt()
    {
        Write(Old, Path.Combine("logs", "agent-2026-12-22.log"), "old");
        Write(New, Path.Combine("logs", "agent-2026-12-22.log"), "new");

        StoreMigration.Run(Old, New);

        Assert.Equal("new", Read(Path.Combine("logs", "agent-2026-12-22.log")));
        Assert.Equal("old", Read(Path.Combine("logs", "agent-2026-12-22.hotkeyai.log")));
        Assert.False(Directory.Exists(Old));
    }

    [Fact]
    public void AFailureLeavesTheRestTogetherAndTheNextRunFinishes()
    {
        Write(Old, "approvals.dat", "approved");
        Write(Old, Path.Combine("automations", "a.json"), "plan");

        // A new root that is not there makes the first move fail.
        Directory.Delete(New);
        var failed = StoreMigration.Run(Old, New);

        Assert.NotNull(failed.Error);
        Assert.Empty(failed.Moved);
        Assert.True(File.Exists(Path.Combine(Old, "automations", "a.json")));

        // The agent creates its folders and carries on after a failure.
        Directory.CreateDirectory(Path.Combine(New, "automations"));
        Assert.True(StoreMigration.IsNeeded(Old, New));

        Assert.Null(StoreMigration.Run(Old, New).Error);
        Assert.Equal("approved", Read("approvals.dat"));
        Assert.Equal("plan", Read(Path.Combine("automations", "a.json")));
    }

    [Fact]
    public void WithNoOldInstallItDoesNothing()
    {
        Directory.Delete(Old);

        Assert.False(StoreMigration.IsNeeded(Old, New));

        var result = StoreMigration.Run(Old, New);

        Assert.Null(result.Error);
        Assert.Empty(result.Moved);
    }
}
