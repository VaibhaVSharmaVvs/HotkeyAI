using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Thirdkey.Windows;

namespace Thirdkey.Ui;

/// <summary>
/// The small window that stays on screen while a draft is tested.
/// </summary>
/// <remarks>
/// The dashboard is minimised first and this never takes focus while the run is going, because a
/// step that acts on the current window has to find the user's window there and not this app. It
/// then asks whether the result was right, while the result is still on screen to look at.
/// </remarks>
internal sealed class DraftTestWindow : Window, IDisposable
{
    /// <summary>
    /// How long Windows gets to hand the foreground to the user's window after the dashboard goes.
    /// </summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    private readonly IDashboardHost host;
    private readonly DraftTestOffer offer;
    private readonly CancellationTokenSource cancellation = new();
    private readonly TextBlock title;
    private readonly TextBlock detail;
    private readonly StackPanel buttons;

    private DraftTestResult? result;
    private bool liked;
    private bool finished;

    private DraftTestWindow(IDashboardHost host, DraftTestOffer offer)
    {
        this.host = host;
        this.offer = offer;

        Title = "Testing - Thirdkey";
        Icon = TrayIcon.WindowIcon();
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = Fluent.UiFont;

        title = Fluent.Section("Starting the test…");
        title.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetLiveSetting(title, AutomationLiveSetting.Assertive);

        detail = Fluent.Caption(offer.StopKeyWorks
            ? "Press Ctrl+Alt+Shift+Esc to stop it."
            : "Another app is using Ctrl+Alt+Shift+Esc, so use Stop to stop it.");
        detail.TextWrapping = TextWrapping.Wrap;
        detail.Margin = new Thickness(0, 6, 0, 0);

        buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
        };

        Offer(Fluent.IconButton(Fluent.Cross, "Stop", cancellation.Cancel, Palette.Danger, "Stop the test"));

        var layout = new StackPanel();
        layout.Children.Add(title);
        layout.Children.Add(detail);
        layout.Children.Add(buttons);

        Content = new Border
        {
            Background = Palette.Flyout,
            BorderBrush = Palette.CardStroke,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(18, 16, 18, 16),
            Margin = new Thickness(24),
            Child = layout,
            Effect = Fluent.FlyoutShadow(12),
        };

        // Alt+F4 while it runs stops the run; the window goes once the run has really ended.
        Closing += (_, e) =>
        {
            if (!finished)
            {
                e.Cancel = true;
                cancellation.Cancel();
            }
        };

        // ShowActivated is not enough: clicking the window, and some window managers, activate it too.
        SourceInitialized += (_, _) => ForegroundWindow.AllowActivation(Handle, allow: false);
        SizeChanged += (_, _) => Place();
        Loaded += (_, _) => Begin();
    }

    private nint Handle => new WindowInteropHelper(this).Handle;

    public void Dispose() => cancellation.Dispose();

    /// <summary>Run the offered draft once, with the dashboard out of the way.</summary>
    /// <returns>How it went, and whether the user said it did what they wanted.</returns>
    internal static (DraftTestResult Result, bool Liked) Run(
        Window dashboard, IDashboardHost host, DraftTestOffer offer)
    {
        var before = dashboard.WindowState;
        using var window = new DraftTestWindow(host, offer);

        dashboard.WindowState = WindowState.Minimized;

        try
        {
            // Not ShowDialog: that adopts whatever window of ours is active as the owner, and a
            // window owned by a minimised one is hidden with it. The dashboard is disabled instead,
            // so the draft cannot be edited from the tray while a run of it is going.
            dashboard.IsEnabled = false;


            var frame = new DispatcherFrame();
            window.Closed += (_, _) => frame.Continue = false;
            window.Show();
            Dispatcher.PushFrame(frame);
        }
        finally
        {
            dashboard.IsEnabled = true;
            dashboard.WindowState = before;
            ForegroundWindow.Force(new WindowInteropHelper(dashboard).Handle);
            dashboard.Activate();
        }

        return (window.result!, window.liked);
    }

    private async void Begin()
    {
        DraftTestResult ended;

        try
        {
            await Task.Delay(Settle, cancellation.Token).ConfigureAwait(true);
            ForegroundWindow.LeaveThisApp();

            ended = await host
                .RunDraftTestAsync(offer.Ticket!, new Progress<int>(Starting), cancellation.Token)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Stopped before it began, so the ticket is still unspent.
            host.WithdrawDraftTest();
            ended = new DraftTestResult(false, true, null, null, 0, []);
        }
#pragma warning disable CA1031 // The window must report a failure, not leave the dashboard minimised.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ended = new DraftTestResult(false, false, null, ex.Message, 0, []);
        }

        Finish(ended);
    }

    private void Starting(int step)
    {
        // Progress posts separately from the await that ends the run, so the last one can be late.
        if (!finished)
        {
            Live.Say(title, $"Step {step + 1} of {offer.Steps.Count}: {offer.Steps[step]}");
        }
    }

    private void Finish(DraftTestResult ended)
    {
        finished = true;
        result = ended;
        ForegroundWindow.AllowActivation(Handle, allow: true);
        buttons.Children.Clear();

        if (ended.Succeeded)
        {
            Live.Say(title, "Did it do what you wanted?");
            detail.Text = ended.SkippedFailures.Count > 0
                ? $"It finished, but {Steps(ended.SkippedFailures)} didn't work and {(ended.SkippedFailures.Count == 1 ? "was" : "were")} skipped."
                : ended.Unverified > 0
                    ? "It finished. Some steps couldn't be checked, so look at the result."
                    : "It finished, and every step was checked.";

            Offer(Fluent.TextButton("No, keep editing", Close));
            Offer(Fluent.Primary("Yes, it worked", Fluent.Tick, () =>
            {
                liked = true;
                Close();
            }));
            return;
        }

        if (ended.Stopped)
        {
            Live.Say(title, "Test stopped.");
            detail.Text = "What it did before that is not undone.";
        }
        else
        {
            Live.Say(title, ended.FailedStep is { } step ? $"Step {step + 1} didn't work." : "The test didn't finish.");
            detail.Text = ended.Reason ?? "The log has the details.";
        }

        Offer(Fluent.Primary("Back to the form", Fluent.Back, Close));
    }

    private static string Steps(IReadOnlyList<int> steps) =>
        (steps.Count == 1 ? "step " : "steps ") + string.Join(", ", steps.Select(s => s + 1));

    private void Offer(Button button)
    {
        button.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(button);
    }

    /// <summary>Top right, clear of the messages a <c>notify</c> step shows bottom right.</summary>
    private void Place()
    {
        var area = Screens.WorkAreaFor(ForegroundWindow.Current());
        var toDevice = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice;

        Left = ((area.Left + area.Width) * (toDevice?.M11 ?? 1.0)) - Width;
        Top = area.Top * (toDevice?.M22 ?? 1.0);
    }
}
