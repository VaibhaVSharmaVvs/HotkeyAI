using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Thirdkey.Ui;

/// <summary>
/// Runs an automation and shows what it does, line by line, as it does it.
/// </summary>
/// <remarks>
/// The gap this closes is between pressing a hotkey and finding out whether it worked. Until now
/// that meant triggering the automation, watching windows move, and then opening a log file to
/// find out what the engine thought happened — by which point the desktop has moved on and the
/// interesting moment has passed.
/// <para>
/// Steps appear as they start, so an automation that hangs shows <em>which</em> step it is hanging
/// on rather than simply stopping. The run ends on what the engine could confirm; whether it did
/// what the user meant is theirs to judge by watching, so it asks, and only a yes clears the
/// "Not tested" label.
/// </para>
/// <para>
/// It is a real run against the real desktop, which is why it is gated on approval and why the
/// window says so. A dry run would be safe and useless: the failures worth finding are the ones
/// that only happen against real windows.
/// </para>
/// </remarks>
internal sealed class TestRunWindow : Window, IDisposable
{
    private readonly IDashboardHost host;
    private readonly DashboardEntry entry;
    private readonly StackPanel lines = new();
    private readonly ScrollViewer scroller;
    private readonly TextBlock caption;
    private readonly Button stop;
    private readonly StackPanel done;

    private readonly CancellationTokenSource cancellation = new();

    private string transcript = "";
    private bool finished;

    /// <summary>The file as it was when the run started.</summary>
    private string? before;

    /// <summary>Set once this window starts closing, so a late step cannot touch it.</summary>
    private bool closing;

    private TestRunWindow(IDashboardHost host, DashboardEntry entry)
    {
        this.host = host;
        this.entry = entry;

        Title = $"Test run — {entry.Name}";
        Width = 800;
        Height = 600;
        Icon = TrayIcon.WindowIcon();
        Fluent.Chrome(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var layout = new Grid { Margin = new Thickness(24) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        head.Children.Add(Fluent.Heading(entry.Name));

        caption = new TextBlock
        {
            Text = "Starting…",
            Foreground = Palette.Muted,
            FontSize = Fluent.Type.Body,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        };

        head.Children.Add(caption);
        Grid.SetRow(head, 0);
        layout.Children.Add(head);

        scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(10),
            Content = lines,
        };

        scroller.Resources.Add(
            typeof(System.Windows.Controls.Primitives.ScrollBar), Fluent.SlimScrollBar());

        var card = Fluent.Card(scroller);
        card.ClipToBounds = true;
        Grid.SetRow(card, 1);
        layout.Children.Add(card);

        stop = Fluent.IconButton(Fluent.Cross, "Stop", () => cancellation.Cancel(), Palette.Danger,
            "Stop the run. The panic key also works.");

        // Shown once the run ends: the details are only complete then.
        done = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Visibility = Visibility.Collapsed,
        };

        done.Children.Add(Fluent.TextButton("Copy details", CopyTranscript));

        var buttons = Fluent.Buttons(
            done,
            stop,
            Fluent.TextButton("Close", Close));

        Grid.SetRow(buttons, 2);
        layout.Children.Add(buttons);

        Content = layout;

        // Closing the window stops the run rather than leaving it going invisibly. An automation
        // that carries on moving windows after the thing that started it has gone is the sort of
        // behaviour that makes people uninstall a tray app.
        Closing += (_, _) =>
        {
            closing = true;
            cancellation.Cancel();
        };
    }

    /// <summary>
    /// Releases the token source once the window is gone.
    /// </summary>
    /// <remarks>
    /// Called from <c>Closed</c>, not from <c>Closing</c>. The run is cancelled on Closing and
    /// takes a moment to unwind; disposing the source it is still using would replace a clean
    /// cancellation with an <see cref="ObjectDisposedException"/> from inside the executor.
    /// </remarks>
    public void Dispose() => cancellation.Dispose();

    /// <summary>
    /// Run an automation in front of the user.
    /// </summary>
    internal static void Show(Window owner, IDashboardHost host, DashboardEntry entry)
    {
        var window = new TestRunWindow(host, entry) { Owner = owner };
        window.Closed += (_, _) => window.Dispose();

        // Started from Loaded rather than before ShowDialog, so the first steps have somewhere to
        // land. A plan whose first action is fast would otherwise report into a window that is not
        // on screen yet, and its opening lines would be lost.
        window.Loaded += (_, _) => window.Begin();

        window.ShowDialog();
    }

    private async void Begin()
    {
        // Progress marshals to this thread because it is constructed on it. The executor reports
        // from a worker, so without that every line would be a cross-thread access.
        var steps = new Progress<RunStep>(Add);

        TestRunResult result;
        before = host.ReadCurrent(entry.FileName);

        try
        {
            result = await host.TestRunAsync(entry.FileName, steps, cancellation.Token)
                .ConfigureAwait(true);
        }
#pragma warning disable CA1031 // The window must report a failure, not vanish with the agent.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            result = new TestRunResult(false, 0, ex.Message, "");
        }

        if (closing)
        {
            return;
        }

        Finish(result);
    }

    /// <summary>
    /// Render one step.
    /// </summary>
    /// <remarks>
    /// A <see cref="StepMood.Running"/> step is a caption, not a line. Actions nest — a
    /// <c>foreach</c> is announced before its body and logged after it — so treating "started" as
    /// a row to be replaced later would need a stack, and would still end up printing a parent's
    /// result above its children's. The caption sidesteps all of it: the list only ever holds
    /// finished steps, in exactly the order the transcript holds them, and the caption says what
    /// is happening now.
    /// </remarks>
    private void Add(RunStep step)
    {
        if (closing)
        {
            return;
        }

        // A "running" caption that arrives after the run has ended is always wrong, and it is
        // reachable: Progress posts each step to this thread, while the await that calls Finish
        // posts separately, so the last caption can land after the summary and overwrite it. The
        // first live run showed exactly that — a finished automation still claiming to be running
        // its last action after the summary was up.
        if (finished && step.Mood == StepMood.Running)
        {
            return;
        }

        if (step.Mood == StepMood.Running)
        {
            caption.Text = $"Running  ·  {step.Text}";
            caption.Foreground = Palette.Muted;
            return;
        }

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var time = new TextBlock
        {
            Text = step.Time,
            Foreground = Palette.Muted,
            FontFamily = Fluent.MonoFont,
            FontSize = Fluent.Type.Caption,
            Margin = new Thickness(0, 0, 10, 0),
        };

        Grid.SetColumn(time, 0);
        row.Children.Add(time);

        var text = new TextBlock
        {
            Text = step.Text,
            Foreground = Ink(step.Mood),
            FontFamily = Fluent.MonoFont,
            FontSize = Fluent.Type.Caption,
            TextWrapping = TextWrapping.Wrap,
        };

        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        lines.Children.Add(new Border
        {
            Padding = new Thickness(4, 2, 4, 2),
            Child = row,
        });

        scroller.ScrollToEnd();
    }

    private void Finish(TestRunResult result)
    {
        finished = true;
        transcript = result.Transcript;

        stop.Visibility = Visibility.Collapsed;
        done.Visibility = Visibility.Visible;

        if (result.Succeeded && !cancellation.IsCancellationRequested)
        {
            Ask();
        }

        if (cancellation.IsCancellationRequested)
        {
            caption.Text = "Stopped.";
            caption.Foreground = Palette.Danger;
        }
        else if (!result.Succeeded)
        {
            caption.Text = result.FailureReason ?? "It did not finish.";
            caption.Foreground = Palette.Danger;
        }
        else if (result.Unverified > 0)
        {
            // Said plainly, because this is the failure this product is most prone to: every
            // action reports success and nothing actually happened. The engine cannot tell, so
            // the person watching has to.
            caption.Text = result.Unverified == 1
                ? "Finished. One step couldn't be checked, so watch that it did what you meant."
                : $"Finished. {result.Unverified} steps couldn't be checked, so watch that they "
                  + "did what you meant.";
            caption.Foreground = Palette.Text;
        }
        else
        {
            caption.Text = "Finished, and every step was checked.";
            caption.Foreground = Palette.Good;
        }
    }

    /// <summary>Only the user can say it did the right thing, so ask, and record a yes or a no.</summary>
    private void Ask()
    {
        var question = new StackPanel { Orientation = Orientation.Horizontal };
        var ask = Fluent.Caption("Did it do what you wanted?");
        ask.VerticalAlignment = VerticalAlignment.Center;
        ask.Margin = new Thickness(0, 0, 12, 0);
        question.Children.Add(ask);

        void Answer(bool worked)
        {
            // The mark is about the version that ran, so not if the file changed meanwhile.
            var same = before is not null && host.ReadCurrent(entry.FileName) == before;

            if (worked && same)
            {
                host.SetHealth(entry.FileName, HealthState.Works, null);
            }
            else if (!worked && entry.Health == HealthState.Works)
            {
                host.SetHealth(entry.FileName, HealthState.Untested, null);
            }

            question.Visibility = Visibility.Collapsed;
            caption.Text = !worked ? "Not marked as tested. Use Edit to change its steps."
                : same ? "Marked as tested."
                : "Not marked as tested: the file changed while it ran.";
            caption.Foreground = Palette.Text;
        }

        question.Children.Add(Fluent.TextButton(
            "Yes", () => Answer(worked: true)));
        question.Children.Add(Fluent.TextButton(
            "No", () => Answer(worked: false)));
        done.Children.Insert(0, question);
    }

    private void CopyTranscript()
    {
        if (transcript.Length == 0)
        {
            return;
        }

        try
        {
            Clipboard.SetText(transcript);
            caption.Text = "Details copied.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Another process holds the clipboard. Worth saying rather than appearing to work.
            caption.Text = "Could not copy — something else is holding the clipboard.";
            caption.Foreground = Palette.Danger;
        }
    }

    private static SolidColorBrush Ink(StepMood mood) => mood switch
    {
        StepMood.Verified => Palette.Good,
        StepMood.Failed => Palette.Danger,
        StepMood.Idle => Palette.Muted,

        // Unverified is deliberately not green. "It ran" and "it worked" are different claims, and
        // painting them the same colour is how a user comes to trust an automation that does
        // nothing.
        _ => Palette.Text,
    };

}
