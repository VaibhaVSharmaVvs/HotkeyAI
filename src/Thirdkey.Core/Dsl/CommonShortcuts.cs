namespace Thirdkey.Core.Dsl;

/// <summary>
/// Combinations people already use for something else, which a hotkey would take from every app.
/// </summary>
/// <remarks>
/// A warning, not a rule, so it is kept apart from <see cref="HotkeyChord.Problems"/>. Windows
/// binds Ctrl+C without complaint, and Copy then stops working everywhere with nothing to connect
/// the two. Someone may still want that, so they are told and may go ahead.
/// <para>
/// Only shortcuts that mean the same thing in most apps. Listing every app's own would warn so
/// often that nobody reads it.
/// </para>
/// </remarks>
public static class CommonShortcuts
{
    private static readonly Dictionary<KeyName, string> WithCtrl = new()
    {
        [KeyName.A] = "Select all",
        [KeyName.B] = "Bold",
        [KeyName.C] = "Copy",
        [KeyName.F] = "Find",
        [KeyName.I] = "Italic",
        [KeyName.N] = "New",
        [KeyName.O] = "Open",
        [KeyName.P] = "Print",
        [KeyName.S] = "Save",
        [KeyName.T] = "New tab",
        [KeyName.U] = "Underline",
        [KeyName.V] = "Paste",
        [KeyName.W] = "Close tab",
        [KeyName.X] = "Cut",
        [KeyName.Y] = "Redo",
        [KeyName.Z] = "Undo",
        [KeyName.Tab] = "Next tab",
        [KeyName.Insert] = "Copy",
        [KeyName.Home] = "Go to the start",
        [KeyName.End] = "Go to the end",
        [KeyName.Left] = "Move by one word",
        [KeyName.Right] = "Move by one word",
        [KeyName.Backspace] = "Delete a word",
        [KeyName.Delete] = "Delete a word",
        [KeyName.F4] = "Close tab",
    };

    private static readonly Dictionary<KeyName, string> WithCtrlShift = new()
    {
        [KeyName.N] = "New private window or folder",
        [KeyName.S] = "Save as",
        [KeyName.T] = "Reopen closed tab",
        [KeyName.V] = "Paste without formatting",
        [KeyName.Z] = "Redo",
        [KeyName.Tab] = "Previous tab",
        [KeyName.Left] = "Select a word",
        [KeyName.Right] = "Select a word",
    };

    private static readonly Dictionary<KeyName, string> WithAlt = new()
    {
        [KeyName.F4] = "Close window",
        [KeyName.Left] = "Back",
        [KeyName.Right] = "Forward",
        [KeyName.Space] = "Window menu",
    };

    /// <summary>What a combination normally does, such as "Copy", or null if it is not common.</summary>
    public static string? NormalUse(IReadOnlyList<KeyName> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        if (!HotkeyChord.IsBindable(keys))
        {
            return null;
        }

        var key = keys.Single(k => !Keys.IsModifier(k));
        var ctrl = keys.Contains(KeyName.Ctrl);
        var alt = keys.Contains(KeyName.Alt);
        var shift = keys.Contains(KeyName.Shift);

        // The Windows key's own shortcuts are held by Windows, so binding one already fails.
        if (keys.Contains(KeyName.Win))
        {
            return null;
        }

        return (ctrl, alt, shift) switch
        {
            (true, false, false) => WithCtrl.GetValueOrDefault(key),
            (true, false, true) => WithCtrlShift.GetValueOrDefault(key),
            (false, true, false) => WithAlt.GetValueOrDefault(key),

            // Shift alone is typing: Shift+A would take the capital A from every app.
            (false, false, true) => IsFunctionKey(key) ? null : "typing or selecting text",
            _ => null,
        };
    }

    /// <summary>
    /// Combinations to offer instead, best first: the same key where possible, since that is the
    /// one the person chose to remember.
    /// </summary>
    /// <remarks>Whether one is free is for the caller to ask. Only Windows knows.</remarks>
    public static IEnumerable<IReadOnlyList<KeyName>> Alternatives(IReadOnlyList<KeyName> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        if (!HotkeyChord.IsBindable(keys))
        {
            return [];
        }

        var key = keys.Single(k => !Keys.IsModifier(k));

        IReadOnlyList<KeyName>[] candidates =
        [
            [KeyName.Ctrl, KeyName.Alt, key],
            [KeyName.Ctrl, KeyName.Shift, key],
            [KeyName.Alt, KeyName.Shift, key],
            [KeyName.Ctrl, KeyName.Alt, KeyName.Shift, key],
        ];

        // Ctrl+Alt+Delete belongs to Windows and can never be delivered to an app.
        return candidates.Where(c =>
            HotkeyChord.IsBindable(c)
            && NormalUse(c) is null
            && !(key == KeyName.Delete && c.Contains(KeyName.Ctrl) && c.Contains(KeyName.Alt)));
    }

    private static bool IsFunctionKey(KeyName key) => key is >= KeyName.F1 and <= KeyName.F12;
}
