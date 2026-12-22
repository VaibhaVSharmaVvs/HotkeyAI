namespace Thirdkey.Engine.Store;

/// <summary>What <see cref="StoreMigration.Run"/> did.</summary>
/// <param name="Moved">Names of the files and folders that were brought over.</param>
/// <param name="Kept">Old files left where they were, because the new store already has its own.</param>
/// <param name="Error">Why it stopped early, or null. Nothing is lost: a later run carries on.</param>
public sealed record MigrationResult(
    IReadOnlyList<string> Moved, IReadOnlyList<string> Kept, string? Error);

/// <summary>
/// Moves the user's data from the folder the app used under its old name, Hotkey AI.
/// </summary>
/// <remarks>
/// <para>
/// Moved item by item rather than by renaming the whole folder, because the documented place to
/// install the app is a subfolder of the store. The new app is therefore already sitting in the
/// new folder before it first runs, and "rename if the new one does not exist" would never fire —
/// the user's hotkeys would simply appear to be gone. The old program folder is left alone.
/// </para>
/// <para>
/// Nothing is overwritten and nothing is deleted except folders this empties. Approvals go first
/// and the first failure stops the rest, so a locked file cannot leave the automations in the new
/// store with their approvals and off switches in the old one. Running it again is safe.
/// </para>
/// </remarks>
public static class StoreMigration
{
    // Approvals first, then the off switches: see the remarks above.
    private static readonly string[] Files =
        ["approvals.dat", "disabled.json", "health.json", "settings.json", "hotkeys.json"];

    private const string Logs = "logs";

    private static readonly string[] Folders = ["versions", Logs, "automations"];

    /// <summary>Whether the old folder still holds anything to bring over.</summary>
    /// <remarks>Files kept because of a clash do not count, or this would never settle.</remarks>
    public static bool IsNeeded(string oldRoot, string newRoot) =>
        Files.Any(f => File.Exists(Path.Combine(oldRoot, f)) && !Path.Exists(Path.Combine(newRoot, f)))
        || Folders.Any(f => HasSomethingToMove(Path.Combine(oldRoot, f), Path.Combine(newRoot, f)));

    /// <summary>Bring everything over. The new root must already exist.</summary>
    public static MigrationResult Run(string oldRoot, string newRoot)
    {
        var moved = new List<string>();
        var kept = new List<string>();

        if (!Directory.Exists(oldRoot))
        {
            return new MigrationResult(moved, kept, null);
        }

        try
        {
            foreach (var file in Files)
            {
                MoveFile(oldRoot, newRoot, file, moved, kept);
            }

            foreach (var folder in Folders)
            {
                MoveFolder(oldRoot, newRoot, folder, moved, kept);
            }

            RemoveIfEmpty(oldRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new MigrationResult(moved, kept, ex.Message);
        }

        return new MigrationResult(moved, kept, null);
    }

    private static void MoveFile(
        string oldRoot, string newRoot, string name, List<string> moved, List<string> kept)
    {
        var from = Path.Combine(oldRoot, name);
        var to = Path.Combine(newRoot, name);

        if (!File.Exists(from))
        {
            return;
        }

        if (Path.Exists(to))
        {
            kept.Add(name);
            return;
        }

        File.Move(from, to);
        moved.Add(name);
    }

    private static void MoveFolder(
        string oldRoot, string newRoot, string name, List<string> moved, List<string> kept)
    {
        var from = Path.Combine(oldRoot, name);
        var to = Path.Combine(newRoot, name);

        if (!Directory.Exists(from))
        {
            return;
        }

        if (!Path.Exists(to))
        {
            Directory.Move(from, to);
            moved.Add(name);
            return;
        }

        // A link is moved whole or not at all. Walking through one would reach files that were
        // never in this store.
        if (IsLink(from))
        {
            kept.Add(name);
            return;
        }

        foreach (var directory in Directory.GetDirectories(from))
        {
            MoveFolder(oldRoot, newRoot, Path.Combine(name, Path.GetFileName(directory)), moved, kept);
        }

        foreach (var file in Directory.GetFiles(from))
        {
            var child = Path.Combine(name, Path.GetFileName(file));

            // Both apps can have logged today. The renamed copy keeps its date, so retention still
            // deletes it; left behind, a log full of window titles would stay forever.
            if (name == Logs && Path.Exists(Path.Combine(newRoot, child)))
            {
                var renamed = Path.Combine(name, Path.GetFileNameWithoutExtension(file) + ".hotkeyai.log");

                if (!Path.Exists(Path.Combine(newRoot, renamed)))
                {
                    File.Move(file, Path.Combine(newRoot, renamed));
                    moved.Add(renamed);
                    continue;
                }
            }

            MoveFile(oldRoot, newRoot, child, moved, kept);
        }

        RemoveIfEmpty(from);
    }

    private static bool HasSomethingToMove(string from, string to)
    {
        if (!Directory.Exists(from))
        {
            return false;
        }

        if (!Path.Exists(to))
        {
            return true;
        }

        return !IsLink(from)
               && (Directory.GetFiles(from).Any(f => !Path.Exists(Path.Combine(to, Path.GetFileName(f))))
                   || Directory.GetDirectories(from)
                       .Any(d => HasSomethingToMove(d, Path.Combine(to, Path.GetFileName(d)))));
    }

    private static bool IsLink(string path) =>
        File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    private static void RemoveIfEmpty(string directory)
    {
        if (!Directory.EnumerateFileSystemEntries(directory).Any())
        {
            Directory.Delete(directory);
        }
    }
}
