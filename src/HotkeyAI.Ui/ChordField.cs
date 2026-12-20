using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HotkeyAI.Core;
using HotkeyAI.Core.Dsl;

namespace HotkeyAI.Ui;

/// <summary>
/// A field you fill by pressing the combination, not by typing its name.
/// </summary>
/// <remarks>
/// This replaced a text box that asked for <c>CTRL+ALT+J</c> as a string, which was wrong in
/// three separate ways: it made the user spell a chord in a notation they had to guess, it
/// accepted combinations that do not exist, and it could not tell them the chord was already
/// taken until after the plan had been written and refused. Pressing the keys answers all three
/// at once — the notation is generated, an unmappable key never arrives, and availability is
/// checked on the keypress.
/// <para>
/// Every hotkey in the application is released while this listens, which is not optional. Windows
/// delivers a registered chord to the thread that registered it and never to the focused window,
/// so while the agent holds Ctrl+Alt+X, pressing it would run that automation instead of reaching
/// this control — leaving the field blind to precisely the combinations it most needs to warn
/// about. The suspension is scoped tightly: it starts when listening starts and is released on
/// capture, on Escape, and on losing focus, because a dashboard that quietly leaves every hotkey
/// dead is a worse bug than the one this fixes.
/// </para>
/// </remarks>
internal sealed class ChordField : Border
{
    private const string OptionalHelp = "Optional. Leave it unset and the plan can name one later.";
    private const string RequiredHelp = "Required. Choose Set hotkey, then press the keys together.";

    private readonly IDashboardHost host;
    private readonly string fileName;
    private readonly bool required;
    private readonly TextBlock display;
    private readonly TextBlock verdict;
    private readonly Button trigger;

    private IDisposable? suspension;
    private bool listening;

    /// <summary>Create the field.</summary>
    /// <param name="host">Where availability is asked.</param>
    /// <param name="fileName">
    /// The automation being edited, or empty for a new one. Passed to
    /// <see cref="IDashboardHost.CheckHotkey"/> so an automation's own hotkey is not reported as
    /// taken by itself.
    /// </param>
    /// <param name="required">Whether the idle help says a hotkey is required (the builder).</param>
    internal ChordField(IDashboardHost host, string fileName = "", bool required = false)
    {
        this.host = host;
        this.fileName = fileName;
        this.required = required;

        display = new TextBlock
        {
            Text = "None",
            FontFamily = new FontFamily("Consolas"),
            FontSize = 13,
            Foreground = Palette.Muted,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var cap = new Border
        {
            Background = Palette.Selection,
            BorderBrush = Palette.Edge,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 4, 10, 4),
            Child = display,
        };

        trigger = new Button
        {
            Content = "Set hotkey",
            Foreground = Palette.Accent,
            FontSize = 12.5,
            Padding = new Thickness(12, 6, 12, 6),
            Cursor = Cursors.Hand,
            Focusable = true,
            Template = Fluent.OutlineButtonTemplate(Palette.Accent),
        };

        trigger.Click += (_, _) => Listen();

        verdict = new TextBlock
        {
            Text = IdleHelp,
            Foreground = Palette.Muted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(cap);
        row.Children.Add(new Border { Width = 10 });
        row.Children.Add(trigger);

        var stack = new StackPanel();
        stack.Children.Add(row);
        stack.Children.Add(verdict);

        Child = stack;
        Background = Brushes.Transparent;

        // On the button, not on this Border.
        //
        // The first version made the Border focusable and moved keyboard focus to it when
        // listening began. A Border is a poor focus host: focus did not settle, LostKeyboardFocus
        // fired immediately, and Release ran before a single key arrived — which presented as a
        // field that said "hold the modifiers and press a key" while having already stopped
        // listening. The button is a real focusable control and already has focus from the click
        // that started this, so nothing needs moving.
        trigger.PreviewKeyDown += OnKey;
        trigger.LostKeyboardFocus += (_, _) => Release();
        UpdateName();
    }

    /// <summary>The captured combination, or null if the user has not set one.</summary>
    internal IReadOnlyList<KeyName>? Chord { get; private set; }

    /// <summary>The last availability answer for <see cref="Chord"/>, or null if none was asked.</summary>
    internal HotkeyAvailability? Availability { get; private set; }

    /// <summary>Whether every hotkey is suspended right now because this is listening.</summary>
    internal bool IsListening => listening;

    /// <summary>Raised when <see cref="Chord"/> changes because the user pressed a combination.</summary>
    internal event Action? Changed;

    /// <summary>The button, for focusing it from outside.</summary>
    internal Button Button => trigger;

    private string IdleHelp => required ? RequiredHelp : OptionalHelp;

    /// <summary>Forget the combination and stop listening. For clearing the form after a save.</summary>
    internal void Reset()
    {
        Release();
        Chord = null;
        Availability = null;
        display.Text = "None";
        display.Foreground = Palette.Muted;
        verdict.Text = IdleHelp;
        verdict.Foreground = Palette.Muted;
        trigger.Content = "Set hotkey";
        UpdateName();
    }

    /// <summary>
    /// Show a combination that was set elsewhere (an opened automation, or the builder handing
    /// its hotkey to the paste view), and say whether it is available.
    /// </summary>
    internal void SetChord(IReadOnlyList<KeyName>? keys)
    {
        Release();

        if (keys is not { Count: > 0 })
        {
            Reset();
            return;
        }

        Show(keys);
        trigger.Content = "Change";
        UpdateName();
    }

    /// <summary>Stop listening and give every hotkey back. Safe to call when not listening.</summary>
    internal void StopListening() => Release();

    private void Listen()
    {
        if (listening)
        {
            return;
        }

        listening = true;
        suspension = host.SuspendHotkeys();

        trigger.Content = "Listening…";
        display.Text = "Press now";
        display.Foreground = Palette.Accent;
        verdict.Text = "Hold Ctrl, Alt, Shift or Win and press a key. Esc stops listening.";
        verdict.Foreground = Palette.Muted;

        // Usually already focused, since a click is what got here — but not when the button is
        // invoked through UI Automation, which is also how this gets tested.
        trigger.Focus();
    }

    private void Release()
    {
        if (!listening)
        {
            return;
        }

        listening = false;
        suspension?.Dispose();
        suspension = null;
        trigger.Content = Chord is null ? "Set hotkey" : "Change";

        if (Chord is null)
        {
            display.Text = "None";
            display.Foreground = Palette.Muted;
            verdict.Text = IdleHelp;
            verdict.Foreground = Palette.Muted;
        }
        else if (Availability is { } known)
        {
            // Listening replaced the verdict with instructions; put the answer back.
            display.Text = PlanRenderer.DescribeTrigger(new HotkeyAI.Core.Dsl.Trigger { Keys = Chord });
            ShowVerdict(known);
        }

        UpdateName();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!listening)
        {
            return;
        }

        // Always handled while listening. Otherwise Tab moves focus and Space presses the button,
        // and neither can then be captured as part of a combination.
        e.Handled = true;

        if (KeyCapture.IsCancel(e))
        {
            Release();
            return;
        }

        if (KeyCapture.Read(e) is not { } chord)
        {
            if (!KeyCapture.IsModifier(e))
            {
                // A real key the DSL has no name for (F13, a media key). Ignoring it silently
                // looked like the field had stopped working.
                verdict.Text = "That key can't be used in a hotkey. Try a letter, a number or F1–F12.";
                verdict.Foreground = Palette.Warning;
                return;
            }

            // Modifiers only so far. Showing them keeps the field responsive while the user is
            // still reaching for the third key.
            display.Text = Describe(Held());
            display.Foreground = Palette.Accent;
            return;
        }

        // Kept either way. A taken combination is still what the user asked for — the paste view
        // keeps it for the prompt, and the builder refuses to save it rather than to hold it.
        Show(chord);
        Release();
        Changed?.Invoke();
    }

    private void Show(IReadOnlyList<KeyName> chord)
    {
        display.Text = PlanRenderer.DescribeTrigger(new HotkeyAI.Core.Dsl.Trigger { Keys = chord });

        // Checked here rather than on save. The file name being edited is passed, so its own
        // current hotkey reads as available; an empty name matches no automation.
        HotkeyAvailability availability;

        try
        {
            availability = host.CheckHotkey(fileName, chord);
        }
#pragma warning disable CA1031 // A failed probe must read as unknown, not take the window down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            availability = new HotkeyAvailability(false, $"Could not check this hotkey: {ex.Message}");
        }

        Chord = chord;
        Availability = availability;
        ShowVerdict(availability);
    }

    private void ShowVerdict(HotkeyAvailability availability)
    {
        verdict.Text = availability.Message;
        verdict.Foreground = availability.CanBind ? Palette.Good : Palette.Danger;
        display.Foreground = availability.CanBind ? Palette.Text : Palette.Danger;
    }

    /// <summary>Keep the button's accessible name saying what is set, not just "Change".</summary>
    private void UpdateName()
    {
        var current = Chord is { Count: > 0 } keys
            ? PlanRenderer.DescribeTrigger(new HotkeyAI.Core.Dsl.Trigger { Keys = keys })
            : "none";

        System.Windows.Automation.AutomationProperties.SetName(
            trigger, listening ? "Hotkey: listening" : $"Hotkey: {current}. {trigger.Content}");
        System.Windows.Automation.AutomationProperties.SetHelpText(trigger, verdict.Text);
    }

    private static List<KeyName> Held()
    {
        var held = new List<KeyName>();

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            held.Add(KeyName.Ctrl);
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            held.Add(KeyName.Alt);
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            held.Add(KeyName.Shift);
        }

        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin))
        {
            held.Add(KeyName.Win);
        }

        return held;
    }

    private static string Describe(List<KeyName> chord) =>
        chord.Count == 0 ? "Press now" : PlanRenderer.DescribeTrigger(new HotkeyAI.Core.Dsl.Trigger { Keys = chord });
}
