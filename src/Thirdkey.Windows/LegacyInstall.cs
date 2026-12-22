using Thirdkey.Engine.Store;

namespace Thirdkey.Windows;

/// <summary>
/// Brings over what the app stored for this user when it was called Hotkey AI.
/// </summary>
public static class LegacyInstall
{
    /// <summary>
    /// Move the old data. Only while holding <see cref="AgentPaths.AgentMutex"/>: an old agent
    /// that is still running owns these files.
    /// </summary>
    public static MigrationResult MoveData()
    {
        // The root comes first so that it is created with its own DACL.
        StoreAcl.EnsureRoot();
        return StoreMigration.Run(AgentPaths.LegacyRoot, AgentPaths.Root);
    }

    /// <summary>The same, for the CLI, which does not hold the agent's mutex.</summary>
    /// <returns>Null when there is nothing left to do, or why the old data cannot be used yet.</returns>
    /// <remarks>
    /// The CLI cannot leave this to the agent. Approving something before the old approvals had
    /// moved would create a new approvals file, and the old one would then never be brought over.
    /// </remarks>
    public static string? MoveDataForCli()
    {
        try
        {
            if (!StoreMigration.IsNeeded(AgentPaths.LegacyRoot, AgentPaths.Root))
            {
                return null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not read {AgentPaths.LegacyRoot}: {ex.Message}";
        }

        using var mutex = new Mutex(initiallyOwned: false, AgentPaths.AgentMutex);
        bool owned;

        try
        {
            owned = mutex.WaitOne(TimeSpan.Zero);
        }
        catch (AbandonedMutexException)
        {
            owned = true;
        }

        if (!owned)
        {
            return "Your automations are still in the old Hotkey AI folder, and an agent is running. "
                   + "Quit it from the tray, then run this again.";
        }

        try
        {
            return MoveData().Error is { } error
                ? $"Could not bring over your automations from {AgentPaths.LegacyRoot}: {error}"
                : null;
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }
}
