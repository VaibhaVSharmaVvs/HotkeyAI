using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using HotkeyAI.Windows;

namespace HotkeyAI.Ui;

/// <summary>
/// Shared chrome and behaviour for every overlay the engine can put on screen.
/// </summary>
/// <remarks>
/// The parts that are easy to get wrong live here rather than in each window: coming to the
/// foreground at all, landing on the monitor the user is looking at, surviving display scaling,
/// and — the one that actually matters to an automation — giving focus back to whatever had it
/// when the overlay closes. A picker that leaves focus on a dead window turns the next
/// <c>type_text</c> into keystrokes sent nowhere.
/// </remarks>
public abstract class OverlayWindow : Window
{
    /// <summary>Fraction of the screen height the overlay's top edge sits at.</summary>
    /// <remarks>Slightly above centre: it reads as an overlay rather than a dialog.</remarks>
    private const double VerticalPosition = 0.22;

    private nint previousForeground;

    private bool hasBeenActivated;

    private bool isClosing;

    protected OverlayWindow(double width)
    {
        Width = width;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;

        // The theme is re-read here when no dashboard is open, so an overlay raised by a hotkey
        // follows a light/dark change without waiting for a restart.
        DashboardWindow.SyncThemeIfIdle();

        FontFamily = Fluent.UiFont;
        FontSize = Fluent.Type.Body;
        Foreground = Palette.Text;
        SnapsToDevicePixels = true;

        // Captured before the window exists, so it is genuinely the window the user was in.
        previousForeground = ForegroundWindow.Current();

        // A Windows 11 flyout: 8px corners, the flyout fill, a hairline and the soft, wide shadow
        // the shell gives its own popups. An overlay has no title bar, so the shadow is what says
        // it floats above the window behind it.
        Card = new Border
        {
            Background = Palette.Flyout,
            BorderBrush = Palette.CardStroke,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(0),
            Effect = Fluent.FlyoutShadow(16),
            Margin = new Thickness(32),
        };

        Content = Card;

        PreviewKeyDown += OnPreviewKeyDown;
        SourceInitialized += (_, _) => Place();

        // Clicking away dismisses. An overlay that survives losing focus is a trap: it is
        // borderless and has no close button, so there would be nothing to click.
        //
        // Only once it has genuinely been focused, though. Forcing the window forward can leave
        // it briefly inactive, and treating that as the user dismissing it would close the
        // picker before it ever appeared.
        Activated += (_, _) => hasBeenActivated = true;
        Deactivated += (_, _) =>
        {
            if (hasBeenActivated)
            {
                CancelIfOpen();
            }
        };
    }

    /// <summary>The rounded card that holds each window's content.</summary>
    protected Border Card { get; }

    /// <summary>Close the overlay as a cancellation. Idempotent.</summary>
    protected abstract void Cancel();

    /// <summary>
    /// Dismiss the overlay from outside — the panic key, or a cancelled run.
    /// </summary>
    /// <remarks>
    /// Must be called on the UI thread. Safety control 1 is worth little if the one thing on
    /// screen is a modal overlay that the panic key cannot close.
    /// </remarks>
    internal void Dismiss() => CancelIfOpen();


    /// <summary>
    /// Cancel, unless the overlay is already closing with an answer.
    /// </summary>
    /// <remarks>
    /// Load-bearing. Accepting a choice closes the window, closing it deactivates it, and
    /// deactivation is one of the ways the user cancels — so the naive wiring has every
    /// successful selection immediately overwrite itself with "cancelled" on the way out. It
    /// presents as a picker that looks right, highlights the right row, and reports that the user
    /// cancelled no matter what they press. The double-close guard alone does not help, because
    /// the result is discarded before the second close is ever attempted.
    /// </remarks>
    private void CancelIfOpen()
    {
        if (isClosing)
        {
            return;
        }

        Cancel();
    }

    /// <summary>
    /// Close once, whatever route got here.
    /// </summary>
    /// <remarks>
    /// Escape, clicking away, selecting an item and the panic key can all arrive nearly together;
    /// closing twice would raise on an already-closed window.
    /// </remarks>
    protected void CloseOnce()
    {
        if (isClosing)
        {
            return;
        }

        isClosing = true;
        Close();
    }

    /// <summary>
    /// Show the overlay modally and restore the caller's foreground window afterwards.
    /// </summary>
    /// <remarks>
    /// <c>ShowDialog</c> runs a nested dispatcher loop, so the UI thread keeps pumping while the
    /// engine waits. That is what lets a cancellation posted from the panic key close the window
    /// rather than deadlocking against it.
    /// </remarks>
    protected void ShowOverlay()
    {
        try
        {
            Show();
            Arrive();

            // WPF's Activate is subject to the same foreground lock as everything else, and the
            // agent has usually lost its claim by the time the overlay opens. Without this the
            // window appears but does not take keystrokes, which looks like a frozen picker.
            ForegroundWindow.Force(new WindowInteropHelper(this).Handle);
            Activate();
            Focus();

            var frame = new DispatcherFrameScope(this);
            frame.Run();
        }
        finally
        {
            RestoreForeground();
        }
    }

    /// <summary>
    /// Fade and lift the card into place.
    /// </summary>
    /// <remarks>
    /// The card only, not the window: an <c>AllowsTransparency</c> window animating its own
    /// opacity is composited on the CPU and stutters. Scaling from 0.97 rather than from nothing,
    /// because nothing appears from nothing — and only 3%, since this overlay is in the way of
    /// somebody's keystroke and has no business making them wait to see it.
    /// <para>
    /// Deliberately not applied to the toast, which is a separate window and never animates its
    /// arrival into the user's attention.
    /// </para>
    /// </remarks>
    private void Arrive()
    {
        var lift = new ScaleTransform(0.97, 0.97);
        Card.RenderTransformOrigin = new Point(0.5, 0.4);
        Card.RenderTransform = lift;
        Card.Opacity = 0;

        var grow = new DoubleAnimation(0.97, 1, Fluent.Motion.Enter)
        {
            EasingFunction = Fluent.Motion.Ease,
        };

        lift.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        lift.BeginAnimation(ScaleTransform.ScaleYProperty, grow);

        Card.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0, 1, Fluent.Motion.Snap) { EasingFunction = Fluent.Motion.Ease });
    }

    /// <summary>Hand the foreground back to whatever owned it before the overlay opened.</summary>
    private void RestoreForeground()
    {
        if (previousForeground == 0)
        {
            return;
        }

        var target = previousForeground;
        previousForeground = 0;
        ForegroundWindow.Force(target);
    }

    /// <summary>
    /// Position the overlay on the monitor that owned the foreground, in the right units.
    /// </summary>
    /// <remarks>
    /// Win32 reports monitor geometry in physical pixels and WPF positions windows in
    /// device-independent units, so the two only agree at 100% scaling. This machine runs at 125%,
    /// where skipping the conversion puts the overlay a fifth of the way off the intended spot —
    /// far enough to be obviously wrong on one monitor and off-screen on a second.
    /// </remarks>
    private void Place()
    {
        var area = Screens.WorkAreaFor(previousForeground);
        var source = PresentationSource.FromVisual(this);

        var scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        var scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var left = area.Left * scaleX;
        var top = area.Top * scaleY;
        var width = area.Width * scaleX;
        var height = area.Height * scaleY;

        Left = left + ((width - Width) / 2);
        Top = top + (height * VerticalPosition);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelIfOpen();
        }
    }

    /// <summary>Runs a nested message loop until the window closes.</summary>
    /// <remarks>
    /// Used instead of <c>ShowDialog</c> because these windows have no owner: WPF's modal path
    /// wants one, and without it <c>ShowDialog</c> disables input on unrelated windows of the
    /// process rather than doing nothing.
    /// </remarks>
    private sealed class DispatcherFrameScope(Window window)
    {
        public void Run()
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            void Done(object? sender, EventArgs e) => frame.Continue = false;

            window.Closed += Done;

            try
            {
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }
            finally
            {
                window.Closed -= Done;
            }
        }
    }
}
