using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Thirdkey.Ui;

/// <summary>
/// Settings: whether Thirdkey starts with Windows, how many steps an automation may have, and which
/// folders hotkeys may use.
/// </summary>
/// <remarks>
/// Applies as you change it; there is no Save. The bounds are the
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

        layout.Children.Add(StartAtLogin(host));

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

        layout.Children.Add(Folders(window, host));

        var close = Fluent.TextButton("Close", window.Close);
        close.IsCancel = true;
        layout.Children.Add(Fluent.Buttons(close));

        window.Content = layout;
        window.Loaded += (_, _) => stepper.Box.Focus();
        window.ShowDialog();
    }

    /// <summary>The folders hotkeys can use besides the user's own, with a way to add and remove them.</summary>
    private static StackPanel Folders(Window window, IDashboardHost host)
    {
        var section = new StackPanel { Margin = new Thickness(0, 20, 0, 0) };
        section.Children.Add(Fluent.Section("Folders hotkeys can use"));

        var help = Fluent.Caption(
            "Hotkeys can open and list files in your user folder, and in any folder or drive you add here.");
        help.Margin = new Thickness(0, 4, 0, 8);
        section.Children.Add(help);

        var rows = new StackPanel();
        var scroller = new ScrollViewer
        {
            Content = rows,
            MaxHeight = 160,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
        };
        scroller.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Fluent.SlimScrollBar());
        section.Children.Add(scroller);

        var problem = Fluent.Caption("");
        problem.Foreground = Palette.Danger;
        problem.Margin = new Thickness(0, 0, 0, 8);
        problem.Visibility = Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetLiveSetting(
            problem, System.Windows.Automation.AutomationLiveSetting.Polite);
        section.Children.Add(problem);

        Button? add = null;

        void Run(Func<string?> change)
        {
            string? refusal;

            try
            {
                refusal = change();
            }
#pragma warning disable CA1031 // Shown under the list, never fatal.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                refusal = ex.Message;
            }

            problem.Text = refusal ?? "";
            problem.Visibility = refusal is null ? Visibility.Collapsed : Visibility.Visible;
            Fill();
        }

        void Fill()
        {
            rows.Children.Clear();

            foreach (var folder in host.AddedFolders())
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var remove = Fluent.GlyphButton(Fluent.Delete, $"Stop hotkeys using {folder}", () =>
                {
                    if (ConfirmRemove(window, folder))
                    {
                        Run(() => host.RemoveFolder(folder));
                        add!.Focus();
                    }
                });
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);

                row.Children.Add(new TextBlock
                {
                    Text = folder,
                    ToolTip = folder,
                    FontSize = Fluent.Type.Body,
                    Foreground = Palette.Text,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                });
                rows.Children.Add(row);
            }
        }

        add = Fluent.IconButton(Fluent.Add, "Add a folder or drive…", () => Run(() =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder or drive hotkeys can use" };
            return dialog.ShowDialog(window) == true ? host.AllowFolder(dialog.FolderName) : null;
        }));
        add.HorizontalAlignment = HorizontalAlignment.Left;
        section.Children.Add(add);

        Fill();
        return section;
    }

    private static bool ConfirmRemove(Window owner, string folder)
    {
        var agreed = false;
        Window? window = null;

        var remove = Fluent.TextButton("Remove", () =>
        {
            agreed = true;
            window!.Close();
        }, Palette.Danger);

        var keep = Fluent.TextButton("Cancel", () => window!.Close());
        keep.IsCancel = true;

        window = Fluent.QuestionDialog(
            owner,
            "Stop hotkeys using this folder?",
            Fluent.Body(
                $"Hotkeys that open or list files in {folder} will stop working. One that opens something there "
                + "with an app you chose keeps working until you edit it."),
            remove,
            keep);
        window.Loaded += (_, _) => keep.Focus();
        window.ShowDialog();
        return agreed;
    }

    private static StackPanel StartAtLogin(IDashboardHost host)
    {
        var said = Fluent.Caption("");
        said.Margin = new Thickness(0, 6, 0, 0);
        said.Foreground = Palette.Danger;
        said.Visibility = Visibility.Collapsed;

        System.Windows.Controls.Primitives.ToggleButton? toggle = null;
        toggle = Fluent.Switch(host.AutostartEnabled, on =>
        {
            // Also raised by putting the switch back below.
            if (on == host.AutostartEnabled)
            {
                return;
            }

            host.AutostartEnabled = on;

            // Read back rather than trusted: Windows can refuse.
            var took = host.AutostartEnabled == on;
            said.Text = took ? "" : "Windows didn't allow the change. The log has the details.";
            said.Visibility = took ? Visibility.Collapsed : Visibility.Visible;

            if (!took)
            {
                toggle!.IsChecked = !on;
            }
        });

        System.Windows.Automation.AutomationProperties.SetName(toggle, "Start at login");

        var row = new Grid { Margin = new Thickness(0, 20, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var text = new StackPanel();
        text.Children.Add(Fluent.Section("Start at login"));
        var help = Fluent.Caption("Hotkeys only work while Thirdkey is running.");
        help.Margin = new Thickness(0, 4, 16, 0);
        text.Children.Add(help);
        row.Children.Add(text);

        var control = Fluent.LabelledSwitch(toggle);
        Grid.SetColumn(control, 1);
        row.Children.Add(control);

        var section = new StackPanel();
        section.Children.Add(row);
        section.Children.Add(said);
        return section;
    }
}
