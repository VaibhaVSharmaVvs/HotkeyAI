using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Thirdkey.Core.Matching;

namespace Thirdkey.Ui;

/// <summary>
/// The management window: what is installed, what is running, and how to add more.
/// </summary>
/// <remarks>
/// Opened from the tray, and hosted in the agent's process because it needs live registration
/// state that only the agent has. It is an ordinary resizable window rather than an overlay: this
/// is somewhere the user reads and decides, not something that interrupts them mid-keystroke.
/// </remarks>
public sealed class DashboardWindow : Window
{
    private readonly IDashboardHost host;
    private readonly StackPanel list = new();
    private readonly TextBox pasted = Field(minLines: 12);

    /// <summary>"Music deleted. Undo", until it is used, dismissed or replaced by the next one.</summary>
    /// <remarks>
    /// Apart from the status line, which any later message overwrites: undo must not disappear
    /// because someone flicked a switch.
    /// </remarks>
    private readonly StackPanel undo = new() { Margin = new Thickness(0, 8, 0, 0) };

    private readonly TextBlock status = new()
    {
        Foreground = Palette.Muted,
        FontSize = Fluent.Type.Caption,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(2, 8, 0, 0),
    };

    /// <summary>
    /// The authoring screen's own status line.
    /// </summary>
    /// <remarks>
    /// A second TextBlock rather than reusing the list's: one element cannot be in two places in
    /// the visual tree, and a message about a plan you are pasting belongs on the screen where
    /// you pasted it — not left behind on a list you are no longer looking at.
    /// </remarks>
    private readonly TextBlock pageStatus = new()
    {
        Foreground = Palette.Muted,
        FontSize = Fluent.Type.Caption,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 14, 0, 0),
    };

    private readonly TextBox search = new();

    private Grid listView = new();
    private FrameworkElement newView = new Grid();
    private readonly Grid root = new();

    /// <summary>The builder, while one is open. One per visit; thrown away on leaving.</summary>
    private BuilderView? builder;

    /// <summary>Row cards by file name, from the last refresh, for scrolling to a saved one.</summary>
    private readonly Dictionary<string, Border> rowCards = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Set once the user has confirmed discarding, so the second Close goes through.</summary>
    private bool closeConfirmed;

    /// <summary>
    /// Which rows are open, by file name.
    /// </summary>
    /// <remarks>
    /// Kept on the window rather than on the row, because every refresh rebuilds the list from
    /// scratch. Without this, approving an automation — or a run finishing — would snap every
    /// open row shut underneath whoever was reading it.
    /// </remarks>
    private readonly HashSet<string> expanded = new(StringComparer.OrdinalIgnoreCase);

    private DashboardWindow(IDashboardHost host)
    {
        this.host = host;

        Title = "Thirdkey";
        Icon = TrayIcon.WindowIcon();
        Width = 900;
        Height = 700;
        MinWidth = 640;
        MinHeight = 480;
        Fluent.Chrome(this);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var layout = new Grid { Margin = new Thickness(28, 20, 28, 16) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = Header();
        Grid.SetRow(header, 0);
        layout.Children.Add(header);

        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = list,
            Margin = new Thickness(0, 4, 0, 8),
        };

        // WPF's stock scrollbar is a light-theme control with arrow buttons at both ends, and it
        // is the one piece of chrome in this window that cannot be recoloured through properties.
        scroller.Resources.Add(typeof(ScrollBar), Fluent.SlimScrollBar());

        Grid.SetRow(scroller, 1);
        layout.Children.Add(scroller);

        // Its own row. Everything this window says back to you arrived here — and while it lived
        // inside a collapsed expander at the bottom of a full list, every one of those messages
        // was scrolled out of sight.
        var footer = new StackPanel();
        footer.Children.Add(undo);
        footer.Children.Add(status);
        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);

        // Two views in one window, not a panel unfolding from the bottom. Authoring a hotkey is a
        // task with its own several steps, and giving it the whole window says so — where an
        // expander made it look like a footnote on the list and left it fighting the list for
        // height. The list keeps its scroll position and its open rows underneath, because coming
        // back should return you to where you were rather than to the top.
        listView = layout;
        newView = Authoring();
        newView.Visibility = Visibility.Collapsed;

        root.Children.Add(listView);
        root.Children.Add(newView);

        Content = root;
        Loaded += (_, _) => Refresh();
        KeyDown += OnWindowKey;
        Closing += OnClosing;

        // Every hotkey comes back when the window stops being the one you are typing into, even
        // if focus never left the hotkey field.
        Deactivated += (_, _) => builder?.ReleaseCapture();

        Closed += (_, _) => builder?.Detach();
    }

    /// <summary>Show the dashboard, or bring the existing one forward.</summary>
    public static void Open(IDashboardHost host) => UiThread.Shared.Post(() => ShowWindow(host));

    /// <summary>Show the dashboard with one automation open for changing, after a failed run.</summary>
    public static void OpenToFix(IDashboardHost host, string fileName) =>
        UiThread.Shared.Post(() => ShowWindow(host).Fix(fileName));

    /// <summary>
    /// Bring the open dashboard up to date, if there is one. Safe from any thread.
    /// </summary>
    /// <remarks>
    /// For changes nobody made in this window: a hotkey ran, or a file came or went. The list used
    /// to keep saying "Hasn't run yet" until something else refreshed it.
    /// </remarks>
    public static void RefreshOpen() => UiThread.Shared.Post(() =>
    {
        foreach (var window in OpenWindows.ToList())
        {
            window.Refresh();
        }
    });

    private static DashboardWindow ShowWindow(IDashboardHost host)
    {
        // One window, not one per click on the tray menu. Two dashboards would show two views of
        // the same state and disagree the moment either was used.
        var existing = Application.Current?.Windows.OfType<DashboardWindow>().FirstOrDefault()
            ?? OpenWindows.FirstOrDefault();

        if (existing is not null)
        {
            existing.Refresh();
            existing.Activate();
            Thirdkey.Windows.ForegroundWindow.Force(
                new System.Windows.Interop.WindowInteropHelper(existing).Handle);
            return existing;
        }

        // Opened fresh, so take whatever light/dark and accent Windows has now.
        Palette.Sync();

        var window = new DashboardWindow(host);
        OpenWindows.Add(window);
        window.Closed += (_, _) => OpenWindows.Remove(window);
        window.Show();

        // Same foreground lock as everywhere else: the agent has usually lost its claim by now.
        Thirdkey.Windows.ForegroundWindow.Force(
            new System.Windows.Interop.WindowInteropHelper(window).Handle);
        window.Activate();
        return window;
    }

    /// <summary>
    /// Tracks the open dashboard.
    /// </summary>
    /// <remarks>
    /// The agent has no <c>Application</c> instance — the overlays never needed one — so
    /// <c>Application.Current.Windows</c> is null here and cannot be used to find it.
    /// </remarks>
    private static readonly List<DashboardWindow> OpenWindows = [];

    /// <summary>
    /// Re-read the system theme, unless a dashboard is open.
    /// </summary>
    /// <remarks>
    /// For the overlays and the tray menu. While the dashboard is open its dialogs must keep
    /// matching it, so a theme change waits until it is next opened.
    /// </remarks>
    internal static void SyncThemeIfIdle()
    {
        if (OpenWindows.Count == 0)
        {
            Palette.Sync();
        }
    }

    private void Refresh()
    {
        list.Children.Clear();
        rowCards.Clear();

        var entries = host.Load();
        var query = search.Text;

        var repeated = entries
            .GroupBy(e => e.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g)
            .Select(e => e.FileName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var shown = entries
            .Where(e => HotkeySearch.Matches(e.Name, e.Chord, query))
            .ToList();

        if (entries.Count == 0)
        {
            list.Children.Add(FirstRun());
        }
        else if (shown.Count == 0)
        {
            // Said differently from "none exist", because the two look identical on screen and
            // mean completely different things.
            list.Children.Add(Empty($"Nothing matches “{query.Trim()}”."));
        }

        foreach (var entry in shown)
        {
            var row = Row(entry, repeated.Contains(entry.FileName));
            rowCards[entry.FileName] = row;
            list.Children.Add(row);
        }
    }

    private static TextBlock Empty(string message) => new()
    {
        Text = message,
        Foreground = Palette.Muted,
        FontSize = Fluent.Type.Body,
        Margin = new Thickness(4, 24, 4, 24),
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    /// <summary>The empty list: what this is for, and the one button that starts it.</summary>
    private StackPanel FirstRun()
    {
        var panel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 64, 0, 0),
            MaxWidth = 420,
        };

        var icon = Fluent.Glyph(Fluent.Keyboard, 40, Palette.Muted);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Children.Add(icon);

        var title = Fluent.Heading("No automations yet");
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.Margin = new Thickness(0, 16, 0, 0);
        panel.Children.Add(title);

        var text = Fluent.Caption("Pick a key combination and the steps it should run, such as opening an app "
            + "or playing music. You can test it before you rely on it.");
        text.TextAlignment = TextAlignment.Center;
        text.Margin = new Thickness(0, 8, 0, 20);
        panel.Children.Add(text);

        var start = Fluent.Primary("New automation", Fluent.Add, ShowBuilderNew, showGlyph: true);
        start.HorizontalAlignment = HorizontalAlignment.Center;
        start.Margin = new Thickness(0);
        panel.Children.Add(start);

        var example = Fluent.LinkButton("Start from an example…", ShowExamples);
        example.HorizontalAlignment = HorizontalAlignment.Center;
        example.Margin = new Thickness(0, 12, 0, 0);
        panel.Children.Add(example);

        return panel;
    }

    private Grid Header()
    {
        // One line, the way a Windows 11 app's page header reads: the title, the fastest way to
        // reach one item, the one thing you came to do, and everything else behind "More options".
        // Folder, log, reload, start at login and settings are things you do rarely or once, and a
        // toolbar of them is what made this window look like a developer's tool.
        var top = new Grid { Margin = new Thickness(0, 0, 0, 20) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = Fluent.Title("Automations");
        Grid.SetColumn(title, 0);
        top.Children.Add(title);

        var field = Fluent.SearchBox(search, "Search by name or hotkey");
        field.Margin = new Thickness(24, 0, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(search, "Search automations");

        // A fixed width, not a maximum. Left to size itself the field snapped wider the moment
        // you typed, which looks like the window flinching.
        field.Width = 260;
        field.VerticalAlignment = VerticalAlignment.Center;

        // Filters as you type. A search that waits for Enter is a search people stop using.
        search.TextChanged += (_, _) => Refresh();

        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape && search.Text.Length > 0)
            {
                search.Clear();
                e.Handled = true;
            }
        };

        Grid.SetColumn(field, 2);
        top.Children.Add(field);

        // The primary action of this window, so it is the one accent button on the screen.
        var add = Fluent.Primary("New automation", Fluent.Add, ShowBuilderNew, showGlyph: true);
        add.ToolTip = "Build a new automation (Ctrl+N)";
        add.Margin = new Thickness(12, 0, 0, 0);
        add.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(add, 3);
        top.Children.Add(add);

        // "More options" (the ellipsis), Windows 11's overflow menu, rather than a hamburger,
        // which in Windows 11 opens a navigation pane — and this window has no pages to navigate.
        Button? more = null;
        more = Fluent.GlyphButton(Fluent.More, "More options", () => OpenMenu(more!));
        more.Margin = new Thickness(4, 0, 0, 0);
        more.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(more, 4);
        top.Children.Add(more);

        return top;
    }

    /// <summary>
    /// The More options menu: the app-level things that used to be a toolbar.
    /// </summary>
    /// <remarks>
    /// Built on each open. Start at login is in Settings, and in the tray menu.
    /// </remarks>
    private void OpenMenu(Button anchor)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Custom,
            StaysOpen = false,
            Style = Fluent.MenuStyle(),
        };

        // Right-aligned under the button, the way an overflow menu opens at the edge of a window.
        // The 12 and 4 are the flyout's own margin, left for its shadow.
        menu.CustomPopupPlacementCallback = (popup, target, _) =>
        [
            new CustomPopupPlacement(
                new Point(target.Width - popup.Width + 12, target.Height), PopupPrimaryAxis.Horizontal),
        ];

        System.Windows.Automation.AutomationProperties.SetName(menu, "More options");

        MenuItem Item(string text, string glyph, Action onClick)
        {
            var item = new MenuItem
            {
                Header = text,
                Icon = Fluent.MenuGlyph(glyph),
                Style = Fluent.MenuItemStyle(checkColumn: true),
            };

            item.Click += (_, _) => onClick();
            return item;
        }

        menu.Items.Add(Item("Reload automations", Fluent.Refresh, () =>
        {
            host.Reload();
            Refresh();
            Say("Reloaded. Every hotkey was set up again.");
        }));

        menu.Items.Add(Item("Open automations folder", Fluent.Folder, host.OpenAutomationsFolder));
        menu.Items.Add(Item("Open today's log", Fluent.Document, host.OpenLog));
        menu.Items.Add(new Separator { Style = Fluent.MenuSeparatorStyle() });

        menu.Items.Add(Item("Settings", Fluent.Setting, () => SettingsDialog.Show(this, host)));
        menu.Items.Add(Item("Help (F1)", Fluent.Help, () => HelpDialog.Show(this, host)));

        menu.IsOpen = true;
    }

    /// <summary>
    /// One automation, as a Windows 11 settings card: what it is and how it is doing on the left,
    /// its keys and its switch on the right, and everything else behind the chevron.
    /// </summary>
    /// <remarks>
    /// Collapsed, a row answers only the questions worth asking about every automation at once —
    /// what is it, what fires it, is it on, does it need me. Everything else is one click away.
    /// </remarks>
    private Border Row(DashboardEntry entry, bool sharesName)
    {
        var open = expanded.Contains(entry.FileName);

        var body = new StackPanel();
        var card = Fluent.Card(body);
        card.Margin = new Thickness(0, 0, 0, 4);

        var head = new Grid { Margin = new Thickness(16, 12, 14, 12), MinHeight = 44 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = Fluent.Glyph(Fluent.Keyboard, 20, Palette.Text);
        icon.Margin = new Thickness(0, 0, 16, 0);
        Grid.SetColumn(icon, 0);
        head.Children.Add(icon);

        var (status, why) = StatusOf(entry);

        var naming = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        naming.Children.Add(new TextBlock
        {
            Text = entry.Name,
            Foreground = Palette.Text,
            FontSize = Fluent.Type.Body,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        if (entry.Summary.Length > 0)
        {
            naming.Children.Add(new TextBlock
            {
                Text = entry.Summary,
                ToolTip = entry.Summary,
                Foreground = Palette.Muted,
                FontSize = Fluent.Type.Caption,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0),
            });
        }

        status.Margin = new Thickness(0, 2, 0, 0);
        naming.Children.Add(status);

        if (sharesName)
        {
            var twin = Fluent.Status(Fluent.StatusWarn, "Another automation has the same name", Palette.Warning);
            twin.Margin = new Thickness(0, 2, 0, 0);
            naming.Children.Add(twin);
        }

        Grid.SetColumn(naming, 1);
        head.Children.Add(naming);

        var keys = Keycap(entry);
        Grid.SetColumn(keys, 2);
        head.Children.Add(keys);

        var control = SwitchOrReview(entry);
        control.Margin = new Thickness(24, 0, 4, 0);
        Grid.SetColumn(control, 3);
        head.Children.Add(control);

        var chevron = Fluent.Glyph(Fluent.ChevronDown, 12, Palette.Text);
        chevron.Margin = new Thickness(16, 0, 2, 0);
        chevron.RenderTransformOrigin = new Point(0.5, 0.5);
        chevron.RenderTransform = new RotateTransform(open ? 180 : 0);
        Grid.SetColumn(chevron, 4);
        head.Children.Add(chevron);

        var header = new Border
        {
            Background = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = head,
        };

        // Animated rather than assigned, so the card warms under the pointer instead of flicking.
        header.MouseEnter += (_, _) => Tint(card, Palette.RaisedHover);
        header.MouseLeave += (_, _) => Tint(card, Palette.Raised);

        System.Windows.Automation.AutomationProperties.SetName(
            header,
            $"{entry.Name}, {entry.Chord}. {why}.{(sharesName ? " Another automation has the same name." : "")}"
            + (entry.Summary.Length > 0 ? $" {entry.Summary}." : ""));

        body.Children.Add(header);

        // Built whether or not it is open, and revealed by height, so opening can animate.
        var details = Details(entry);
        details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        details.Opacity = open ? 1 : 0;
        body.Children.Add(details);

        // The whole strip opens the row. The switch and the keys are buttons, and buttons mark
        // their own clicks handled, so they still do their own jobs rather than expanding it.
        var isOpen = open;

        header.MouseLeftButtonUp += (_, _) =>
        {
            isOpen = !isOpen;

            if (isOpen)
            {
                expanded.Add(entry.FileName);
            }
            else
            {
                expanded.Remove(entry.FileName);
            }

            Fluent.Motion.Reveal(details, isOpen);
            Fluent.Motion.RotateTo(chevron, isOpen ? 180 : 0, Fluent.Motion.Snap);
        };

        return card;
    }

    /// <summary>
    /// The row's switch, or Review while it is waiting for that. Never both: a switch saying On
    /// beside an automation that can't run is two answers to one question.
    /// </summary>
    private FrameworkElement SwitchOrReview(DashboardEntry entry)
    {
        if (entry.NeedsApproval)
        {
            var review = Fluent.Primary("Review", Fluent.Read, () => Review(entry));
            review.ToolTip = "See what it does, then approve it";
            review.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(review, $"Review {entry.Name}");
            return review;
        }

        var toggle = Fluent.Switch(
            entry.IsEnabled,
            on => Toggle(entry, on),
            entry.IsEnabled
                ? "On: pressing the hotkey runs it"
                : "Off: the hotkey does nothing");

        System.Windows.Automation.AutomationProperties.SetName(toggle, $"{entry.Name} on or off");
        return Fluent.LabelledSwitch(toggle);
    }

    /// <summary>
    /// The row's second line, and the same fact in words for a screen reader.
    /// </summary>
    /// <remarks>
    /// Colour only when the line is news. An automation that is fine says when it last ran in
    /// plain secondary text; one that cannot run gets a caution glyph and the reason. "On, but not
    /// running" is the state this product is most prone to hiding — the switch says on and the
    /// key does nothing — so it is the one that earns the colour.
    /// </remarks>
    private static (StackPanel Line, string Why) StatusOf(DashboardEntry entry)
    {
        if (entry.NeedsApproval)
        {
            return (Fluent.Status(Fluent.StatusWarn, entry.State, Palette.Warning), entry.State);
        }

        if (entry.IsEnabled && !entry.IsLive)
        {
            return (Fluent.Status(Fluent.StatusWarn, entry.State, Palette.Warning),
                $"On, but not running: {entry.State}");
        }

        var said = entry.LastRun is { Length: > 0 } run
            ? char.ToUpperInvariant(run[0]) + run[1..]
            : entry.Health == HealthState.Works ? "Tested" : "Hasn't run yet";

        // The user's word, not the engine's: they have not yet said this version does what they want.
        if (entry.Health == HealthState.Untested)
        {
            said += " · Not tested";
        }

        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new TextBlock
        {
            Text = said,
            FontSize = Fluent.Type.Caption,
            Foreground = Palette.Muted,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        return (line, (entry.IsEnabled ? "On" : "Off") + (entry.Health == HealthState.Untested ? ", not tested" : ""));
    }

    /// <summary>Ease a surface to a new colour rather than swapping it.</summary>
    private static void Tint(Border surface, SolidColorBrush to)
    {
        // A fresh brush per animation: the palette's brushes are frozen, and animating a frozen
        // brush throws.
        if (surface.Background is not SolidColorBrush { IsFrozen: false } live)
        {
            live = new SolidColorBrush(
                (surface.Background as SolidColorBrush)?.Color ?? Palette.Raised.Color);

            surface.Background = live;
        }

        live.BeginAnimation(
            SolidColorBrush.ColorProperty,
            new System.Windows.Media.Animation.ColorAnimation(to.Color, Fluent.Motion.Quick)
            {
                EasingFunction = Fluent.Motion.Ease,
            });
    }

    /// <summary>
    /// The combination, drawn as key chips — and the button that changes it.
    /// </summary>
    /// <remarks>
    /// The keys are the control that changes them: putting rebinding behind a separate button
    /// would leave the most obvious thing on the row inert.
    /// </remarks>
    private Button Keycap(DashboardEntry entry)
    {
        var cap = new Button
        {
            Content = Fluent.KeyChips(entry.Chord),
            Padding = new Thickness(4),
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Change this hotkey",
            Template = Fluent.SubtleTemplate(),
            FocusVisualStyle = Fluent.FocusRing(),
        };

        System.Windows.Automation.AutomationProperties.SetName(cap, $"Hotkey {entry.Chord}. Change it");

        cap.Click += (_, e) =>
        {
            // Handled, so pressing the keys rebinds instead of also opening the row.
            e.Handled = true;

            if (HotkeyCaptureWindow.Show(this, host, entry.FileName, entry.Name, entry.Chord))
            {
                Refresh();
                Say($"{entry.Name} now runs on its new hotkey.");
            }
        };

        return cap;
    }

    /// <summary>Everything about one automation that is not worth showing for all of them.</summary>
    private StackPanel Details(DashboardEntry entry)
    {
        var panel = new StackPanel();
        panel.Children.Add(new Border { Height = 1, Background = Palette.Edge });

        var split = new Grid { Margin = new Thickness(52, 14, 16, 14) };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

        // The last run is on the row's second line already, unless that line is busy saying why
        // it cannot run — then it goes here, so it is never lost.
        if (entry.NeedsApproval || (entry.IsEnabled && !entry.IsLive))
        {
            left.Children.Add(new TextBlock
            {
                Text = entry.LastRun is { Length: > 0 } run
                    ? char.ToUpperInvariant(run[0]) + run[1..]
                    : "Hasn't run yet",
                Foreground = Palette.Muted,
                FontSize = Fluent.Type.Caption,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        if (entry.LastProblem is { Length: > 0 } problem)
        {
            left.Children.Add(new TextBlock
            {
                Text = problem,
                Foreground = Palette.Text,
                FontSize = Fluent.Type.Caption,
                Margin = new Thickness(0, left.Children.Count > 0 ? 4 : 0, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        // What the user said was wrong, in versions where Repair asked.
        if (entry.HealthNote is { Length: > 0 } note)
        {
            left.Children.Add(new TextBlock
            {
                Text = $"You reported: {note}",
                Foreground = Palette.Muted,
                FontSize = Fluent.Type.Caption,
                Margin = new Thickness(0, left.Children.Count > 0 ? 4 : 0, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        Grid.SetColumn(left, 0);
        split.Children.Add(left);

        var actions = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12, 0, 0, 0),
        };

        // Edit only for approved automations, because saving from the builder approves what it
        // saves. An unread file goes through Review, on the row, first.
        if (!entry.NeedsApproval)
        {
            actions.Children.Add(Fluent.IconButton(
                Fluent.Edit, "Edit", () => ShowBuilderEdit(entry), null,
                "Change its name, hotkey or steps"));
            actions.Children.Add(Fluent.IconButton(
                Fluent.Copy, "Duplicate", () => Duplicate(entry), null,
                "Make a new automation with the same steps"));
        }

        // Absent rather than disabled when it cannot run: the reason is always something the row
        // already says, usually beside the Review button.
        if (entry.CanTestRun)
        {
            actions.Children.Add(Fluent.IconButton(
                Fluent.Play, "Test run", () => TestRun(entry), null,
                "Run it now and watch each step"));
        }

        actions.Children.Add(Fluent.IconButton(
            Fluent.Repair, "Repair", () => Repair(entry), null,
            "See what went wrong in the last run, and go to the step"));

        var history = Fluent.IconButton(
            Fluent.History, "History", () => History(entry), null,
            "Earlier versions, and what changed in each");
        actions.Children.Add(history);

        // Last, so it is not where a hand already going for Edit lands. No question first: Undo
        // puts everything back, and a prompt on every delete is one people stop reading.
        var delete = Fluent.IconButton(
            Fluent.Delete, "Delete", () => Delete(entry), Palette.Danger,
            "Delete it and free its hotkey. You can undo this");
        delete.Margin = new Thickness(0);
        actions.Children.Add(delete);

        Grid.SetColumn(actions, 1);
        split.Children.Add(actions);

        panel.Children.Add(split);
        return panel;
    }

    private void Delete(DashboardEntry entry)
    {
        var result = host.Delete(entry.FileName);
        expanded.Remove(entry.FileName);
        Refresh();

        if (result.Problem is { } problem)
        {
            Say(problem);
            return;
        }

        Say("");
        OfferUndo(entry, result.Undo!);
    }

    private void OfferUndo(DashboardEntry entry, Func<string?> putBack)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var text = Fluent.BannerLine(entry.IsLive
            ? $"{entry.Name} deleted. {entry.Chord} no longer runs it."
            : $"{entry.Name} deleted.");
        text.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(text);

        var back = Fluent.TextButton("Undo", () =>
        {
            undo.Children.Clear();
            var problem = putBack();
            Refresh();
            Say(problem ?? $"{entry.Name} is back.");

            if (rowCards.TryGetValue(entry.FileName, out var card))
            {
                card.BringIntoView();
            }
        });
        back.Margin = new Thickness(12, 0, 4, 0);
        System.Windows.Automation.AutomationProperties.SetName(back, $"Undo deleting {entry.Name}");
        Grid.SetColumn(back, 1);
        row.Children.Add(back);

        var dismiss = Fluent.GlyphButton(Fluent.Cross, "Dismiss", undo.Children.Clear);
        Grid.SetColumn(dismiss, 2);
        row.Children.Add(dismiss);

        var bar = Fluent.Card(row);
        bar.Padding = new Thickness(16, 8, 8, 8);
        undo.Children.Clear();
        undo.Children.Add(bar);

        // The button that was pressed went with its row, so focus goes to what undoes it.
        Dispatcher.BeginInvoke(
            new Action(() => back.Focus()), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void Toggle(DashboardEntry entry, bool enabled)
    {
        host.SetEnabled(entry.FileName, enabled);
        Refresh();
        Say($"{entry.Name} is {(enabled ? "on" : "off")}.");
    }

    /// <summary>
    /// Show the plan, then offer to approve it.
    /// </summary>
    /// <remarks>
    /// The rendered plan is always shown first, and the button says what it means. Approval is
    /// the control that stops a dropped file running on a keypress; a yes/no on a file name would
    /// make it a formality.
    /// </remarks>
    private void Review(DashboardEntry entry)
    {
        var window = Fluent.Dialog(this, $"Review {entry.Name}", 760, 720);

        var layout = new Grid { Margin = new Thickness(24) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        top.Children.Add(Fluent.Heading(entry.Name));
        var lead = Fluent.Caption(
            $"{entry.Chord} runs this once you approve it. Read it first: approving is what stops "
            + "a file someone dropped into the folder from running when you press a key.");
        lead.Margin = new Thickness(0, 8, 0, 0);
        top.Children.Add(lead);

        if (entry.HotkeyWarning is { } takes)
        {
            var warning = Fluent.Caption(takes);
            warning.Foreground = Palette.Warning;
            warning.Margin = new Thickness(0, 8, 0, 0);
            top.Children.Add(warning);
        }

        if (entry.Steps.Count > 0)
        {
            var steps = Fluent.Section("What it does");
            steps.Margin = new Thickness(0, 16, 0, 0);
            top.Children.Add(steps);
            top.Children.Add(Fluent.StepList(entry.Steps, maxHeight: 180));
        }

        var exact = Fluent.Section("Every detail");
        top.Children.Add(exact);

        Grid.SetRow(top, 0);
        layout.Children.Add(top);

        var body = Fluent.CodeCard(entry.Preview);
        Grid.SetRow(body, 1);
        layout.Children.Add(body);

        var buttons = Fluent.Buttons(
            Fluent.TextButton("Close", window.Close),
            Fluent.Primary("I have read this. Approve", Fluent.Tick, () =>
            {
                host.Approve(entry.FileName);
                window.Close();
                Refresh();
                Say(entry.IsEnabled
                    ? $"{entry.Name} approved and on. Press {entry.Chord} to run it."
                    : $"{entry.Name} approved. It's off until you switch it on.");
            }));

        Grid.SetRow(buttons, 2);
        layout.Children.Add(buttons);

        window.Content = layout;
        window.ShowDialog();
    }

    /// <summary>
    /// Run an automation in front of the user, and record what they make of it.
    /// </summary>
    /// <remarks>
    /// Refused up front when it cannot run, rather than opening a window that immediately reports
    /// a refusal. The commonest reason is that the plan has not been approved yet, and the useful
    /// response to that is the Review button two inches away — not a dialog.
    /// </remarks>
    private void TestRun(DashboardEntry entry)
    {
        if (host.WhyNotTestable(entry.FileName) is { } refusal)
        {
            Say($"{entry.Name}: {refusal}");
            return;
        }

        TestRunWindow.Show(this, host, entry);

        // The run itself changes the row, because "last run" is on it.
        Refresh();
    }

    /// <summary>
    /// Past versions of a plan, with a diff against what is on disk now.
    /// </summary>
    /// <remarks>
    /// Restoring is the undo for an AI-authored change, which is the only reason it is safe to
    /// accept one. The diff is shown first because a version list on its own tells you when
    /// something changed and never what.
    /// </remarks>
    private void History(DashboardEntry entry)
    {
        var history = host.History(entry.FileName);

        if (history.Count == 0)
        {
            Say($"No history for {entry.Name} yet. Versions are kept from its first change.");
            return;
        }

        var window = Fluent.Dialog(this, $"History of {entry.Name}", 640, 560);
        var list = new StackPanel();

        foreach (var version in history)
        {
            var caption = new Grid();
            caption.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            caption.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            caption.Children.Add(Fluent.Glyph(
                version.IsCurrent ? Fluent.Tick : Fluent.History, 16,
                version.IsCurrent ? Palette.AccentText : Palette.Muted));

            var changes = version switch
            {
                { IsFirst: true } => ["The first version kept"],
                { Changes: null } => ["What changed can't be described"],
                { Changes.Count: 0 } => ["Saved again without changes"],
                _ => version.Changes,
            };

            var words = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            words.Children.Add(new TextBlock
            {
                Text = version.IsCurrent ? $"{version.Summary}, current version" : version.Summary,
                FontSize = Fluent.Type.Caption,
                Foreground = Palette.Muted,
            });

            // The rest are in the window the row opens.
            const int shown = 4;

            foreach (var change in changes.Count > shown
                ? changes.Take(shown - 1).Append($"and {changes.Count - shown + 1} more changes")
                : changes)
            {
                words.Children.Add(new TextBlock
                {
                    Text = change,
                    FontSize = Fluent.Type.Body,
                    Foreground = Palette.Text,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0),
                });
            }

            Grid.SetColumn(words, 1);
            caption.Children.Add(words);

            var said = $"{version.Summary}{(version.IsCurrent ? ", current version" : "")}. {string.Join(". ", changes)}";

            var row = new Button
            {
                Content = caption,
                Foreground = version.IsCurrent ? Palette.Muted : Palette.Text,
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 4),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Cursor = System.Windows.Input.Cursors.Hand,
                IsEnabled = !version.IsCurrent,
                Template = Fluent.ListButtonTemplate(),
                FocusVisualStyle = Fluent.FocusRing(),
            };

            System.Windows.Automation.AutomationProperties.SetName(row, said);

            var id = version.Id;

            row.Click += (_, _) =>
            {
                var older = host.ReadVersion(entry.FileName, id);
                var current = host.ReadCurrent(entry.FileName);

                if (older is null || current is null)
                {
                    Say("That version is no longer stored.");
                    return;
                }

                // Old on the left, current on the right: the diff reads as "what restoring would
                // undo", which is the question being asked.
                if (DiffWindow.Show(
                        window,
                        $"Restore {entry.Name}",
                        current,
                        older,
                        host.DescribeChanges(current, older),
                        "Restore this version",
                        () => host.RestoreVersion(entry.FileName, id)))
                {
                    window.Close();
                    Refresh();
                    Say($"{entry.Name} restored. It's waiting for review before it can run again.");
                }
            };

            list.Children.Add(row);
        }

        var layout = new Grid { Margin = new Thickness(24) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        top.Children.Add(Fluent.Heading("Version history"));
        var pick = Fluent.Caption("What changed in each version. Pick one to see what restoring it would change.");
        pick.Margin = new Thickness(0, 8, 0, 0);
        top.Children.Add(pick);

        Grid.SetRow(top, 0);
        layout.Children.Add(top);

        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = list,
        };

        scroller.Resources.Add(typeof(ScrollBar), Fluent.SlimScrollBar());
        Grid.SetRow(scroller, 1);
        layout.Children.Add(scroller);

        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var close = Fluent.Buttons(Fluent.TextButton("Close", window.Close));
        Grid.SetRow(close, 2);
        layout.Children.Add(close);

        window.Content = layout;
        window.ShowDialog();
    }

    /// <summary>Say what went wrong last time, and go where the person chooses from there.</summary>
    private void Repair(DashboardEntry entry)
    {
        switch (RepairDialog.Show(this, entry, host.LastRun(entry.FileName)))
        {
            case { TestRun: true }:
                TestRun(entry);
                break;

            case { Step: { } step } choice:
                ShowBuilderEdit(entry);

                // Null if it could not be opened, which the status line then says.
                if (choice.Failed)
                {
                    builder?.GoToFailedStep(step);
                }
                else
                {
                    builder?.GoToStep(step);
                }

                break;
        }
    }

    private Grid Authoring()
    {
        var page = new Grid { Margin = new Thickness(28, 20, 28, 16) };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // A back arrow and a title, the way a settings sub-page announces itself. Without the
        // arrow this is a screen with no visible way out, which is the fastest way to make a
        // window feel broken.
        var top = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 18),
        };

        var back = Fluent.GlyphButton(Fluent.Back, "Back", BackFromAuthoring, Palette.Text);
        back.Margin = new Thickness(-8, 0, 8, 0);
        back.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(back);

        top.Children.Add(Fluent.Title("Paste a plan"));

        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        top.Margin = new Thickness(0, 0, 0, 8);
        heading.Children.Add(top);
        heading.Children.Add(Fluent.Caption(
            "For advanced users. A plan is an automation written as JSON, by hand or with a tool of "
            + "your own. It can't run until you review it in the list."));

        Grid.SetRow(heading, 0);
        page.Children.Add(heading);

        var form = new StackPanel();

        System.Windows.Automation.AutomationProperties.SetName(pasted, "Plan, as JSON");
        pasted.Margin = new Thickness(0, 14, 0, 0);
        form.Children.Add(pasted);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 14, 0, 0),
        };

        actions.Children.Add(Fluent.IconButton(Fluent.Tick, "Check", CheckPasted, null,
            "See if anything is wrong with it, without saving"));
        actions.Children.Add(Fluent.IconButton(Fluent.Read, "Preview", PreviewPasted, null,
            "See what it does, without saving"));
        actions.Children.Add(Fluent.Primary("Save", Fluent.Add, SavePasted));
        form.Children.Add(actions);

        // The status line belongs to whichever screen you are on, so this page carries its own
        // copy of the same TextBlock reference rather than leaving messages behind on the list.
        form.Children.Add(pageStatus);

        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = form,
        };

        scroller.Resources.Add(typeof(ScrollBar), Fluent.SlimScrollBar());
        Grid.SetRow(scroller, 1);
        page.Children.Add(scroller);

        return page;
    }

    // ------------------------------------------------------------------ builder navigation

    /// <summary>
    /// Open one automation where it can be changed, saying what went wrong.
    /// </summary>
    /// <remarks>
    /// Reached from a message in the corner, so this window may be in the middle of anything: a
    /// dialog keeps its place, and an unsaved draft is only left if the user says so.
    /// </remarks>
    private void Fix(string fileName)
    {
        if (OwnedWindows.Count > 0)
        {
            OwnedWindows[0].Activate();
            return;
        }

        if (string.Equals(builder?.FileName, fileName, StringComparison.OrdinalIgnoreCase)
            && builder is { Visibility: Visibility.Visible } open)
        {
            Explain(open);
            return;
        }

        if (builder is { } other)
        {
            other.RequestLeave(OpenIt);
            return;
        }

        OpenIt();

        void OpenIt()
        {
            builder?.Detach();

            if (builder is { } left)
            {
                left.Visibility = Visibility.Collapsed;
                builder = null;
            }

            newView.Visibility = Visibility.Collapsed;
            expanded.Add(fileName);

            // The list may be mid-fade from an earlier slide, or hidden by one.
            listView.BeginAnimation(OpacityProperty, null);
            listView.Opacity = 1;
            listView.Visibility = Visibility.Visible;
            Refresh();

            if (rowCards.TryGetValue(fileName, out var card))
            {
                card.BringIntoView();
            }

            var entry = host.Load().FirstOrDefault(e =>
                string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase));

            if (entry is null)
            {
                Say($"{fileName} is no longer in the automations folder.");
                return;
            }

            // Says why on the status line when it cannot be opened, over the list.
            ShowBuilderEdit(entry);

            if (builder is { } opened)
            {
                Explain(opened);
            }
        }

        void Explain(BuilderView view)
        {
            if (host.LastRun(fileName) is not { Problem: { Length: > 0 } problem } run)
            {
                return;
            }

            view.ShowNotice($"The last run didn't finish. {problem}");

            if (run is { StepsChanged: false, FailedStep: { } step })
            {
                view.GoToFailedStep(step);
            }
        }
    }

    /// <summary>Open the builder on a new automation.</summary>
    private void ShowBuilderNew() => OpenBuilder(null, null, 0, isEnabled: true);

    /// <summary>Choose an example and open the builder on it, as a new automation.</summary>
    private void ShowExamples()
    {
        IReadOnlyList<BuilderExample> examples;

        try
        {
            examples = host.Examples();
        }
#pragma warning disable CA1031 // Reported on the status line; the list stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Say($"The examples couldn't be shown: {ex.Message}");
            return;
        }

        if (ExamplesDialog.Show(this, examples) is { } example)
        {
            OpenBuilder(null, example.Draft, 0, isEnabled: true);
        }
    }

    /// <summary>Open the builder on an existing, approved automation.</summary>
    private void ShowBuilderEdit(DashboardEntry entry)
    {
        if (LoadForBuilder(entry) is { Draft: { } draft } loaded)
        {
            OpenBuilder(entry.FileName, draft, loaded.AdvancedSteps, entry.IsEnabled);
        }
    }

    /// <summary>Open the builder on a new automation with the same steps, for a hotkey still to be chosen.</summary>
    private void Duplicate(DashboardEntry entry)
    {
        if (LoadForBuilder(entry) is not { Draft: { } draft } loaded)
        {
            return;
        }

        // The builder allows 80 characters.
        const string ending = " (copy)";
        var name = draft.Name.Length > 80 - ending.Length ? draft.Name[..(80 - ending.Length)] : draft.Name;

        OpenBuilder(
            null,
            draft with { Name = name + ending, Hotkey = [], Revision = null },
            loaded.AdvancedSteps,
            isEnabled: true);
    }

    /// <summary>An existing automation as the builder needs it, or null once the reason has been said.</summary>
    private DraftLoadResult? LoadForBuilder(DashboardEntry entry)
    {
        DraftLoadResult loaded;

        try
        {
            loaded = host.LoadDraft(entry.FileName);
        }
#pragma warning disable CA1031 // Reported on the status line; the list stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Say($"{entry.Name} couldn't be opened: {ex.Message}");
            return null;
        }

        if (loaded.Draft is null)
        {
            Say($"{entry.Name}: {loaded.Problem ?? "couldn't be opened in the builder."}");
            return null;
        }

        return loaded;
    }

    private void OpenBuilder(string? fileName, BuilderDraft? draft, int advancedSteps, bool isEnabled)
    {
        BuilderContext context;

        try
        {
            context = new BuilderContext(
                host.BuilderActions(),
                host.BuilderApps(),
                host.AllowedRoots(),
                host.FindAppsAsync,
                host.AddBrowsedApp,
                host.FolderToAllow,
                host.AllowFolder);
        }
#pragma warning disable CA1031 // Reported on the status line; the list stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Say($"The builder couldn't open: {ex.Message}");
            return;
        }

        // A builder left over from an earlier visit is still in the tree, collapsed; drop it.
        foreach (var old in root.Children.OfType<BuilderView>().ToList())
        {
            old.Detach();
            root.Children.Remove(old);
        }

        builder = new BuilderView(
            this,
            host,
            context,
            new BuilderExits(LeaveBuilder, OnBuilderSaved, ShowAuthoring, ShowExamples),
            fileName,
            draft,
            advancedSteps,
            isEnabled);

        builder.Visibility = Visibility.Collapsed;
        root.Children.Add(builder);
        Slide(from: listView, to: builder, forward: true);
        builder.FocusStart();
    }

    /// <summary>Back from the builder to the list, once leaving is confirmed.</summary>
    private void LeaveBuilder()
    {
        if (builder is not { } leaving)
        {
            return;
        }

        builder = null;
        leaving.Detach();
        Slide(from: leaving, to: listView, forward: false);
        Refresh();
    }

    /// <summary>The builder saved: back to the list, showing which one and what it does now.</summary>
    private void OnBuilderSaved(string fileName, string name, IReadOnlyList<Thirdkey.Core.Dsl.KeyName> hotkey)
    {
        var wasNew = builder?.FileName is null;

        if (builder is { } leaving)
        {
            builder = null;
            Slide(from: leaving, to: listView, forward: false);
        }

        Refresh();

        var entry = host.Load().FirstOrDefault(e =>
            string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase));

        var keys = hotkey.Count > 0
            ? Thirdkey.Core.PlanRenderer.DescribeTrigger(new Thirdkey.Core.Dsl.Trigger { Keys = hotkey })
            : "its hotkey";

        // Said from what the list now reports, not from what Save was expected to do.
        Say(entry switch
        {
            { IsEnabled: true } when wasNew => $"{name} saved and turned on. Press {keys} to run it.",
            { IsEnabled: true } => $"{name} saved. Press {keys} to run the new version.",
            { IsEnabled: false } => $"{name} saved. It's switched off, so {keys} does nothing until you switch it on.",
            _ => $"{name} saved.",
        });

        if (rowCards.TryGetValue(fileName, out var card))
        {
            card.BringIntoView();
            Tint(card, Palette.RaisedHover);

            var back = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(450),
            };

            back.Tick += (_, _) =>
            {
                back.Stop();
                Tint(card, Palette.Raised);
            };

            back.Start();
        }
    }

    /// <summary>Slide to "Paste a plan". Back returns to the builder with its draft intact.</summary>
    private void ShowAuthoring()
    {
        FrameworkElement from = builder is { Visibility: Visibility.Visible } open ? open : listView;
        Slide(from: from, to: newView, forward: true);

        Dispatcher.BeginInvoke(
            new Action(() => pasted.Focus()),
            System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Back from "Paste a plan": to the builder if one is open, else the list.</summary>
    private void BackFromAuthoring()
    {
        if (builder is { } open)
        {
            Slide(from: newView, to: open, forward: false);
            return;
        }

        Slide(from: newView, to: listView, forward: false);
        Refresh();
    }

    /// <summary>Slide back to the list after saving a pasted plan. The builder is done with too.</summary>
    private void ShowList()
    {
        Slide(from: newView, to: listView, forward: false);

        if (builder is { } done)
        {
            builder = null;
            done.Detach();
            done.Visibility = Visibility.Collapsed;
        }

        Refresh();
    }

    private void OnWindowKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.F1)
        {
            e.Handled = true;
            HelpDialog.Show(this, host);
            return;
        }

        if (e.Key == System.Windows.Input.Key.Escape && newView.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            BackFromAuthoring();
            return;
        }

        if (e.Key == System.Windows.Input.Key.N
            && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control
            && builder is null
            && listView.Visibility == Visibility.Visible
            && newView.Visibility != Visibility.Visible)
        {
            e.Handled = true;
            ShowBuilderNew();
        }
    }

    /// <summary>Closing with unsaved builder changes asks first, like Back does.</summary>
    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // A run is going, or a save. Its own window has the Stop button.
        if (builder is { IsBusy: true })
        {
            e.Cancel = true;
            return;
        }

        if (closeConfirmed || builder is not { IsDirty: true } open)
        {
            builder?.ReleaseCapture();
            return;
        }

        e.Cancel = true;

        // Asked after Closing returns: a modal dialog inside the Closing handler re-enters it.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (open.ConfirmDiscard())
            {
                closeConfirmed = true;
                Close();
            }
        }));
    }

    /// <summary>
    /// Cross-slide two views.
    /// </summary>
    /// <remarks>
    /// Transform and opacity only, so this is composited rather than laid out per frame. The
    /// distance is small — 24 pixels — because the movement is there to say which direction you
    /// went, not to be watched: a full-width slide on a 900px window is a third of a second of
    /// nothing happening.
    /// </remarks>
    private static void Slide(FrameworkElement from, FrameworkElement to, bool forward)
    {
        const double distance = 24;

        var leaving = new TranslateTransform();
        from.RenderTransform = leaving;

        var arriving = new TranslateTransform { X = forward ? distance : -distance };
        to.RenderTransform = arriving;
        to.Opacity = 0;
        to.Visibility = Visibility.Visible;

        var ease = Fluent.Motion.Ease;

        leaving.BeginAnimation(TranslateTransform.XProperty,
            new System.Windows.Media.Animation.DoubleAnimation(
                0, forward ? -distance : distance, Fluent.Motion.Snap) { EasingFunction = ease });

        var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(
            1, 0, Fluent.Motion.Quick) { EasingFunction = ease };

        fadeOut.Completed += (_, _) => from.Visibility = Visibility.Collapsed;
        from.BeginAnimation(OpacityProperty, fadeOut);

        arriving.BeginAnimation(TranslateTransform.XProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, Fluent.Motion.Snap)
            {
                EasingFunction = ease,
            });

        to.BeginAnimation(OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 1, Fluent.Motion.Enter)
            {
                EasingFunction = ease,
            });
    }


    private void CheckPasted()
    {
        var problems = host.ValidatePlan(pasted.Text);

        SayHere(problems.Count == 0
            ? "Nothing is wrong with it. Choose Preview to check that it does what you meant."
            : string.Join(Environment.NewLine, problems.Take(5)));
    }

    private void PreviewPasted() => SayHere(host.ExplainPlan(pasted.Text));

    private void SavePasted()
    {
        // An edited plan has the same name as the one it came from. Offered as a replacement, with
        // what it would change, rather than refused.
        if (host.ExistingFileFor(pasted.Text) is { } existing)
        {
            var current = host.ReadCurrent(existing);

            if (current is not null
                && DiffWindow.Show(
                    this,
                    $"Replace {existing}",
                    current,
                    pasted.Text,
                    host.DescribeChanges(current, pasted.Text),
                    "Replace it",
                    () => host.ReplacePlan(existing, pasted.Text)))
            {
                ClearForm();
                ShowList();
                Say($"{existing} replaced. It's waiting for review before it can run again.");
            }

            return;
        }

        var error = host.SavePlan(pasted.Text);

        if (error is not null)
        {
            SayHere(error);
            return;
        }

        ClearForm();

        // Straight back to the list, because the thing just created is a row on it — and landing
        // on the screen showing your new hotkey is the confirmation, better than a sentence
        // saying it worked.
        ShowList();
        Say("Saved. It's waiting for review. Choose Review to read it.");
    }

    private void ClearForm()
    {
        pasted.Clear();
        pageStatus.Text = "";
    }

    private void Say(string message) => status.Text = message;

    /// <summary>Say something on the authoring screen rather than on the list.</summary>
    private void SayHere(string message) => pageStatus.Text = message;

    private static TextBox Field(int minLines) => Fluent.Input(new TextBox
    {
        AcceptsReturn = minLines > 1,
        TextWrapping = minLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
        MinLines = minLines,
        MaxLines = minLines > 1 ? minLines * 2 : 1,
        VerticalScrollBarVisibility = minLines > 1 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
    });
}
