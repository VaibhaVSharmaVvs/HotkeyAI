using Thirdkey.Core.Policy;

namespace Thirdkey.Core.Catalog;

/// <summary>An application the builder can offer in an App picker.</summary>
/// <param name="Name">The logical name from <see cref="AppRegistry"/>.</param>
/// <param name="DisplayName">What the user reads.</param>
/// <param name="ProcessName">
/// The process the app runs as, without <c>.exe</c>, or null when it cannot be named reliably.
/// Null means a step can launch the app but cannot target its window or process, and cannot
/// confirm that it started.
/// </param>
public sealed record CatalogApp(string Name, string DisplayName, string? ProcessName)
{
    /// <summary>
    /// Whether seeing <see cref="ProcessName"/> running is good evidence that opening it worked.
    /// </summary>
    /// <remarks>
    /// False for a picked app: its process name is read off a file name nobody has checked, and a
    /// wrong one would fail a step on a PC where the app opened perfectly.
    /// </remarks>
    public bool ConfirmsLaunch { get; init; } = true;

    /// <summary>Whether the app can be opened with a file or folder.</summary>
    public bool TakesPath { get; init; } = true;
}

/// <summary>
/// Display names and process names for the logical applications in <see cref="AppRegistry"/>.
/// </summary>
/// <remarks>
/// <para>
/// The process name is what lets a step verify a launch (<c>process_running</c>) and target a
/// window (<c>focus_window</c>, <c>terminate_process</c>). Where one logical app runs as different
/// processes on different machines, it is deliberately null rather than a guess: a wrong process
/// name would make a step fail on a machine where the app works perfectly, or report a launch as
/// verified because some unrelated process happened to be running.
/// </para>
/// <list type="bullet">
/// <item><c>explorer</c>: the desktop shell is always running as <c>explorer</c>, so a check on it
/// is vacuous and closing it would take the taskbar down.</item>
/// <item><c>powershell</c>: resolves to <c>pwsh</c> or <c>powershell</c>, and its window belongs to
/// the console host or Windows Terminal, not to either.</item>
/// <item><c>teams</c> and <c>outlook</c>: each ships in two generations with different process
/// names (<c>ms-teams</c>/<c>Teams</c>, <c>olk</c>/<c>OUTLOOK</c>).</item>
/// </list>
/// <para>
/// Every name in <see cref="AppRegistry.KnownApps"/> must appear here; a test enforces it.
/// </para>
/// </remarks>
public static class CatalogApps
{
    public static IReadOnlyList<CatalogApp> All { get; } =
    [
        new("chrome", "Google Chrome", "chrome"),
        new("cursor", "Cursor", "Cursor"),
        new("discord", "Discord", "Discord"),
        new("edge", "Microsoft Edge", "msedge"),
        new("explorer", "File Explorer", null),
        new("firefox", "Firefox", "firefox"),
        new("notepad", "Notepad", "Notepad"),
        new("obsidian", "Obsidian", "Obsidian"),
        new("outlook", "Outlook", null),
        new("powershell", "PowerShell", null),
        new("slack", "Slack", "slack"),
        new("spotify", "Spotify", "Spotify"),
        new("teams", "Microsoft Teams", null),
        new("terminal", "Windows Terminal", "WindowsTerminal"),
        new("vscode", "Visual Studio Code", "Code"),
    ];

    /// <summary>The app with this logical name, ignoring case, or null.</summary>
    public static CatalogApp? Find(string? name) =>
        name is null
            ? null
            : All.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The app with this name among those the policy allows: known, or picked on this PC.</summary>
    public static CatalogApp? Find(string? name, PolicyOptions policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        if (Find(name) is { } known)
        {
            return policy.KnownApps.Contains(known.Name) ? known : null;
        }

        return policy.PickedApps.Find(name) is { } picked
            ? new CatalogApp(picked.Name, picked.DisplayName, picked.ProcessName)
            {
                ConfirmsLaunch = false,
                TakesPath = picked.Kind == PickedAppKind.Desktop,
            }
            : null;
    }
}
