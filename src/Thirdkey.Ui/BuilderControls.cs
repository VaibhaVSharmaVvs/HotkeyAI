using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Thirdkey.Ui;

/// <summary>
/// A number box with − and + beside it, for seconds and for the step limit.
/// </summary>
/// <remarks>
/// It reports what was typed, normalised to a dot decimal separator, and leaves judging the
/// number to whoever receives it. The only bounds it applies are the ones it is given, which for
/// the step limit come from the host.
/// </remarks>
internal sealed class NumberStepper : StackPanel
{
    private readonly TextBox box;
    private readonly double step;
    private readonly double? min;
    private readonly double? max;
    private readonly int decimals;
    private bool writing;

    internal NumberStepper(
        string value,
        double step,
        int decimals,
        string? unit,
        string boxName,
        string decreaseName,
        string increaseName,
        double? min = null,
        double? max = null)
    {
        this.step = step;
        this.min = min;
        this.max = max;
        this.decimals = decimals;

        Orientation = Orientation.Horizontal;

        box = Fluent.Input(new TextBox
        {
            Text = value,
            Width = 64,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });

        AutomationProperties.SetName(box, boxName);

        var less = Fluent.GlyphButton(Fluent.Remove, decreaseName, () => Nudge(-1), Palette.Text);
        less.Margin = new Thickness(0, 0, 6, 0);
        var more = Fluent.GlyphButton(Fluent.Add, increaseName, () => Nudge(1), Palette.Text);
        more.Margin = new Thickness(6, 0, 0, 0);

        Children.Add(less);
        Children.Add(box);
        Children.Add(more);

        if (unit is not null)
        {
            Children.Add(new TextBlock
            {
                Text = unit,
                Foreground = Palette.Muted,
                FontSize = Fluent.Type.Body,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
            });
        }

        box.TextChanged += (_, _) =>
        {
            if (!writing)
            {
                Changed?.Invoke(Text);
            }
        };

        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Up)
            {
                Nudge(1);
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                Nudge(-1);
                e.Handled = true;
            }
        };

        box.LostKeyboardFocus += (_, _) =>
        {
            Clamp();
            Left?.Invoke();
        };
    }

    /// <summary>Raised on every edit, with <see cref="Text"/>.</summary>
    internal event Action<string>? Changed;

    /// <summary>Raised when the box loses focus, after any clamping.</summary>
    internal event Action? Left;

    /// <summary>The text, with a comma decimal separator turned into a dot.</summary>
    internal string Text => box.Text.Trim().Replace(',', '.');

    /// <summary>The box, for focus and error borders.</summary>
    internal TextBox Box => box;

    /// <summary>Show the box's border as in error, or back at rest.</summary>
    internal void SetError(bool error) => box.BorderBrush = error ? Palette.Danger : Fluent.InputStroke;

    /// <summary>Replace the value without raising <see cref="Changed"/>.</summary>
    internal void SetText(string text)
    {
        writing = true;
        box.Text = text;
        writing = false;
    }

    private void Nudge(int direction)
    {
        var current = double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : min ?? 0;

        // Snap to the step grid first, so 1.3 + 0.5 is 1.5 rather than 1.8.
        var next = direction > 0
            ? Math.Floor((current / step) + 1e-9) * step + step
            : Math.Ceiling((current / step) - 1e-9) * step - step;

        next = Math.Max(next, min ?? 0);

        if (max is { } top)
        {
            next = Math.Min(next, top);
        }

        box.Text = Format(next);
        box.CaretIndex = box.Text.Length;
    }

    private void Clamp()
    {
        if (min is null && max is null)
        {
            return;
        }

        // Not a number: left as typed for the owner to report. Clamping an empty box to the
        // minimum would quietly apply a value nobody chose.
        if (!double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return;
        }

        var clamped = Math.Clamp(value, min ?? double.MinValue, max ?? double.MaxValue);

        if (clamped != value || Format(clamped) != Text)
        {
            box.Text = Format(clamped);
        }
    }

    private string Format(double value) =>
        Math.Round(value, decimals).ToString(decimals == 0 ? "0" : "0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// Two or three mutually exclusive options on one track: one tab stop, arrows move the choice.
/// </summary>
internal sealed class Segmented : Border
{
    private readonly List<RadioButton> buttons = [];
    private readonly IReadOnlyList<BuilderChoice> choices;

    internal Segmented(IReadOnlyList<BuilderChoice> choices, string? value, string name)
    {
        this.choices = choices;

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var group = $"seg{Guid.NewGuid():N}";

        foreach (var choice in choices)
        {
            var button = new RadioButton
            {
                Content = choice.Label,
                GroupName = group,
                IsChecked = string.Equals(choice.Value, value, StringComparison.Ordinal),
                FontSize = Fluent.Type.Body,
                Padding = new Thickness(12, 6, 12, 6),
                Cursor = Cursors.Hand,
                Template = OptionTemplate(),
            };

            var picked = choice;
            button.Checked += (_, _) => Changed?.Invoke(picked.Value);
            button.PreviewKeyDown += (_, e) => OnKey(e);
            buttons.Add(button);
            row.Children.Add(button);
        }

        if (!buttons.Any(b => b.IsChecked == true) && buttons.Count > 0)
        {
            buttons[0].IsChecked = true;
        }

        Background = Palette.Selection;
        BorderBrush = Palette.Edge;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(2);
        HorizontalAlignment = HorizontalAlignment.Left;
        Child = row;

        KeyboardNavigation.SetTabNavigation(row, KeyboardNavigationMode.Once);
        KeyboardNavigation.SetDirectionalNavigation(row, KeyboardNavigationMode.None);
        AutomationProperties.SetName(this, name);
        AutomationProperties.SetName(row, name);
    }

    /// <summary>Raised with the chosen value.</summary>
    internal event Action<string>? Changed;

    /// <summary>The chosen option, or the first: where focus goes.</summary>
    internal Control FocusTarget => buttons.FirstOrDefault(b => b.IsChecked == true) ?? (Control)buttons[0];

    /// <summary>Choose a value without raising <see cref="Changed"/>.</summary>
    internal void Select(string value)
    {
        var handler = Changed;
        Changed = null;

        foreach (var (button, choice) in buttons.Zip(choices))
        {
            button.IsChecked = string.Equals(choice.Value, value, StringComparison.Ordinal);
        }

        Changed = handler;
    }

    private void OnKey(KeyEventArgs e)
    {
        var delta = e.Key switch
        {
            Key.Left or Key.Up => -1,
            Key.Right or Key.Down => 1,
            _ => 0,
        };

        if (delta == 0)
        {
            return;
        }

        e.Handled = true;
        var current = buttons.FindIndex(b => b.IsKeyboardFocused);
        var next = Math.Clamp(current + delta, 0, buttons.Count - 1);
        buttons[next].IsChecked = true;
        buttons[next].Focus();
    }

    private static ControlTemplate OptionTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "bg");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding(nameof(Control.Padding))
        {
            RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
        });

        var text = new FrameworkElementFactory(typeof(ContentPresenter), "text");
        border.AppendChild(text);

        var template = new ControlTemplate(typeof(RadioButton)) { VisualTree = border };

        var rest = new Setter(Control.ForegroundProperty, Palette.Soft);
        template.Triggers.Add(new Trigger { Property = ToggleButton.IsCheckedProperty, Value = false, Setters = { rest } });

        var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Border.BackgroundProperty, Palette.Accent, "bg"));
        on.Setters.Add(new Setter(Control.ForegroundProperty, Palette.OnAccent));
        template.Triggers.Add(on);

        var hover = new MultiTrigger();
        hover.Conditions.Add(new System.Windows.Condition(UIElement.IsMouseOverProperty, true));
        hover.Conditions.Add(new System.Windows.Condition(ToggleButton.IsCheckedProperty, false));
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.RaisedHover, "bg"));
        template.Triggers.Add(hover);

        var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focused.Setters.Add(new Setter(Border.BorderBrushProperty, Palette.Text, "bg"));
        template.Triggers.Add(focused);

        return template;
    }
}

/// <summary>A step's number in a circle, coloured by its state.</summary>
internal sealed class StepBadge : Border
{
    private readonly TextBlock number;

    internal StepBadge(int value)
    {
        number = new TextBlock
        {
            FontSize = Fluent.Type.Caption,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        Width = 20;
        Height = 20;
        CornerRadius = new CornerRadius(10);
        BorderThickness = new Thickness(1);
        VerticalAlignment = VerticalAlignment.Center;
        Child = number;
        Number = value;
        SetError(false);
    }

    /// <summary>The number shown.</summary>
    internal int Number
    {
        get => int.Parse(number.Text, CultureInfo.InvariantCulture);
        set => number.Text = value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Normal, or the danger state for a step with an error.</summary>
    internal void SetError(bool error)
    {
        Background = Palette.Selection;
        BorderBrush = error ? Palette.Danger : Brushes.Transparent;
        number.Foreground = error ? Palette.Danger : Palette.Text;
    }
}

/// <summary>Whether the app will be able to tell that a step worked. Nothing has run yet.</summary>
internal sealed class VerifyBadge : StackPanel
{
    private readonly TextBlock glyph;
    private readonly TextBlock text;

    internal VerifyBadge()
    {
        Orientation = Orientation.Horizontal;
        glyph = Fluent.Glyph(Fluent.Tick, 12, Palette.Muted);
        text = new TextBlock { FontSize = Fluent.Type.Caption, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        Children.Add(glyph);
        Children.Add(text);
        Show(StepCheck.NothingToCheck);
    }

    /// <summary>
    /// Show a step's check. Never green: that is for something that has been checked, and this is
    /// said before the step runs.
    /// </summary>
    internal void Show(StepCheck check)
    {
        (string? code, string? label, Brush ink, string? tip) = check switch
        {
            StepCheck.Verified => (Fluent.Tick, "Will be checked when it runs", Palette.Muted,
                "After this step runs, the app checks that it worked."),
            StepCheck.PartlyVerified => (Fluent.Tick, "Part of it will be checked when it runs", Palette.Muted,
                "The app checks part of this step after it runs, but not all of it."),
            StepCheck.Unverified => (Fluent.Info, "Can't be checked", Palette.Muted,
                "The app runs this step but can't tell whether it worked, because there is "
                + "nothing it can look at afterwards. Use Test to see for yourself."),
            _ => ((string?)null, (string?)null, (Brush)Palette.Muted, (string?)null),
        };

        Visibility = label is null ? Visibility.Collapsed : Visibility.Visible;
        glyph.Text = code ?? "";
        glyph.Foreground = ink;
        text.Text = label ?? "";
        text.Foreground = ink;
        ToolTip = tip;
        AutomationProperties.SetName(this, label ?? "");
        AutomationProperties.SetHelpText(this, tip ?? "");
    }
}

/// <summary>
/// A border that UI Automation sees as a group, so a step card can be named and navigated to.
/// </summary>
/// <remarks>
/// A plain <see cref="Border"/> has no automation peer at all, so its children would appear
/// loose in the tree with nothing saying which step they belong to.
/// </remarks>
internal class GroupBorder : Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new GroupPeer(this);

    private sealed class GroupPeer(FrameworkElement owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() =>
            AutomationControlType.Group;

        protected override string GetClassNameCore() => "StepCard";

        protected override bool IsControlElementCore() => true;
    }
}

/// <summary>Raising the live-region event WPF does not raise on its own.</summary>
internal static class Live
{
    /// <summary>Set the text and announce it.</summary>
    internal static void Say(TextBlock block, string text)
    {
        ArgumentNullException.ThrowIfNull(block);
        block.Text = text;

        var peer = UIElementAutomationPeer.FromElement(block)
            ?? UIElementAutomationPeer.CreatePeerForElement(block);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
