using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Thirdkey.Ui;

/// <summary>
/// Settings: for now, the maximum number of steps an automation built in the builder may have.
/// </summary>
/// <remarks>
/// Applies as you change it, like the Start at login switch; there is no Save. The bounds are the
/// host's, and the host refuses anything outside them, so the dialog only clamps to what it was
/// told.
/// </remarks>
internal static class SettingsDialog
{
    internal static void Show(Window owner, IDashboardHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        StepLimit limit;

        try
        {
            limit = host.GetStepLimit();
        }
#pragma warning disable CA1031 // Reported in the dialog rather than taking the dashboard down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            UiThread.Report?.Invoke($"Settings: could not read the step limit: {ex.Message}");
            limit = new StepLimit(10, 1, 50, 10);
        }

        var window = Fluent.Dialog(owner, "Settings", 480, 300);
        window.SizeToContent = SizeToContent.Height;
        window.ResizeMode = ResizeMode.NoResize;

        var layout = new StackPanel { Margin = new Thickness(24) };
        layout.Children.Add(Fluent.Heading("Settings"));

        layout.Children.Add(new TextBlock
        {
            Text = "Builder",
            FontSize = Fluent.Type.Body,
            FontWeight = FontWeights.SemiBold,
            Foreground = Palette.Text,
            Margin = new Thickness(0, 20, 0, 8),
        });

        layout.Children.Add(new TextBlock
        {
            Text = "Maximum steps per automation",
            FontSize = Fluent.Type.Body,
            Foreground = Palette.Text,
            Margin = new Thickness(0, 0, 0, 8),
        });

        var stepper = new NumberStepper(
            limit.Value.ToString(CultureInfo.InvariantCulture),
            step: 1,
            decimals: 0,
            unit: null,
            boxName: "Maximum steps per automation",
            decreaseName: "Fewer steps",
            increaseName: "More steps",
            min: limit.Min,
            max: limit.Max);

        layout.Children.Add(stepper);

        var help = Fluent.Caption(
            "New automations can have up to this many steps. Lowering it never stops an existing "
            + "automation from running.");
        help.Margin = new Thickness(0, 8, 0, 0);
        layout.Children.Add(help);

        var error = new TextBlock
        {
            FontSize = 12,
            Foreground = Palette.Danger,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
            Visibility = Visibility.Collapsed,
        };

        layout.Children.Add(error);

        void Apply(string text)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                || value < limit.Min || value > limit.Max)
            {
                error.Text = $"Choose a number from {limit.Min} to {limit.Max}.";
                error.Visibility = Visibility.Visible;
                stepper.SetError(true);
                return;
            }

            string? refusal;

            try
            {
                refusal = host.SetMaxSteps(value);
            }
#pragma warning disable CA1031 // Shown under the field, never fatal.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                refusal = ex.Message;
            }

            error.Text = refusal ?? "";
            error.Visibility = refusal is null ? Visibility.Collapsed : Visibility.Visible;
            stepper.SetError(refusal is not null);
        }

        stepper.Changed += Apply;
        stepper.Left += () => Apply(stepper.Text);

        var close = Fluent.TextButton("Close", window.Close);
        close.IsCancel = true;
        layout.Children.Add(Fluent.Buttons(close));

        window.Content = layout;
        window.Loaded += (_, _) => stepper.Box.Focus();
        window.ShowDialog();
    }
}
