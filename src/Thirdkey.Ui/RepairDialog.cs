using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Thirdkey.Ui;

/// <summary>Where the person wants to go from the Repair window.</summary>
/// <param name="Step">The zero-based step to open, or null.</param>
/// <param name="TestRun">Whether to run it and watch instead.</param>
/// <param name="Failed">Whether that step is the one that failed.</param>
internal sealed record RepairChoice(int? Step, bool TestRun = false, bool Failed = false);

/// <summary>
/// Repair: what went wrong in the last run, in plain words, and the step to change.
/// </summary>
internal static class RepairDialog
{
    /// <summary>Show it. Null if it was closed without choosing anything.</summary>
    internal static RepairChoice? Show(Window owner, DashboardEntry entry, RunReport? run)
    {
        ArgumentNullException.ThrowIfNull(entry);

        RepairChoice? choice = null;
        var window = Fluent.Dialog(owner, $"Repair {entry.Name}", 620, 480);
        var body = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };

        // The builder opens only what has been approved, so a step can't be offered before that.
        var canEdit = !entry.NeedsApproval;

        void Choose(RepairChoice picked)
        {
            choice = picked;
            window.Close();
        }

        void Say(string text)
        {
            var line = Fluent.Body(text);
            line.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(line);
        }

        void Step(int index, string why)
        {
            var summary = run!.Steps.FirstOrDefault(s => s.StepIndex == index)?.Summary;
            Say($"Step {index + 1} {why}{(summary is null ? "." : $": {summary}")}");

            if (canEdit)
            {
                var go = Fluent.LinkButton($"Go to step {index + 1}", () => Choose(new RepairChoice(index, Failed: true)));
                go.Margin = new Thickness(-4, 2, 0, 0);
                body.Children.Add(go);
            }
        }

        var failed = run is { Succeeded: false, Stopped: false, StepsChanged: false } ? run.FailedStep : null;

        var title = run switch
        {
            null => "It hasn't run yet",
            { Stopped: true } => "You stopped the last run",
            { Succeeded: false } => "The last run didn't finish",
            { SkippedSteps.Count: > 0 } => "The last run skipped something",
            _ => "The last run finished",
        };

        if (run is null)
        {
            Say(entry.CanTestRun
                ? "Test run it to see what each step does."
                : "It needs to be reviewed and approved before it can run.");
        }
        else
        {
            var when = Fluent.Caption($"It ran {run.When}.");
            when.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(when);

            if (run.Problem is { } problem)
            {
                Say(problem);
            }

            if (run.StepsChanged)
            {
                Say("Its steps have changed since then. Run it again to see whether that fixed it.");
            }
            else if (run.Succeeded)
            {
                foreach (var skipped in run.SkippedSteps)
                {
                    Step(skipped, "didn't work, and is set to keep going");
                }

                Unchecked(run);
            }
        }

        if (entry.HealthNote is { Length: > 0 } note)
        {
            Say($"You reported: {note}");
        }

        if (run?.Transcript is { Length: > 0 } transcript)
        {
            var code = Fluent.CodeCard(transcript);
            code.MaxHeight = 220;
            body.Children.Add(new Expander
            {
                Header = "Technical details",
                Template = Fluent.ExpanderTemplate(Fluent.Code),
                Margin = new Thickness(-10, 16, 0, 0),
                Content = code,
            });
        }

        void Unchecked(RunReport finished)
        {
            var blind = finished.Steps
                .Where(s => s.Check is StepCheck.Unverified or StepCheck.PartlyVerified)
                .Where(s => !finished.SkippedSteps.Contains(s.StepIndex))
                .ToList();

            if (blind.Count == 0)
            {
                if (finished.SkippedSteps.Count == 0)
                {
                    Say("Every step was checked. If the result still isn't right, change its steps.");
                }

                return;
            }

            Say("Thirdkey can't tell whether these steps worked. If the result was wrong, start with them:");

            foreach (var step in blind)
            {
                var text = $"{step.StepIndex + 1}. {step.Summary}";

                if (canEdit)
                {
                    var go = Fluent.LinkButton(text, () => Choose(new RepairChoice(step.StepIndex)));
                    go.Margin = new Thickness(-4, 2, 0, 0);
                    body.Children.Add(go);
                }
                else
                {
                    Say(text);
                }
            }
        }

        var close = Fluent.TextButton("Close", window.Close);
        var buttons = new List<UIElement> { close };

        if (entry.CanTestRun)
        {
            buttons.Add(Fluent.IconButton(
                Fluent.Play, "Test run", () => Choose(new RepairChoice(null, TestRun: true)), null,
                "Run it now and watch each step"));
        }

        if (failed is { } at && canEdit)
        {
            buttons.Add(Fluent.Primary($"Go to step {at + 1}", Fluent.Edit, () => Choose(new RepairChoice(at, Failed: true))));
        }

        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = body,
        };

        scroller.Resources.Add(typeof(ScrollBar), Fluent.SlimScrollBar());

        var layout = new DockPanel { Margin = new Thickness(24) };
        var heading = Fluent.Heading(title);
        DockPanel.SetDock(heading, Dock.Top);
        layout.Children.Add(heading);
        var row = Fluent.Buttons([.. buttons]);
        DockPanel.SetDock(row, Dock.Bottom);
        layout.Children.Add(row);
        layout.Children.Add(scroller);

        window.Content = layout;
        window.Loaded += (_, _) => (row.Children[^1] as FrameworkElement)?.Focus();
        window.ShowDialog();
        return choice;
    }
}
