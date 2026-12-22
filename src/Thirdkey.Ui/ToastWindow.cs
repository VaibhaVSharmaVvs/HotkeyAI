using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Thirdkey.Core.Dsl;
using Thirdkey.Windows;

namespace Thirdkey.Ui;

/// <summary>
/// The transient message behind <c>notify</c>.
/// </summary>
/// <remarks>
/// Unlike the other overlays this one never takes focus and never blocks. An automation that
/// announces what it did must not interrupt what the user is typing — a notification that steals
/// the keyboard is worse than no notification, because the keystrokes it swallows are gone.
/// </remarks>
internal sealed class ToastWindow : Window
{
    private const double Width_ = 380;

    /// <summary>The notice on screen, so that a second one replaces it instead of covering it.</summary>
    private static ToastWindow? notice;

    private ToastWindow(
        string message, NotifyLevel level, string? title = null, string? actionText = null, Action? action = null)
    {
        Width = Width_;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        DashboardWindow.SyncThemeIfIdle();
        FontFamily = Fluent.UiFont;

        // The whole point of this window: appearing without stealing the foreground.
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = title is not null;

        // A glyph that differs in shape as well as colour, because colour alone is not a
        // difference everyone can see.
        var (accent, glyph) = level switch
        {
            NotifyLevel.Error => (Palette.Danger, Fluent.Error),
            NotifyLevel.Warning => (Palette.Warning, Fluent.Alert),
            _ => (Palette.AccentText, Fluent.Info),
        };

        var stripe = Fluent.Glyph(glyph, 16, accent);
        stripe.VerticalAlignment = VerticalAlignment.Top;
        stripe.Margin = new Thickness(0, 2, 12, 0);

        var text = new TextBlock
        {
            Text = message,
            Foreground = Palette.Text,
            FontSize = Fluent.Type.Body,
            TextWrapping = TextWrapping.Wrap,
        };

        // A Grid, not a horizontal StackPanel. StackPanel measures along its orientation with
        // infinite space, so TextWrapping never engages and a long message is simply cut off at
        // the window edge — which is how the first version rendered. A star column gives the
        // text a real width to wrap inside.
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        FrameworkElement body = title is null ? text : Notice(title, text, actionText, action);

        Grid.SetColumn(stripe, 0);
        Grid.SetColumn(body, 1);
        row.Children.Add(stripe);
        row.Children.Add(body);

        Content = new Border
        {
            Background = Palette.Flyout,
            BorderBrush = Palette.CardStroke,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 14, 16, 14),
            Margin = new Thickness(24),
            Child = row,
            Effect = Fluent.FlyoutShadow(12),
        };

        // Placed on SizeChanged, not SourceInitialized. This window sits against the bottom edge,
        // so its position depends on its own height — and with SizeToContent that height is still
        // zero when the handle is created. Positioning then puts the toast exactly one taskbar
        // height below the screen, where it is invisible but perfectly real.
        SizeChanged += (_, _) => Place();
    }

    /// <summary>A title over the message, with buttons under it.</summary>
    private StackPanel Notice(string title, TextBlock text, string? actionText, Action? action)
    {
        var heading = Fluent.Section(title);
        heading.Margin = new Thickness(0, 0, 0, 4);
        heading.TextWrapping = TextWrapping.Wrap;

        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };

        if (actionText is not null && action is not null)
        {
            buttons.Children.Add(Fluent.TextButton(actionText, () =>
            {
                Close();
                action();
            }));
        }

        buttons.Children.Add(Fluent.TextButton("Dismiss", Close));

        var panel = new StackPanel();
        panel.Children.Add(heading);
        panel.Children.Add(text);
        panel.Children.Add(buttons);

        // Read out when it appears, since it never takes focus.
        System.Windows.Automation.AutomationProperties.SetName(text, $"{title}. {text.Text}");
        System.Windows.Automation.AutomationProperties.SetLiveSetting(
            text, System.Windows.Automation.AutomationLiveSetting.Assertive);

        Loaded += (_, _) => UIElementAutomationPeer.CreatePeerForElement(text)?
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

        // A click on a button must not take the keyboard from the app being typed into either.
        SourceInitialized += (_, _) => ((HwndSource)PresentationSource.FromVisual(this)).AddHook(NoActivate);

        return panel;
    }

    private static IntPtr NoActivate(IntPtr hwnd, int message, IntPtr wide, IntPtr low, ref bool handled)
    {
        const int WM_MOUSEACTIVATE = 0x0021;
        const int MA_NOACTIVATE = 3;

        if (message != WM_MOUSEACTIVATE)
        {
            return IntPtr.Zero;
        }

        handled = true;
        return MA_NOACTIVATE;
    }

    /// <summary>
    /// Show a message that needs an answer or at least a reader: it stays longer, waits while the
    /// pointer is over it, and can carry a button.
    /// </summary>
    internal static void PostNotice(string title, string message, string? actionText, Action? action)
    {
        notice?.Close();

        var toast = new ToastWindow(message, NotifyLevel.Error, title, actionText, action);
        notice = toast;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };

        timer.Tick += (_, _) => toast.Close();
        toast.MouseEnter += (_, _) => timer.Stop();
        toast.MouseLeave += (_, _) => timer.Start();

        toast.Closed += (_, _) =>
        {
            timer.Stop();

            if (notice == toast)
            {
                notice = null;
            }
        };

        toast.Show();
        timer.Start();
    }

    /// <summary>Show a toast and return immediately; it dismisses itself.</summary>
    internal static void Post(string message, NotifyLevel level)
    {
        var toast = new ToastWindow(message, level);
        toast.Show();

        var linger = level == NotifyLevel.Error ? 6.0 : 3.5;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(linger) };

        timer.Tick += (_, _) =>
        {
            timer.Stop();

            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(350));
            fade.Completed += (_, _) => toast.Close();
            toast.BeginAnimation(OpacityProperty, fade);
        };

        timer.Start();
    }

    /// <summary>Bottom-right of the monitor the user is currently working on.</summary>
    private void Place()
    {
        var area = Screens.WorkAreaFor(ForegroundWindow.Current());
        var source = PresentationSource.FromVisual(this);

        var scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        var scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Left = ((area.Left + area.Width) * scaleX) - Width;
        Top = ((area.Top + area.Height) * scaleY) - ActualHeight - 8;
    }
}
