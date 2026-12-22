namespace Thirdkey.Windows;

/// <summary>
/// Where the agent keeps its state.
/// </summary>
/// <remarks>
/// Shared because two executables read it. The agent owns this data at runtime, but the CLI is
/// where anything console-shaped lives — listing automations, approving them, turning autostart
/// on — so both need to agree on the locations. Two copies of these strings would drift, and the
/// symptom would be a CLI that approves an automation the agent never sees.
/// </remarks>
public static class AgentPaths
{
    /// <summary>Root of everything Thirdkey stores for this user.</summary>
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Thirdkey");

    /// <summary>The root under the app's old name. Read only to bring its contents over.</summary>
    public static string LegacyRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HotkeyAI");

    /// <summary>Held by the running agent, so that a second one does not start.</summary>
    /// <remarks>
    /// Still the old name, on purpose. Agents from before the rename hold this one, and a new name
    /// would let the old and new agents run side by side and fight over the hotkeys.
    /// </remarks>
    public const string AgentMutex = @"Local\HotkeyAI.Agent.SingleInstance";

    /// <summary>Signalled by a second start, to ask the running agent to show its window.</summary>
    public const string ShowWindowEvent = @"Local\Thirdkey.Agent.ShowWindow";

    /// <summary>The folder watched for automation plans.</summary>
    public static string Automations { get; } = Path.Combine(Root, "automations");

    /// <summary>DPAPI-protected approval records.</summary>
    public static string Approvals { get; } = Path.Combine(Root, "approvals.dat");

    /// <summary>Apps the user picked on this PC, DPAPI-protected.</summary>
    public static string PickedApps { get; } = Path.Combine(Root, "apps.dat");

    /// <summary>Folders and drives the user has let hotkeys use, DPAPI-protected.</summary>
    public static string AllowedFolders { get; } = Path.Combine(Root, "folders.dat");

    /// <summary>Automations the user has switched off.</summary>
    public static string Disabled { get; } = Path.Combine(Root, "disabled.json");

    /// <summary>What the user says about whether each automation actually works.</summary>
    public static string Health { get; } = Path.Combine(Root, "health.json");

    /// <summary>How each automation's last run went.</summary>
    public static string LastRuns { get; } = Path.Combine(Root, "runs.json");

    /// <summary>The user's preferences, such as the builder's maximum steps per automation.</summary>
    public static string Settings { get; } = Path.Combine(Root, "settings.json");

    /// <summary>Which hotkeys last registered successfully, and when.</summary>
    public static string HotkeyHistory { get; } = Path.Combine(Root, "hotkeys.json");

    /// <summary>Past versions of each plan, one folder per automation.</summary>
    public static string Versions { get; } = Path.Combine(Root, "versions");

    /// <summary>Folder holding the agent's daily logs.</summary>
    public static string Logs { get; } = Path.Combine(Root, "logs");

    /// <summary>Today's log file.</summary>
    public static string LogForToday() =>
        Path.Combine(Logs, $"agent-{DateTimeOffset.Now:yyyy-MM-dd}.log");
}
