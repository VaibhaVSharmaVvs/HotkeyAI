using Microsoft.Win32;

namespace Thirdkey.Windows;

/// <summary>
/// Starting the agent at login, through the per-user Run key.
/// </summary>
/// <remarks>
/// A scheduled task was the first choice, because it can carry a start delay. It does not work:
/// creating an ONLOGON task is refused with "Access is denied" for a non-elevated user on a
/// default Windows 11 install, with or without <c>/RU</c> and <c>/RL LIMITED</c>. Asking for
/// administrator rights was not an acceptable price — a tool whose whole premise is that the user
/// should not have to learn the Startup folder cannot then demand elevation, and an app that
/// registers global hotkeys and synthesises keystrokes is the last thing that should be teaching
/// people to click through UAC for it.
/// <para>
/// The Run key needs no elevation, is per-user, and is trivially reversible. It also shows up in
/// Task Manager's Startup tab, which is a real advantage here rather than a compromise: software
/// that reads every keystroke should be visible in the place people look for exactly that, and
/// removable without going near this application.
/// </para>
/// <para>
/// The delay is not missed. Run entries are processed after the shell is up, which is what the
/// delay existed to wait for.
/// </para>
/// </remarks>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Value name, and what the user sees in Task Manager's Startup tab.</summary>
    private const string ValueName = "Thirdkey";

    /// <summary>The value name from when the app was called Hotkey AI.</summary>
    private const string LegacyValueName = "Hotkey AI";

    /// <summary>
    /// Where Windows records that someone switched a Run entry off in Task Manager or Settings.
    /// </summary>
    private const string ApprovedKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>Whether Thirdkey is set to start at login.</summary>
    public static bool IsEnabled() => Current() is not null;

    /// <summary>The command currently registered to run at login, if any.</summary>
    public static string? Current()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return (key?.GetValue(ValueName) ?? key?.GetValue(LegacyValueName)) as string;
        }
#pragma warning disable CA1031 // Reported as "not enabled" rather than thrown at the caller.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <summary>Register the running executable to start at login.</summary>
    /// <returns>Null on success, or the reason it failed.</returns>
    public static string? Enable()
    {
        var exe = Environment.ProcessPath;

        if (string.IsNullOrEmpty(exe))
        {
            return "Could not determine this executable's path.";
        }

        // The CLI and the agent are separate executables, and it is the agent that must start.
        var agent = Path.Combine(Path.GetDirectoryName(exe)!, "thirdkey-agent.exe");

        if (!File.Exists(agent))
        {
            return $"Could not find the agent next to this executable ({agent}).";
        }

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);

            if (key is null)
            {
                return $@"Could not open HKCU\{RunKey}.";
            }

            // Quoted: the path will contain spaces wherever this ends up installed, and an
            // unquoted Run value is parsed at the first one.
            key.SetValue(ValueName, $"\"{agent}\"");
            key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
            return null;
        }
#pragma warning disable CA1031 // Surfaced to the user as text; nothing here is worth crashing for.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// If the old app was set to start at login, start this one instead.
    /// </summary>
    /// <returns>Null on success or when there was nothing to do, or the reason it failed.</returns>
    public static string? BringOverLegacyEntry()
    {
        try
        {
            var agent = Path.Combine(
                Path.GetDirectoryName(Environment.ProcessPath) ?? "", "thirdkey-agent.exe");

            // Never swap a working entry for one that points at nothing.
            if (File.Exists(agent))
            {
                BringOverLegacyEntry(Registry.CurrentUser, agent);
            }

            return null;
        }
#pragma warning disable CA1031 // Reported in the log; the agent must still start.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return ex.Message;
        }
    }

    /// <summary>The same, under a key a test controls.</summary>
    /// <remarks>
    /// The new entry is written before the old one goes, so a failure in between leaves two
    /// entries rather than none. That is harmless: both agents use one mutex, so only one runs.
    /// </remarks>
    internal static void BringOverLegacyEntry(RegistryKey root, string agent)
    {
        using var run = root.OpenSubKey(RunKey, writable: true);

        if (run?.GetValue(LegacyValueName) is null)
        {
            return;
        }

        // Someone who switched the old entry off in Task Manager still has it, marked as off.
        // Without carrying that mark over, the rename would switch it back on.
        using var approved = root.OpenSubKey(ApprovedKey, writable: true);

        if (run.GetValue(ValueName) is null)
        {
            if (approved?.GetValue(LegacyValueName) is byte[] mark)
            {
                approved.SetValue(ValueName, mark, RegistryValueKind.Binary);
            }

            run.SetValue(ValueName, $"\"{agent}\"");
        }

        run.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        approved?.DeleteValue(LegacyValueName, throwOnMissingValue: false);
    }

    /// <summary>Stop starting at login. Succeeds whether or not it was enabled.</summary>
    /// <returns>Null on success, or the reason it failed.</returns>
    public static string? Disable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
            key?.DeleteValue(LegacyValueName, throwOnMissingValue: false);
            return null;
        }
#pragma warning disable CA1031 // Surfaced to the user as text.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return ex.Message;
        }
    }
}
