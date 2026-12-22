using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Thirdkey.Ui;

/// <summary>Choose a ready-made automation to start from.</summary>
internal static class ExamplesDialog
{
    /// <summary>The example chosen, or null if the dialog was closed.</summary>
    internal static BuilderExample? Show(Window owner, IReadOnlyList<BuilderExample> examples)
    {
        BuilderExample? chosen = null;

        var window = Fluent.Dialog(owner, "Start from an example", 520, 300);
        window.SizeToContent = SizeToContent.Height;
        window.ResizeMode = ResizeMode.NoResize;

        var layout = new StackPanel { Margin = new Thickness(24) };
        layout.Children.Add(Fluent.Heading("Start from an example"));

        var help = Fluent.Caption("It opens as a new automation. You choose the hotkey and change anything you like before you save.");
        help.Margin = new Thickness(0, 8, 0, 16);
        layout.Children.Add(help);

        // Room for the focus outline, which the scroller would otherwise clip.
        var list = new StackPanel { Margin = new Thickness(2) };

        foreach (var example in examples)
        {
            list.Children.Add(Row(example, () =>
            {
                chosen = example;
                window.Close();
            }));
        }

        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 460,
            Content = list,
            Focusable = false,
        };

        scroller.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Fluent.SlimScrollBar());
        layout.Children.Add(scroller);

        var close = Fluent.TextButton("Cancel", window.Close);
        close.IsCancel = true;
        layout.Children.Add(Fluent.Buttons(close));

        window.Content = layout;
        window.Loaded += (_, _) => (list.Children.OfType<Button>().FirstOrDefault() ?? close).Focus();
        window.ShowDialog();
        return chosen;
    }

    private static Button Row(BuilderExample example, Action onClick)
    {
        var text = new StackPanel();
        text.Children.Add(Fluent.Section(example.Draft.Name));
        var description = Fluent.Caption(example.Description);
        description.Margin = new Thickness(0, 2, 0, 0);
        text.Children.Add(description);

        var button = Fluent.TextButton(example.Draft.Name, onClick);
        button.Content = text;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Padding = new Thickness(14, 10, 14, 10);
        button.Margin = new Thickness(0, 0, 8, 8);
        button.Cursor = Cursors.Hand;
        AutomationProperties.SetName(button, $"{example.Draft.Name}. {example.Description}");
        return button;
    }
}
