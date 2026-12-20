using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using HotkeyAI.Core.Matching;

namespace HotkeyAI.Ui;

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
    private readonly TextBox description = Field(minLines: 3);
    private readonly TextBox pasted = Field(minLines: 6);

    private readonly TextBlock status = new()
    {
        Foreground = Palette.Muted,
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 8, 0, 0),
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
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 14, 0, 0),
    };

    private readonly TextBox search = new();

    private Grid listView = new();
    private FrameworkElement newView = new Grid();
    private ChordField? chord;
    private readonly Grid root = new();

    /// <summary>The builder, while one is open. One per visit; thrown away on leaving.</summary>
    private BuilderView? builder;

    /// <summary>The paste view's caption under its title, and its scroller, for landing on paste.</summary>
    private ScrollViewer? authoringScroller;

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

    private ToggleButton autostart = new();

    /// <summary>Set while the window writes to its own controls, to stop re-entry.</summary>
    private bool refreshing;

    private DashboardWindow(IDashboardHost host)
    {
        this.host = host;

        Title = "Hotkey AI";
        Icon = TrayIcon.WindowIcon();
        Width = 860;
        Height = 700;
        MinWidth = 640;
        MinHeight = 480;
        Background = Palette.Surface;
        Foreground = Palette.Text;
        FontFamily = new FontFamily("Segoe UI");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var layout = new Grid { Margin = new Thickness(20) };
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
        Grid.SetRow(status, 2);
        layout.Children.Add(status);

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
        Deactivated += (_, _) =>
        {
            builder?.ReleaseCapture();
            chord?.StopListening();
        };

        Closed += (_, _) => builder?.Detach();

        SourceInitialized += (_, _) => HotkeyAI.Windows.WindowTheme.UseDarkTitleBar(
            new System.Windows.Interop.WindowInteropHelper(this).Handle);
    }

    /// <summary>Show the dashboard, or bring the existing one forward.</summary>
    public static void Open(IDashboardHost host) => UiThread.Shared.Post(() =>
    {
        // One window, not one per click on the tray menu. Two dashboards would show two views of
        // the same state and disagree the moment either was used.
        var existing = Application.Current?.Windows.OfType<DashboardWindow>().FirstOrDefault()
            ?? OpenWindows.FirstOrDefault();

        if (existing is not null)
        {
            existing.Refresh();
            existing.Activate();
            HotkeyAI.Windows.ForegroundWindow.Force(
                new System.Windows.Interop.WindowInteropHelper(existing).Handle);
            return;
        }

        var window = new DashboardWindow(host);
        OpenWindows.Add(window);
        window.Closed += (_, _) => OpenWindows.Remove(window);
        window.Show();

        // Same foreground lock as everywhere else: the agent has usually lost its claim by now.
        HotkeyAI.Windows.ForegroundWindow.Force(
            new System.Windows.Interop.WindowInteropHelper(window).Handle);
        window.Activate();
    });

    /// <summary>
    /// Tracks the open dashboard.
    /// </summary>
    /// <remarks>
    /// The agent has no <c>Application</c> instance — the overlays never needed one — so
    /// <c>Application.Current.Windows</c> is null here and cannot be used to find it.
    /// </remarks>
    private static readonly List<DashboardWindow> OpenWindows = [];

    private void Refresh()
    {
        list.Children.Clear();
        rowCards.Clear();

        var entries = host.Load();
        var query = search.Text;

        var shown = entries
            .Where(e => HotkeySearch.Matches(e.Name, e.Chord, query))
            .ToList();

        if (entries.Count == 0)
        {
            list.Children.Add(Empty("No automations yet. Choose New automation to build your first one."));
        }
        else if (shown.Count == 0)
        {
            // Said differently from "none exist", because the two look identical on screen and
            // mean completely different things.
            list.Children.Add(Empty($"Nothing matches “{query.Trim()}”."));
        }

        foreach (var entry in shown)
        {
            var row = Row(entry);
            rowCards[entry.FileName] = row;
            list.Children.Add(row);
        }

        refreshing = true;
        autostart.IsChecked = host.AutostartEnabled;
        refreshing = false;
    }

    private static TextBlock Empty(string message) => new()
    {
        Text = message,
        Foreground = Palette.Muted,
        FontSize = 13,
        Margin = new Thickness(4, 18, 4, 18),
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    private StackPanel Header()
    {
        var stack = new StackPanel();

        // Title and search on one line, the way a settings window opens: what this is, and the
        // fastest way to reach one thing in it.
        var top = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // No letter-spacing: WPF has none on TextBlock, and faking it with per-character Runs
        // costs more than the effect is worth. Hierarchy comes from the three levers WPF does
        // have — size, weight and colour — which is where most of it lives anyway.
        var title = new TextBlock
        {
            Text = "Automations",
            FontSize = 26,
            FontWeight = FontWeights.SemiBold,
            Foreground = Palette.Text,
            VerticalAlignment = VerticalAlignment.Center,
        };

        Grid.SetColumn(title, 0);
        top.Children.Add(title);

        var field = Fluent.SearchBox(search, "Search by name or hotkey");
        field.Margin = new Thickness(24, 0, 0, 0);

        // A fixed width, not a maximum. Left to size itself the field is as wide as whatever is
        // in it — so it was the width of the placeholder when empty and then snapped in the
        // moment you typed two characters, which looks like the window flinching.
        field.Width = 320;
        field.HorizontalAlignment = HorizontalAlignment.Right;

        // Filters as you type. A search that waits for Enter is a search people stop using.
        search.TextChanged += (_, _) =>
        {
            if (!refreshing)
            {
                Refresh();
            }
        };

        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape && search.Text.Length > 0)
            {
                search.Clear();
                e.Handled = true;
            }
        };

        Grid.SetColumn(field, 1);
        top.Children.Add(field);
        stack.Children.Add(top);

        // Toolbar: the three things you do to the whole list, and the one setting that belongs
        // to the app rather than to any hotkey.
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var actions = new StackPanel { Orientation = Orientation.Horizontal };

        // The primary action of this window, so it is the one filled button on the screen and it
        // leads the toolbar.
        var add = Fluent.Primary("New automation", Fluent.Add, ShowBuilderNew);
        add.ToolTip = "Build a new automation (Ctrl+N)";
        add.Margin = new Thickness(0, 0, 14, 0);
        actions.Children.Add(add);

        actions.Children.Add(Fluent.IconButton(
            Fluent.Refresh, "Reload", () => { host.Reload(); Refresh(); Say("Reloaded."); },
            tooltip: "Re-read the folder and rebind every hotkey"));
        actions.Children.Add(Fluent.IconButton(
            Fluent.Folder, "Folder", host.OpenAutomationsFolder,
            tooltip: "Open the automations folder"));
        actions.Children.Add(Fluent.IconButton(
            Fluent.Document, "Log", host.OpenLog, tooltip: "Open today's log"));
        actions.Children.Add(Fluent.IconButton(
            Fluent.Setting, "Settings", () => SettingsDialog.Show(this, host),
            tooltip: "Builder settings"));

        Grid.SetColumn(actions, 0);
        bar.Children.Add(actions);

        autostart = Fluent.Switch(false, OnAutostart, "Start Hotkey AI when you sign in");

        var login = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };

        login.Children.Add(new TextBlock
        {
            Text = "Start at login",
            Foreground = Palette.Muted,
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        });

        login.Children.Add(autostart);

        Grid.SetColumn(login, 1);
        bar.Children.Add(login);
        stack.Children.Add(bar);

        return stack;
    }

    private void OnAutostart(bool wanted)
    {
        if (refreshing)
        {
            return;
        }

        host.AutostartEnabled = wanted;

        // Read back rather than trusting the switch: enabling can fail, and a control that stays
        // on after a failed write is a lie about whether this starts at login.
        refreshing = true;
        autostart.IsChecked = host.AutostartEnabled;
        refreshing = false;

        Say(autostart.IsChecked == true
            ? "Hotkey AI will start when you sign in."
            : "Hotkey AI will not start automatically.");
    }

    /// <summary>
    /// One hotkey: a summary you can scan, and everything else behind a chevron.
    /// </summary>
    /// <remarks>
    /// Collapsed, a row answers only the questions worth asking about every hotkey at once — is
    /// it on, what fires it, does it work. Ten rows of buttons is not a list you scan, it is a
    /// wall you read, and the buttons that matter are always the ones belonging to the single
    /// automation you came here about. Everything else is one click away.
    /// </remarks>
    private Border Row(DashboardEntry entry)
    {
        var open = expanded.Contains(entry.FileName);

        var body = new StackPanel();
        var card = Fluent.Card(body);
        card.Margin = new Thickness(0, 0, 0, 6);

        var head = new Grid { Margin = new Thickness(14, 11, 12, 11) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Cyan when it is on and holding its combination — the accent is the colour of a live
        // hotkey throughout this app, so a lit dot and a lit toggle say the same thing. Amber when
        // it is on and not running, red when off. Amber is the one that earns its keep: "switched
        // on, but another application owns this chord" is exactly the state a cyan dot would hide,
        // and it is the failure this product is most prone to hiding.
        var (colour, why) = entry switch
        {
            { IsEnabled: false } => (Palette.Danger, "Off"),
            { IsLive: true } => (Palette.Glow, "On, and running"),
            _ => (Palette.Warning, $"On, but not running — {entry.State}"),
        };

        var dot = Fluent.Dot(colour);
        dot.Margin = new Thickness(0, 0, 12, 0);
        dot.ToolTip = why;
        Grid.SetColumn(dot, 0);
        head.Children.Add(dot);

        var naming = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };

        // Medium weight, not regular. The name is the focal element of a row, and weight
        // separates it from the chord and the meta beneath more cleanly than another point of
        // size would.
        naming.Children.Add(new TextBlock
        {
            Text = entry.Name,
            Foreground = Palette.Text,
            FontSize = 14,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        naming.Children.Add(Keycap(entry));
        Grid.SetColumn(naming, 1);
        head.Children.Add(naming);

        // The verdict as one character. A row nobody has judged yet shows nothing rather than a
        // third symbol, because "untested" is the absence of an answer, not another answer.
        if (entry.Health != HealthState.Untested)
        {
            var works = entry.Health == HealthState.Works;
            var verdict = Fluent.Glyph(
                works ? Fluent.Tick : Fluent.Cross, 13,
                works ? Palette.Good : Palette.Danger);

            verdict.Margin = new Thickness(10, 0, 6, 0);
            verdict.ToolTip = entry.HealthNote is { Length: > 0 } note
                ? $"{(works ? "Works" : "Not working")} — {note}"
                : works ? "You marked this as working" : "You marked this as not working";

            Grid.SetColumn(verdict, 2);
            head.Children.Add(verdict);
        }

        var toggle = Fluent.Switch(
            entry.IsEnabled,
            on => Toggle(entry, on),
            entry.IsEnabled
                ? "On — pressing the hotkey runs it"
                : "Off — the hotkey does nothing");

        toggle.Margin = new Thickness(8, 0, 4, 0);
        Grid.SetColumn(toggle, 3);
        head.Children.Add(toggle);

        var chevron = Fluent.Glyph(Fluent.ChevronDown, 12, Palette.Muted);
        chevron.Margin = new Thickness(10, 0, 2, 0);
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

        // Animated rather than assigned, so the card warms up under the pointer instead of
        // flicking between two greys.
        header.MouseEnter += (_, _) => Tint(card, Palette.RaisedHover);
        header.MouseLeave += (_, _) => Tint(card, Palette.Raised);

        System.Windows.Automation.AutomationProperties.SetName(
            header, $"{entry.Name}, {entry.Chord}. {why}.");

        body.Children.Add(header);

        // Built whether or not it is open, and revealed by height. Rebuilding the list to expand
        // a row — which is what this did — cannot animate: the panel being animated is thrown away
        // and replaced on the same frame, so the row simply snapped open.
        var details = Details(entry);
        details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        details.Opacity = open ? 1 : 0;
        body.Children.Add(details);

        // The whole strip opens the row. A chevron you have to hit exactly is a target the size
        // of a full stop. The switch and the keycap are buttons, and buttons mark their own
        // clicks handled, so they still do their own jobs rather than expanding the row.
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

    /// <summary>Ease a surface to a new colour rather than swapping it.</summary>
    private static void Tint(Border surface, SolidColorBrush to)
    {
        // A fresh brush per animation: the palette's brushes are frozen, and animating a frozen
        // brush throws. Frozen is right for them — they are shared by every window.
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
    /// The combination, drawn as the key it is — and the button that rebinds it.
    /// </summary>
    /// <remarks>
    /// The chord is the control that changes it. Putting rebinding behind a separate button
    /// labelled something else would leave the most obvious thing on the row inert.
    /// </remarks>
    private Button Keycap(DashboardEntry entry)
    {
        var cap = new Button
        {
            Content = new TextBlock
            {
                Text = entry.Chord,
                FontSize = 11.5,
                FontFamily = new FontFamily("Consolas"),
                Foreground = Palette.Text,
            },
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Change this hotkey",
            Template = KeycapTemplate(),
        };

        cap.Click += (_, e) =>
        {
            // Handled, so pressing the keycap rebinds instead of also opening the row.
            e.Handled = true;

            if (HotkeyCaptureWindow.Show(this, host, entry.FileName, entry.Name, entry.Chord))
            {
                Refresh();
                Say($"{entry.Name} rebound.");
            }
        };

        return cap;
    }

    private static ControlTemplate KeycapTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "cap");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        border.SetValue(Border.BackgroundProperty, Palette.Selection);
        border.SetValue(Border.BorderBrushProperty, Palette.Edge);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetBinding(Border.PaddingProperty,
            new System.Windows.Data.Binding(nameof(Control.Padding))
            {
                RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
            });

        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, Palette.Accent, "cap"));
        template.Triggers.Add(hover);

        return template;
    }

    /// <summary>Everything about one hotkey that is not worth showing for all of them.</summary>
    private StackPanel Details(DashboardEntry entry)
    {
        var panel = new StackPanel { Margin = new Thickness(35, 0, 14, 14) };
        panel.Children.Add(Fluent.Divider());

        var live = entry.IsEnabled && !entry.IsLive;

        // Text on the left, buttons on the right. Stacked vertically the panel was three rows
        // taller for no more information, and an expanded row that pushes the next hotkey off
        // screen makes the list worse than it was before it collapsed.
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();

        // Only said when it is bad news. "Live" was here in words as well as in the dot, which is
        // the same fact twice — but a hotkey that is on and *not* running needs its reason, and
        // the dot can only carry the colour, not the explanation.
        if (live)
        {
            left.Children.Add(new TextBlock
            {
                Text = $"Not running — {entry.State}",
                Foreground = Palette.Warning,
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 0, 4),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        left.Children.Add(new TextBlock
        {
            Text = entry.LastRun ?? "Not run since the agent started.",
            Foreground = Palette.Muted,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
        });

        if (entry.HealthNote is { Length: > 0 } note)
        {
            left.Children.Add(new TextBlock
            {
                Text = $"You said: {note}",
                Foreground = Palette.Muted,
                FontSize = 12.5,
                FontStyle = FontStyles.Italic,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        // One box, not two.
        //
        // "Not working" used to sit beside this, and its only real job was to unlock Repair —
        // a label that exists to enable a button is a click tax, and asking someone to formally
        // declare failure before they are allowed to fix it is backwards. Repair is now offered
        // unconditionally, and using it is what records that something is broken.
        //
        // This one stays, because the value is the *absence* of the tick rather than the tick.
        // A verdict is bound to the plan's content hash, so editing an automation clears it —
        // which makes an empty box the answer to the one question nothing else can answer: have
        // I confirmed this since it last changed? The engine cannot supply that. "Unverified" is
        // per-action and mechanical; whether it did what you meant is only knowable by you.
        var works = Fluent.Check(
            "Works", entry.Health == HealthState.Works,
            on => SetVerdict(entry, on ? HealthState.Works : HealthState.Untested),
            Palette.Good);

        works.Margin = new Thickness(0, 14, 0, 0);
        works.ToolTip = entry.Health switch
        {
            HealthState.Works => "You have confirmed this does what you meant",
            HealthState.NotWorking => "You reported this as broken. Tick once it works again.",
            _ => "Tick once you have watched it do what you meant",
        };

        left.Children.Add(works);

        Grid.SetColumn(left, 0);
        split.Children.Add(left);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(12, 0, 0, 0),
        };

        // Edit first: it is the most common reason to open a row. Only for approved automations,
        // because saving from the builder approves what it saves — a dropped, unread file goes
        // through Review first, and the host refuses to open one regardless.
        if (!entry.NeedsApproval)
        {
            actions.Children.Add(Fluent.IconButton(
                Fluent.Edit, "Edit", () => ShowBuilderEdit(entry), null,
                "Change its name, hotkey or steps"));
        }

        if (entry.NeedsApproval)
        {
            actions.Children.Add(Fluent.IconButton(
                Fluent.Read, "Review", () => Review(entry), Palette.Accent,
                "Read the plan and approve it"));
        }

        // Test run comes before Repair, because watching one is how you decide it needs repairing.
        //
        // Absent rather than disabled when the plan cannot run: the reason is always something
        // the row already says, and usually the Review button beside it. An offered button that
        // refuses would have to explain itself in the status line, and a refusal nobody reads is
        // a button that does nothing.
        if (entry.CanTestRun)
        {
            actions.Children.Add(Fluent.IconButton(
                Fluent.Play, "Test run", () => TestRun(entry), null,
                "Run it now and watch each step"));
        }

        // On every hotkey, not only ones that have run. The prompt is weaker without a transcript
        // and says so, but "it has never worked once" is a repair request too, and gating the fix
        // behind a run you cannot get is the wrong way round.
        actions.Children.Add(Fluent.IconButton(
            Fluent.Repair, "Repair", () => Repair(entry), null,
            "Build a prompt to get this fixed"));

        actions.Children.Add(Fluent.IconButton(
            Fluent.History, "History", () => History(entry), null,
            "Past versions, with a diff against what is on disk"));

        Grid.SetColumn(actions, 1);
        split.Children.Add(actions);

        panel.Children.Add(split);
        return panel;
    }

    /// <summary>
    /// Record whether the user says this does what they meant.
    /// </summary>
    /// <remarks>
    /// Only ever called with Works or Untested now: reporting something as broken happens in the
    /// repair dialog, because copying a repair prompt is a clearer statement of "this is broken"
    /// than a checkbox, and it arrives with the complaint attached.
    /// <para>
    /// Clearing the tick drops straight to untested even from a reported fault, which is the
    /// route back for an automation you no longer want flagged.
    /// </para>
    /// </remarks>
    private void SetVerdict(DashboardEntry entry, HealthState state)
    {
        if (refreshing)
        {
            return;
        }

        host.SetHealth(entry.FileName, state, state == HealthState.Works ? null : entry.HealthNote);
        Refresh();

        Say(state switch
        {
            HealthState.Works => $"{entry.Name} confirmed working.",
            _ => $"{entry.Name} is untested again.",
        });
    }

    private void Toggle(DashboardEntry entry, bool enabled)
    {
        if (refreshing)
        {
            return;
        }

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
        var window = Fluent.Dialog(this, $"Review {entry.Name}", 760, 640);

        var layout = new Grid { Margin = new Thickness(22) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        top.Children.Add(Fluent.Heading(entry.Name));
        top.Children.Add(new TextBlock
        {
            Margin = new Thickness(0, 6, 0, 0),
            FontSize = 12.5,
            Foreground = Palette.Muted,
            TextWrapping = TextWrapping.Wrap,
            Text = $"{entry.Chord} will run this once approved. Read it first — approval is what "
                 + "stops a file dropped into the folder from running on a keypress.",
        });

        Grid.SetRow(top, 0);
        layout.Children.Add(top);

        var body = Fluent.CodePanel(entry.Preview);
        Grid.SetRow(body, 1);
        layout.Children.Add(body);

        var buttons = Fluent.Buttons(
            Fluent.IconButton(Fluent.Cross, "Close", window.Close),
            Fluent.Primary("I have read this — approve", Fluent.Tick, () =>
            {
                host.Approve(entry.FileName);
                window.Close();
                Refresh();
                Say($"{entry.Name} approved.");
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

        if (TestRunWindow.Show(this, host, entry))
        {
            Refresh();
            Say($"{entry.Name} — verdict recorded.");
        }
        else
        {
            // Refreshed either way. The run itself changes the row, because "last run" is on it.
            Refresh();
        }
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
            Say($"No history for {entry.Name} yet — versions are kept from the first time the "
                + "agent sees a change.");
            return;
        }

        var window = Fluent.Dialog(this, $"History of {entry.Name}", 560, 500);
        var list = new StackPanel();

        foreach (var version in history)
        {
            var caption = new StackPanel { Orientation = Orientation.Horizontal };
            caption.Children.Add(Fluent.Glyph(
                version.IsCurrent ? Fluent.Tick : Fluent.History, 13,
                version.IsCurrent ? Palette.Good : Palette.Muted));

            caption.Children.Add(new TextBlock
            {
                Text = version.IsCurrent ? $"{version.Summary}   ·   on disk now" : version.Summary,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12.5,
            });

            var row = new Button
            {
                Content = caption,
                Foreground = version.IsCurrent ? Palette.Muted : Palette.Text,
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 6),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Cursor = System.Windows.Input.Cursors.Hand,
                IsEnabled = !version.IsCurrent,
                Template = Fluent.ListButtonTemplate(),
            };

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
                        "Restore this version",
                        () => host.RestoreVersion(entry.FileName, id)))
                {
                    window.Close();
                    Refresh();
                    Say($"{entry.Name} restored. It needs approving again before it can run.");
                }
            };

            list.Children.Add(row);
        }

        var layout = new Grid { Margin = new Thickness(22) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        top.Children.Add(Fluent.Heading("Version history"));
        top.Children.Add(new TextBlock
        {
            Text = "Pick a version to see what restoring it would change.",
            Margin = new Thickness(0, 6, 0, 0),
            FontSize = 12.5,
            Foreground = Palette.Muted,
            TextWrapping = TextWrapping.Wrap,
        });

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

        window.Content = layout;
        window.ShowDialog();
    }

    /// <summary>
    /// Ask what went wrong, then hand over everything needed to fix it.
    /// </summary>
    /// <remarks>
    /// The transcript is shown, not just attached. Half the time it answers the question on its
    /// own — an action reported as unverified, or a step that failed because an application was
    /// not running, is often the whole story, and reading it beats pasting it.
    /// </remarks>
    private void Repair(DashboardEntry entry)
    {
        var run = host.LastRun(entry.FileName);

        var window = Fluent.Dialog(this, $"Repair {entry.Name}", 780, 660);

        var layout = new Grid { Margin = new Thickness(22) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        top.Children.Add(Fluent.Heading("What went wrong?"));
        top.Children.Add(new TextBlock
        {
            Text = "Describe what it did and what it should have done. That sentence, the plan "
                 + "and the run below all go into the prompt.",
            Margin = new Thickness(0, 6, 0, 0),
            FontSize = 12.5,
            Foreground = Palette.Muted,
            TextWrapping = TextWrapping.Wrap,
        });

        Grid.SetRow(top, 0);
        layout.Children.Add(top);

        var complaint = Fluent.Input(new TextBox
        {
            Text = entry.HealthNote ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinLines = 3,
            MaxLines = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        });

        Grid.SetRow(complaint, 1);
        layout.Children.Add(complaint);

        var body = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };

        body.Children.Add(new TextBlock
        {
            Text = run is null ? "It has not run yet." : "The last run",
            Foreground = Palette.Muted,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 6),
        });

        if (run is not null)
        {
            var transcript = Fluent.CodePanel(run.Transcript);
            transcript.MaxHeight = 280;
            body.Children.Add(transcript);
        }

        Grid.SetRow(body, 2);
        layout.Children.Add(body);

        var said = new TextBlock
        {
            Foreground = Palette.Muted,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
        };

        var buttons = Fluent.Buttons(
            Fluent.IconButton(Fluent.Cross, "Close", window.Close),
            Fluent.Primary("Copy repair prompt", Fluent.Repair, () =>
        {
            try
            {
                Clipboard.SetText(host.BuildRepairPrompt(entry.FileName, complaint.Text));

                // Copying a repair prompt *is* reporting the automation as broken, so this is
                // where that gets recorded rather than in a checkbox the user had to tick first.
                // The complaint is kept with it: it is the same sentence they would otherwise
                // have to remember and retype the next time they look at this row.
                host.SetHealth(
                    entry.FileName, HealthState.NotWorking,
                    complaint.Text.Trim() is { Length: > 0 } written ? written : entry.HealthNote);

                Refresh();

                said.Text = "Copied. Paste it into Claude Code in the Hotkey AI repository, then "
                    + "paste the corrected plan into New automation › Paste a plan.";
            }
#pragma warning disable CA1031 // The clipboard is genuinely flaky; another app can hold it open.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                said.Text = $"Could not copy to the clipboard: {ex.Message}";
            }
        }));

        var footer = new StackPanel();
        footer.Children.Add(buttons);
        footer.Children.Add(said);
        Grid.SetRow(footer, 3);
        layout.Children.Add(footer);

        window.Content = layout;
        window.Loaded += (_, _) => complaint.Focus();
        window.ShowDialog();
    }

    private Grid Authoring()
    {
        chord = new ChordField(host);

        var page = new Grid { Margin = new Thickness(20) };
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
        back.Margin = new Thickness(0, 0, 12, 0);
        top.Children.Add(back);

        top.Children.Add(new TextBlock
        {
            Text = "Describe it with AI",
            FontSize = 26,
            FontWeight = FontWeights.SemiBold,
            Foreground = Palette.Text,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        top.Margin = new Thickness(0, 0, 0, 8);
        heading.Children.Add(top);
        heading.Children.Add(Fluent.Caption(
            "AI writes a plan from your description. You paste it back here, and you approve it "
            + "in the list before it can run."));

        Grid.SetRow(heading, 0);
        page.Children.Add(heading);

        var form = new StackPanel();

        form.Children.Add(Step(1, "Describe what it should do"));
        form.Children.Add(description);

        form.Children.Add(Step(2, "Choose the hotkey"));
        form.Children.Add(chord);

        var prompt = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 14, 0, 0),
        };

        prompt.Children.Add(Fluent.IconButton(
            Fluent.Read, "Copy prompt for Claude Code", CopyPrompt, Palette.Accent,
            "Copy a prompt describing this, with the schema and the rules"));

        form.Children.Add(prompt);

        form.Children.Add(Step(3, "Paste the plan it gives you"));
        form.Children.Add(pasted);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 14, 0, 0),
        };

        actions.Children.Add(Fluent.IconButton(Fluent.Tick, "Check", CheckPasted, null,
            "Validate it without saving"));
        actions.Children.Add(Fluent.IconButton(Fluent.Read, "Preview", PreviewPasted, null,
            "Render it the way Review does"));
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
        authoringScroller = scroller;

        return page;
    }

    /// <summary>A numbered step label. The three steps are a real sequence, so they are numbered.</summary>
    private static StackPanel Step(int number, string text)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 18, 0, 8),
        };

        row.Children.Add(new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = Palette.Selection,
            BorderBrush = Palette.Edge,
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                FontSize = 11,
                Foreground = Palette.Accent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        });

        row.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            Foreground = Palette.Soft,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
        });

        return row;
    }

    // ------------------------------------------------------------------ builder navigation

    /// <summary>Open the builder on a new automation.</summary>
    private void ShowBuilderNew() => OpenBuilder(null, null, 0, isEnabled: true);

    /// <summary>Open the builder on an existing, approved automation.</summary>
    private void ShowBuilderEdit(DashboardEntry entry)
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
            return;
        }

        if (loaded.Draft is null)
        {
            Say($"{entry.Name}: {loaded.Problem ?? "couldn't be opened in the builder."}");
            return;
        }

        OpenBuilder(entry.FileName, loaded.Draft, loaded.AdvancedSteps, entry.IsEnabled);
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
                () => builder?.DescribeWithAi());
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
            new BuilderExits(LeaveBuilder, OnBuilderSaved, ShowAuthoring),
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
    private void OnBuilderSaved(string fileName, string name, IReadOnlyList<HotkeyAI.Core.Dsl.KeyName> hotkey)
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
            ? HotkeyAI.Core.PlanRenderer.DescribeTrigger(new HotkeyAI.Core.Dsl.Trigger { Keys = hotkey })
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

    /// <summary>
    /// Slide to "Describe it with AI", carrying the hotkey set so far. Back returns to the builder
    /// with its draft intact.
    /// </summary>
    private void ShowAuthoring(bool paste, IReadOnlyList<HotkeyAI.Core.Dsl.KeyName>? keys)
    {
        chord?.SetChord(keys);

        FrameworkElement from = builder is { Visibility: Visibility.Visible } open ? open : listView;
        Slide(from: from, to: newView, forward: true);

        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                var target = paste ? pasted : description;
                target.BringIntoView();
                target.Focus();
            }),
            System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Back from "Describe it with AI": to the builder if one is open, else the list.</summary>
    private void BackFromAuthoring()
    {
        chord?.StopListening();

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
        if (closeConfirmed || builder is not { IsDirty: true } open)
        {
            builder?.ReleaseCapture();
            chord?.StopListening();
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


    private void CopyPrompt()
    {
        var prompt = host.BuildAuthoringPrompt(description.Text, CapturedChord());

        try
        {
            Clipboard.SetText(prompt);
            SayHere("Prompt copied. Paste it into Claude Code in the Hotkey AI repository, then "
                + "bring the JSON back here.");
        }
#pragma warning disable CA1031 // The clipboard is genuinely flaky; another app can hold it open.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            SayHere($"Could not copy to the clipboard: {ex.Message}");
        }
    }

    private void CheckPasted()
    {
        var problems = host.ValidatePlan(pasted.Text);

        SayHere(problems.Count == 0
            ? "Valid. Preview it to check it says what you meant."
            : string.Join(Environment.NewLine, problems.Take(5)));
    }

    private void PreviewPasted() => SayHere(host.ExplainPlan(pasted.Text));

    private void SavePasted()
    {
        // A repaired plan comes back with the same name as the thing it repairs. Refusing it — as
        // this did — left the repair loop with no last step: you had the fix and nowhere to put
        // it. Now the collision is the interesting case, and the diff is what makes accepting it
        // a review rather than a leap.
        if (host.ExistingFileFor(pasted.Text) is { } existing)
        {
            var current = host.ReadCurrent(existing);

            if (current is not null
                && DiffWindow.Show(
                    this,
                    $"Replace {existing}",
                    current,
                    pasted.Text,
                    "Replace it",
                    () => host.ReplacePlan(existing, pasted.Text)))
            {
                ClearForm();
                ShowList();
                Say($"{existing} replaced. It needs approving again before it can run.");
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
        Say("Saved. It is switched on but still needs approval — press Review to read it.");
    }

    /// <summary>The captured combination in the DSL's notation, or null if none was set.</summary>
    private string? CapturedChord() =>
        chord?.Chord is { Count: > 0 } keys
            ? HotkeyAI.Core.PlanRenderer.DescribeTrigger(new HotkeyAI.Core.Dsl.Trigger { Keys = keys })
            : null;

    private void ClearForm()
    {
        pasted.Clear();
        description.Clear();
        chord?.Reset();
        pageStatus.Text = "";
    }

    private void Say(string message) => status.Text = message;

    /// <summary>Say something on the authoring screen rather than on the list.</summary>
    private void SayHere(string message) => pageStatus.Text = message;

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        Foreground = Palette.Muted,
        FontSize = 11,
        Margin = new Thickness(0, 8, 0, 4),
    };

    private static TextBox Field(int minLines) => Fluent.Input(new TextBox
    {
        AcceptsReturn = minLines > 1,
        TextWrapping = minLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
        MinLines = minLines,
        MaxLines = minLines > 1 ? minLines * 2 : 1,
        VerticalScrollBarVisibility = minLines > 1 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
    });
}
