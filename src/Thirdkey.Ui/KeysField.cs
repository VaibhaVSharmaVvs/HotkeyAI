using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Thirdkey.Core;
using Thirdkey.Core.Catalog;
using Thirdkey.Core.Dsl;

namespace Thirdkey.Ui;

/// <summary>
/// The keys of a "Press keys" step: four checkboxes and a list of keys.
/// </summary>
/// <remarks>
/// Chosen, not captured like the hotkey is. Many of the keys worth pressing cannot be captured here:
/// Tab and Esc work this window, and Win+Left moves it.
/// </remarks>
internal sealed class KeysField : StackPanel
{
    private static readonly KeyName[] Modifiers = [KeyName.Ctrl, KeyName.Alt, KeyName.Shift, KeyName.Win];

    private static readonly KeyName[] Common =
    [
        KeyName.Enter, KeyName.Tab, KeyName.Esc, KeyName.Space, KeyName.Backspace, KeyName.Delete, KeyName.Insert,
        KeyName.Left, KeyName.Right, KeyName.Up, KeyName.Down, KeyName.Home, KeyName.End, KeyName.PageUp,
        KeyName.PageDown,
    ];

    /// <summary>Keys whose symbol depends on the keyboard's language, so no label here would be right.</summary>
    private static readonly KeyName[] Unlabelled =
        [KeyName.Oem1, KeyName.Oem2, KeyName.Oem3, KeyName.Oem4, KeyName.Oem5, KeyName.Oem6, KeyName.Oem7];

    private readonly Dictionary<KeyName, CheckBox> boxes = [];
    private readonly SearchDropdown key;

    internal KeysField(string? value, string name)
    {
        var keys = KeyPress.Parse(value) ?? [];
        var main = keys.Where(k => !Keys.IsModifier(k)).Select(k => WireName.Of(k)).FirstOrDefault();

        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };

        foreach (var modifier in Modifiers)
        {
            var label = Label(modifier);
            var box = Fluent.Check(label, keys.Contains(modifier), _ => Report(), Palette.Accent);
            box.Foreground = Palette.Text;
            box.Margin = new Thickness(0, 0, 16, 0);
            AutomationProperties.SetName(box, $"{label}, {name}");
            boxes[modifier] = box;
            row.Children.Add(box);
        }

        Children.Add(row);

        key = new SearchDropdown(
            [
                .. Enum.GetValues<KeyName>()
                    .Where(k => !Keys.IsModifier(k))
                    .Where(k => !Unlabelled.Contains(k) || WireName.Of(k) == main)
                    .OrderBy(k => Array.IndexOf(Common, k) is >= 0 and var at ? at : int.MaxValue)
                    .Select(k => new DropdownItem(WireName.Of(k), Label(k), Group: Common.Contains(k) ? "Common" : "Other keys")),
            ],
            "Choose a key", searchable: true, "Search keys", "keys");

        key.SelectedValue = main;
        AutomationProperties.SetName(key.Field, name);
        key.Chosen += _ => Report();
        key.Closed += () => Left?.Invoke();
        Children.Add(key);
    }

    /// <summary>The keys, as <see cref="KeyPress.Format"/> writes them. Empty if none are chosen.</summary>
    internal event Action<string>? Changed;

    internal event Action? Left;

    internal FrameworkElement FocusTarget => key.Field;

    internal void SetError(bool on) => key.SetError(on);

    private void Report()
    {
        var keys = Modifiers.Where(m => boxes[m].IsChecked == true).ToList();

        if (KeyPress.Parse(key.SelectedValue) is [var main, ..])
        {
            keys.Add(main);
        }

        Changed?.Invoke(keys.Count == 0 ? "" : KeyPress.Format(keys));
    }

    private static string Label(KeyName key) => key switch
    {
        KeyName.PageUp => "Page Up",
        KeyName.PageDown => "Page Down",
        KeyName.Left => "Left arrow",
        KeyName.Right => "Right arrow",
        KeyName.Up => "Up arrow",
        KeyName.Down => "Down arrow",
        KeyName.OemComma => "Comma",
        KeyName.OemPeriod => "Full stop",
        KeyName.OemMinus => "Minus",
        KeyName.OemPlus => "Plus",
        _ => PlanRenderer.DescribeTrigger(new Core.Dsl.Trigger { Keys = [key] }),
    };
}
