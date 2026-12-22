using Thirdkey.Core.Dsl;

namespace Thirdkey.Core.Catalog;

/// <summary>The keys of a "Press keys" step, as text and back.</summary>
/// <remarks>
/// Not <see cref="HotkeyChord"/>: a hotkey needs a modifier, because it takes the key away from every
/// other app. Pressing Enter or F5 on its own takes nothing away.
/// </remarks>
public static class KeyPress
{
    private static readonly Dictionary<string, KeyName> ByName =
        Enum.GetValues<KeyName>().ToDictionary(k => WireName.Of(k), StringComparer.OrdinalIgnoreCase);

    /// <summary>The keys as text, such as <c>CTRL+SHIFT+T</c>, modifiers first.</summary>
    public static string Format(IReadOnlyList<KeyName> keys) =>
        string.Join('+', HotkeyChord.Normalise(keys).Select(k => WireName.Of(k)));

    /// <summary>Read what <see cref="Format"/> wrote, or null if it names a key that does not exist.</summary>
    public static IReadOnlyList<KeyName>? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var keys = new List<KeyName>();

        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            if (!ByName.TryGetValue(part, out var key))
            {
                return null;
            }

            keys.Add(key);
        }

        return HotkeyChord.Normalise(keys);
    }

    /// <summary>Why these keys cannot be pressed for the user, or null if they can.</summary>
    public static string? Problem(IReadOnlyList<KeyName> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        if (keys.Count(k => !Keys.IsModifier(k)) != 1)
        {
            return "Choose one key, with or without Ctrl, Alt, Shift and Win.";
        }

        if (HotkeyChord.IsPanic(keys))
        {
            return "Ctrl+Alt+Shift+Esc stops a running automation, so a step can't press it.";
        }

        if (keys.ToHashSet().SetEquals([KeyName.Win, KeyName.L]))
        {
            return "Windows doesn't let apps press Win+L. Use Lock the PC instead.";
        }

        return keys.ToHashSet().SetEquals([KeyName.Ctrl, KeyName.Alt, KeyName.Delete])
            ? "Windows doesn't let apps press Ctrl+Alt+Delete."
            : null;
    }
}
