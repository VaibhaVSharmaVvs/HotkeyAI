using Thirdkey.Core.Dsl;

namespace Thirdkey.Core.Policy;

/// <summary>
/// The boxes where Windows runs what is typed: the Run box, Start and Windows search.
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

    /// <summary>Whether a program is Start, Windows search or a launcher like them.</summary>
    /// <param name="processName">Its process, with or without <c>.exe</c>, or null if unknown.</param>
    public static bool IsLauncher(string? processName) =>
        processName is not null
        && Processes.Contains(
            processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? processName[..^4]
                : processName);

    /// <summary>Whether a key press opens the Run box, Start, search or the Win+X menu.</summary>
    public static bool IsOpenedBy(IReadOnlyList<KeyName> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        return Openers.Any(chord => chord.SetEquals(keys));
    }
}
