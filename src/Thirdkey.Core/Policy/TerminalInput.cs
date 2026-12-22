using Thirdkey.Core.Dsl;

namespace Thirdkey.Core.Policy;

/// <summary>
/// Which windows are terminals, and which key presses a hotkey may still send while one is in front.
/// </summary>
/// <remarks>
/// Part of safety controls 2 and 3. Text that reaches a terminal is a command, so typing there is
/// refused, and so is every key press except the few that Windows itself uses to switch or arrange
/// windows. Pasting is a key press, so the same rule covers it.
/// <para>
/// Pure functions over text, so they are tested on Linux. The Windows layer supplies the class name
/// and the process name of the window in front.
/// </para>
/// </remarks>
public static class TerminalInput
{
    /// <summary>
    /// Window classes that belong to a terminal, whatever program is running inside it.
    /// </summary>
    /// <remarks>
    /// The console class matters most: the window of a console program is reported as belonging to
    /// that program, so its process name can be anything.
    /// </remarks>
    private static readonly HashSet<string> Classes = new(StringComparer.OrdinalIgnoreCase)
    {
        "ConsoleWindowClass", "PseudoConsoleWindow", "CASCADIA_HOSTING_WINDOW_CLASS",
        "VirtualConsoleClass", "mintty", "PuTTY", "org.wezfurlong.wezterm",
    };

    private static readonly HashSet<string> Processes = new(StringComparer.OrdinalIgnoreCase)
    {
        "WindowsTerminal", "wt", "conhost", "OpenConsole", "cmd", "powershell", "pwsh",
        "powershell_ise", "wsl", "mintty", "git-bash", "git-cmd", "ConEmu", "ConEmu64",
        "alacritty", "wezterm", "wezterm-gui", "kitty", "ghostty", "rio", "Hyper", "Tabby",
        "warp", "FluentTerminal.App", "putty", "kitty_portable", "MobaXterm", "Termius",
    };

    /// <summary>
    /// Key presses Windows handles itself to switch or arrange windows. An allowlist, because a
    /// terminal acts on almost any other key, including Up and Enter on their own.
    /// </summary>
    private static readonly HashSet<KeyName>[] WindowChords =
    [
        [KeyName.Alt, KeyName.Tab],
        [KeyName.Alt, KeyName.Shift, KeyName.Tab],
        [KeyName.Win, KeyName.Tab],
        [KeyName.Win, KeyName.D],
        [KeyName.Win, KeyName.M],
        [KeyName.Win, KeyName.Up],
        [KeyName.Win, KeyName.Down],
        [KeyName.Win, KeyName.Left],
        [KeyName.Win, KeyName.Right],
        [KeyName.Win, KeyName.Shift, KeyName.Left],
        [KeyName.Win, KeyName.Shift, KeyName.Right],
    ];

    /// <summary>Whether a window is a terminal.</summary>
    /// <param name="className">Its window class.</param>
    /// <param name="processName">Its process, with or without <c>.exe</c>, or null if unknown.</param>
    public static bool IsTerminal(string? className, string? processName)
    {
        if (className is not null && Classes.Contains(className))
        {
            return true;
        }

        if (processName is null)
        {
            return false;
        }

        return Processes.Contains(
            processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? processName[..^4]
                : processName);
    }

    /// <summary>Whether a key press only switches or arranges windows.</summary>
    public static bool IsWindowChord(IReadOnlyList<KeyName> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        return WindowChords.Any(chord => chord.SetEquals(keys));
    }
}
