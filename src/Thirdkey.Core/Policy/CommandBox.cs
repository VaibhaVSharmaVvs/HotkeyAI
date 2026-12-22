using Thirdkey.Core.Dsl;

namespace Thirdkey.Core.Policy;

/// <summary>
/// The boxes where Windows runs what is typed: the Run box, Start, Windows search and File Explorer's
/// address bar.
/// </summary>
/// <remarks>
/// Part of safety controls 2 and 3, for the same reason as <see cref="TerminalInput"/>: text typed
/// there and followed by Enter starts a program.
/// <para>
/// Two checks, because neither is enough alone. The window in front is recognised by its program.
/// But a box takes a moment to appear after its key press, and until then the old window is still in
/// front, so a hotkey that opens one may not type for the rest of that run either.
/// </para>
/// </remarks>
public static class CommandBox
{
    /// <summary>
    /// Programs that own nothing but such a box. The Run box is not here: it belongs to File Explorer
    /// or Task Manager, so the Windows layer recognises the dialog itself.
    /// </summary>
    private static readonly HashSet<string> Processes = new(StringComparer.OrdinalIgnoreCase)
    {
        "StartMenuExperienceHost", "SearchHost", "SearchApp", "SearchUI",
        "PowerToys.PowerLauncher", "Microsoft.CmdPal.UI",
    };

    private static readonly HashSet<KeyName>[] Openers =
    [
        [KeyName.Win],
        [KeyName.Ctrl, KeyName.Esc],
        [KeyName.Win, KeyName.R],
        [KeyName.Win, KeyName.S],
        [KeyName.Win, KeyName.Q],
        [KeyName.Win, KeyName.X],
    ];

    /// <summary>
    /// Key presses that can neither enter text in the address bar nor run what is there. Copying the
    /// folder path is the common one. An allowlist, like the one for terminals.
    /// </summary>
    private static readonly HashSet<KeyName>[] AddressBarChords =
    [
        [KeyName.Esc],
        [KeyName.Tab],
        [KeyName.Shift, KeyName.Tab],
        [KeyName.Ctrl, KeyName.A],
        [KeyName.Ctrl, KeyName.C],
        [KeyName.Ctrl, KeyName.L],
        [KeyName.Alt, KeyName.D],
        [KeyName.Ctrl, KeyName.N],
        [KeyName.Ctrl, KeyName.T],
        [KeyName.Ctrl, KeyName.W],
    ];

    /// <summary>Whether a program is Start, Windows search or a launcher like them.</summary>
    /// <param name="processName">Its process, with or without <c>.exe</c>, or null if unknown.</param>
    public static bool IsLauncher(string? processName) =>
        processName is not null
        && Processes.Contains(
            processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? processName[..^4]
                : processName);

    /// <summary>
    /// Whether the focused control in File Explorer is the address bar, from the classes of the
    /// windows around it, or from the automation ids of the elements around it in Windows 11.
    /// </summary>
    /// <remarks>
    /// Names from inside Windows, not translated text. The folder search box is
    /// <c>FileExplorerSearchBox</c>, and a file being renamed sits in the file list, so neither
    /// matches. If Windows renames these, the address bar stops being recognised; nothing else is
    /// refused by mistake.
    /// </remarks>
    public static bool IsAddressBar(IEnumerable<string> around)
    {
        ArgumentNullException.ThrowIfNull(around);

        return around.Any(name => name is "Address Band Root" or "PART_AutoSuggestBox");
    }

    /// <summary>Whether a key press may be sent while the address bar has the focus.</summary>
    public static bool IsSafeInAddressBar(IReadOnlyList<KeyName> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        return TerminalInput.IsWindowChord(keys) || AddressBarChords.Any(chord => chord.SetEquals(keys));
    }

    /// <summary>Whether a key press opens the Run box, Start, search or the Win+X menu.</summary>
    public static bool IsOpenedBy(IReadOnlyList<KeyName> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        return Openers.Any(chord => chord.SetEquals(keys));
    }
}
