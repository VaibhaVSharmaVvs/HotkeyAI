using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Thirdkey.Ui;

/// <summary>Help: how to stop a run, where the app went, and why a hotkey may do nothing.</summary>
internal static class HelpDialog
{
    internal static void Show(Window owner, IDashboardHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var window = Fluent.Dialog(owner, "Help", 620, 640);
        var text = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };

        void Topic(string title, params string[] lines)
        {
            var heading = Fluent.Section(title);
            heading.Margin = new Thickness(0, text.Children.Count > 0 ? 20 : 0, 0, 0);
            text.Children.Add(heading);

            foreach (var line in lines)
            {
                var said = Fluent.Body(line);
                said.Margin = new Thickness(0, 6, 0, 0);
                text.Children.Add(said);
            }
        }

        // First, because it is the one thing worth knowing before it is needed.
        Topic("Stop a running automation");
        var keys = Fluent.KeyChips("Ctrl + Alt + Shift + Esc");
        keys.Margin = new Thickness(0, 8, 0, 0);
        text.Children.Add(keys);
        var stop = Fluent.Body(
            "Press these keys at any time, in any app. If they don't work, right-click the Thirdkey "
            + "icon next to the clock and choose Stop running automation.");
        stop.Margin = new Thickness(0, 6, 0, 0);
        text.Children.Add(stop);

        Topic(
            "Make a hotkey",
            "Choose New automation. Give it a name, press the keys you want, and add the steps it should run.",
            "Test runs the steps once, for real, before you save. Saving turns the hotkey on.");

        Topic(
            "Find Thirdkey again",
            "Closing this window doesn't stop your hotkeys. Click the Thirdkey icon next to the clock, or "
            + "start Thirdkey again, to open it. To stop everything, right-click the icon and choose Quit Thirdkey.",
            "Hotkeys only work while Thirdkey is running. Start at login is in Settings.");

        Topic(
            "If a hotkey does nothing",
            "Look at its row in the list. It says if the automation is off, waiting for review, or didn't finish last time. "
            + "Repair says what went wrong and takes you to the step.",
            "If the row looks fine, another app may be using the same keys. Click the keys to choose others.");

        Topic(
            "What hotkeys can't do",
            "They can't type, paste or press keys in a terminal, such as PowerShell or Command Prompt, because the text "
            + "would run as a command. The Run box, Start, Windows search and File Explorer's address bar are blocked for the same reason.",
            "They can't type into password boxes, or into apps that run as administrator.");

        Topic(
            "Waiting for review",
            "An automation that was added or changed outside this app won't run until you have read it and approved it.");

        Topic("Keys in this window", "Ctrl+N makes a new automation. F1 opens this help. Esc closes a window or goes back.");

        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = text,
            Focusable = true,
            Margin = new Thickness(0, 16, 0, 0),
        };

        scroller.Resources.Add(typeof(ScrollBar), Fluent.SlimScrollBar());

        var layout = new DockPanel { Margin = new Thickness(24) };
        var heading = Fluent.Heading("Help");
        DockPanel.SetDock(heading, Dock.Top);
        layout.Children.Add(heading);

        var close = Fluent.TextButton("Close", window.Close);
        var buttons = Fluent.Buttons(Fluent.TextButton("Open today's log", host.OpenLog), close);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        layout.Children.Add(scroller);

        window.Content = layout;
        window.Loaded += (_, _) => close.Focus();
        window.ShowDialog();
    }
}
