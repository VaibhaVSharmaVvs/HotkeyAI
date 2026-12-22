using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Thirdkey.Core.Diff;

namespace Thirdkey.Ui;

/// <summary>
/// What changed between two versions of a plan, and a button to accept it.
/// </summary>
/// <remarks>
/// The concept showed only the new plan. A new plan on its own is not reviewable: the question
/// worth answering is not "is this reasonable?" but "what did it change?", and those have very
/// different answers when a model has quietly dropped a step. Only the second one catches it.
/// <para>
/// Used for both directions this can happen, an edited plan being pasted in and an old version being
/// put back, because they are the same review with the arguments swapped. The words come first and
/// the exact text is one click behind them.
/// </para>
/// </remarks>
internal sealed class DiffWindow : Window
{
    private DiffWindow(
        string title,
        string before,
        string after,
        IReadOnlyList<string>? changes,
        string actionLabel,
        Func<string?> onAccept)
    {
        Title = title;
        Width = 920;
        Height = 720;
        Icon = TrayIcon.WindowIcon();
        Fluent.Chrome(this);
        Fluent.CloseOnEscape(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var diff = LineDiff.Between(before, after);
        var (added, removed) = LineDiff.Summarise(diff);

        var layout = new Grid { Margin = new Thickness(24) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        top.Children.Add(Fluent.Heading(title));

        var words = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };

        foreach (var change in changes ?? ["This version can't be described in words. Read the exact text below."])
        {
            var line = Fluent.Body(change);
            line.Margin = new Thickness(0, 0, 0, 4);
            words.Children.Add(line);
        }

        if (changes is { Count: 0 })
        {
            words.Children.Add(Fluent.Body("Nothing in it is different."));
        }

        var wordScroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 260,
            Content = words,
        };

        wordScroller.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Fluent.SlimScrollBar());
        top.Children.Add(wordScroller);
        Grid.SetRow(top, 0);
        layout.Children.Add(top);

        var lines = new StackPanel();

        foreach (var line in diff)
        {
            lines.Children.Add(Row(line));
        }

        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(8),
            Content = lines,
        };

        scroller.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar),
            Fluent.SlimScrollBar());

        var card = Fluent.Card(scroller);
        card.ClipToBounds = true;
        card.Visibility = changes is null ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetRow(card, 1);
        layout.Children.Add(card);

        if (changes is not null)
        {
            // A button rather than an expander: the text then fills the window and scrolls by itself.
            var show = $"Show the exact text (+{added} \u2212{removed} lines)";
            Button? exact = null;
            exact = Fluent.LinkButton(show, () =>
            {
                var open = card.Visibility != Visibility.Visible;
                var label = open ? "Hide the exact text" : show;
                card.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                ((TextBlock)exact!.Content).Text = label;
                System.Windows.Automation.AutomationProperties.SetName(exact, label);
            });
            exact.HorizontalAlignment = HorizontalAlignment.Left;
            exact.Margin = new Thickness(0, 8, 0, 0);
            top.Children.Add(exact);
        }

        var said = new TextBlock
        {
            Foreground = Palette.Danger,
            FontSize = Fluent.Type.Caption,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
        };

        var buttons = Fluent.Buttons(
            Fluent.TextButton("Cancel", Close),
            Fluent.Primary(actionLabel, Fluent.Tick, () =>
            {
                if (onAccept() is { } error)
                {
                    said.Text = error;
                    return;
                }

                DialogResult = true;
                Close();
            }));

        var footer = new StackPanel();
        footer.Children.Add(buttons);
        footer.Children.Add(said);
        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);

        Content = layout;
    }

    /// <summary>Show the diff; returns true if the user accepted it.</summary>
    /// <param name="owner">Window to centre on.</param>
    /// <param name="title">Caption.</param>
    /// <param name="before">The version being replaced.</param>
    /// <param name="after">The version being proposed.</param>
    /// <param name="changes">The changes in words, or null if they could not be worked out.</param>
    /// <param name="actionLabel">What the accept button says.</param>
    /// <param name="onAccept">Applies the change. Returns null on success, or the reason not to.</param>
    internal static bool Show(
        Window owner,
        string title,
        string before,
        string after,
        IReadOnlyList<string>? changes,
        string actionLabel,
        Func<string?> onAccept)
    {
        var window = new DiffWindow(title, before, after, changes, actionLabel, onAccept) { Owner = owner };
        return window.ShowDialog() == true;
    }

    private static Border Row(DiffLine line)
    {
        // A marker as well as a colour. Colour alone is unreadable to a good number of people, and
        // this is the screen where missing a removed line matters most.
        var (marker, ink, back) = line.Kind switch
        {
            DiffKind.Added => ("+", Palette.Text, (Brush)Palette.GoodFill),
            DiffKind.Removed => ("−", Palette.Text, Palette.DangerFill),
            _ => (" ", Palette.Muted, Brushes.Transparent),
        };

        var text = new TextBlock
        {
            Text = $"{marker} {line.Text}",
            Foreground = ink,
            FontFamily = Fluent.MonoFont,
            FontSize = Fluent.Type.Caption,
            TextWrapping = TextWrapping.Wrap,
        };

        return new Border
        {
            Background = back,
            CornerRadius = new CornerRadius(2),
            Padding = new Thickness(6, 1, 6, 1),
            Child = text,
        };
    }

}
