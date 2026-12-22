using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace HotkeyAI.Ui;

/// <summary>
/// The tray's context menu, drawn in WPF.
/// </summary>
/// <remarks>
/// This replaced a WinForms <c>ContextMenuStrip</c>, for a reason worth recording. WPF sets the
/// process to per-monitor DPI awareness at startup; WinForms in the same process does not follow
/// unless separately configured, so its ToolStrip measured itself at 96 DPI while the shell drew
/// it scaled. On a 125% display the result was a menu with truncated labels and scroll arrows, in
/// which <b>Quit was below the fold and unreachable</b> — the one item a user must always be able
/// to reach. A WPF menu shares the framework that already owns the overlays and the dashboard, so
/// it is measured in the same units as everything else.
/// </remarks>
internal static class TrayMenu
{
    /// <summary>
    /// Show the menu at the cursor.
    /// </summary>
    /// <remarks>
    /// Must be called on the UI thread.
    /// </remarks>
    public static void Show(IReadOnlyList<TrayCommand> commands)
    {
        // A tray menu has no window to belong to, and Windows will not dismiss a popup raised by
        // a process that does not own the foreground — the same rule that has applied to
        // TrackPopupMenu since Win32. Without this anchor the menu opens and then stays open,
        // ignoring clicks elsewhere. It is off-screen, borderless and closes with the menu.
        var anchor = new Window
        {
            Width = 0,
            Height = 0,
            Left = -32000,
            Top = -32000,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
        };

        anchor.Show();
        HotkeyAI.Windows.ForegroundWindow.Force(new WindowInteropHelper(anchor).Handle);

        var menu = new ContextMenu
        {
            Placement = PlacementMode.MousePoint,
            PlacementTarget = anchor,
            StaysOpen = false,
            Style = Fluent.MenuStyle(),
        };

        foreach (var command in commands)
        {
            menu.Items.Add(Item(command, menu));
        }

        menu.Closed += (_, _) => anchor.Close();
        menu.IsOpen = true;
    }

    private static object Item(TrayCommand command, ContextMenu menu)
    {
        if (command.OnClick is null && command.Text == "-")
        {
            return new Separator { Style = Fluent.MenuSeparatorStyle() };
        }

        // A caption, not a command: the count at the top of the menu. Rendered as muted text
        // rather than a disabled menu item, so it does not look like something that failed.
        if (command.OnClick is null)
        {
            return new MenuItem
            {
                Header = command.Text,
                IsEnabled = false,
                Style = Fluent.MenuItemStyle(interactive: false),
            };
        }

        var item = new MenuItem
        {
            Header = command.Text,
            IsEnabled = command.Enabled,
            Style = Fluent.MenuItemStyle(),
            Icon = command.Checked ? Fluent.MenuGlyph(Fluent.Tick) : command.Glyph is { } glyph ? Fluent.MenuGlyph(glyph) : null,
        };

        item.Click += (_, _) =>
        {
            menu.IsOpen = false;
            command.OnClick();
        };

        return item;
    }
}
