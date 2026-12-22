using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Thirdkey.Ui;

/// <summary>What every step card needs from the builder, fetched from the host once per visit.</summary>
/// <param name="Groups">The action catalog, grouped as the host returns it.</param>
/// <param name="Apps">The apps the App field can offer.</param>
/// <param name="Roots">Allowed folders, for starting file and folder dialogs.</param>
/// <param name="FindApps">Looks for more apps on this PC.</param>
/// <param name="BrowseApp">Offers a program file the user chose.</param>
/// <param name="FolderToAllow">The folder to offer for a path hotkeys can't use yet, or null.</param>
/// <param name="AllowFolder">Lets hotkeys use a folder. Null, or why not.</param>
internal sealed record BuilderContext(
    IReadOnlyList<BuilderActionGroup> Groups,
    IReadOnlyList<BuilderApp> Apps,
    IReadOnlyList<string> Roots,
    Func<Task<IReadOnlyList<BuilderApp>>> FindApps,
    Func<string, BrowsedApp> BrowseApp,
    Func<string, FolderOffer?> FolderToAllow,
    Func<string, string?> AllowFolder)
{
    /// <summary>Apps found or browsed to since the builder opened, shared by every step.</summary>
    private readonly Dictionary<string, BuilderApp> found = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every app any step can offer. Ones already offered come first and are not repeated.</summary>
    internal IEnumerable<BuilderApp> AllApps =>
        Apps.Concat(found.Values
            .Where(f => Apps.All(a => !string.Equals(a.Name, f.Name, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(f => f.DisplayName, StringComparer.OrdinalIgnoreCase));

    /// <summary>The app with this name, or null.</summary>
    internal BuilderApp? App(string? name) =>
        AllApps.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Remember apps so that every step can offer them.</summary>
    internal void Remember(IEnumerable<BuilderApp> more)
    {
        foreach (var app in more)
        {
            found[app.Name] = app;
        }
    }

    /// <summary>The known app this found one stands in for, because the known one would be refused.</summary>
    internal bool IsReplaced(BuilderApp app) =>
        found.Values.Any(f => string.Equals(f.Replaces, app.Name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The action with this id, or null.</summary>
    internal BuilderAction? Find(string? id) =>
        id is null ? null : Groups.SelectMany(g => g.Actions).FirstOrDefault(a => a.Id == id);
}

/// <summary>
/// One step of an automation: pick an action, fill its fields.
/// </summary>
/// <remarks>
/// Renders the fields the host's catalog describes and reports what was typed. It never judges a
/// value: every error it shows was placed on it by the builder from the host's preview.
/// </remarks>
internal sealed class StepCard : GroupBorder
{
    private readonly BuilderContext context;
    private readonly StepBadge badge = new(1);
    private readonly VerifyBadge verify = new();
    private readonly StackPanel fields = new();
    private readonly StackPanel cardError = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
    private readonly TextBlock cardErrorText = ErrorText();
    private readonly Dictionary<string, FieldSlot> slots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> stash = new(StringComparer.Ordinal);
    private readonly HashSet<string> touchedFields = new(StringComparer.Ordinal);
    private readonly Button up;
    private readonly Button down;
    private readonly Button remove;
    private readonly StackPanel moveButtons;
    private readonly Expander? more;
    private readonly Segmented? onFail;
    private readonly SearchDropdown? picker;
    private readonly TextBlock? advancedBody;

    /// <summary>Checkboxes that can only be on for an app whose window can be told apart.</summary>
    private readonly List<(string Field, CheckBox Box)> perApp = [];

    /// <summary>The ones this card switched off for the chosen app, to switch back on for another.</summary>
    private readonly HashSet<string> switchedOff = new(StringComparer.Ordinal);

    private Dictionary<string, string> values;
    private string? actionId;
    private bool keepGoing;
    private string? advancedJson;
    private string summary = "";
    private int position;
    private int total;

    internal StepCard(BuilderContext context, BuilderStep step)
    {
        this.context = context;
        actionId = step.ActionId;
        values = new Dictionary<string, string>(step.Values ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        keepGoing = step.KeepGoingOnError;
        advancedJson = step.AdvancedJson;

        Background = Palette.Raised;
        BorderBrush = Palette.Edge;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(12, 10, 12, 12);
        Margin = new Thickness(0, 0, 0, 8);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Built in tab order, positioned by Grid: picker, fields, "If this step fails", then ↑ ↓ ✕ last — so Tab
        // goes from the action straight to its fields even though the buttons sit top right.
        Grip = new Border
        {
            Width = 24,
            Height = 32,
            Background = Brushes.Transparent,
            Cursor = Cursors.SizeAll,
            Child = Fluent.Glyph(Fluent.Gripper, 14, Palette.Muted),
            ToolTip = "Drag to reorder",
        };

        ((TextBlock)Grip.Child).HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumn(Grip, 0);
        grid.Children.Add(Grip);

        Grid.SetColumn(badge, 2);
        grid.Children.Add(badge);

        if (IsAdvanced)
        {
            var title = new TextBlock
            {
                Text = "Advanced step",
                FontSize = Fluent.Type.Body,
                FontWeight = FontWeights.Medium,
                Foreground = Palette.Text,
                VerticalAlignment = VerticalAlignment.Center,
            };

            Grid.SetColumn(title, 4);
            grid.Children.Add(title);

            advancedBody = new TextBlock();
            BuildAdvanced();
        }
        else
        {
            picker = new SearchDropdown(
                ActionItems(context), "Choose an action", searchable: true, "Search actions", "actions");

            picker.SelectedValue = actionId;
            picker.Chosen += item => ChangeAction(item.Value);
            picker.Closed += () =>
            {
                PickerTouched = true;
                Touched?.Invoke(this);
            };

            Grid.SetColumn(picker, 4);
            grid.Children.Add(picker);
            BuildFields();
        }

        cardError.Margin = new Thickness(0, 8, 0, 0);
        cardError.Children.Add(Fluent.Glyph(Fluent.Error, 12, Palette.Danger));
        cardError.Children.Add(cardErrorText);
        Grid.SetRow(cardError, 1);
        Grid.SetColumn(cardError, 4);
        Grid.SetColumnSpan(cardError, 2);
        grid.Children.Add(cardError);

        fields.Margin = new Thickness(0, 4, 0, 0);
        Grid.SetRow(fields, 2);
        Grid.SetColumn(fields, 4);
        Grid.SetColumnSpan(fields, 2);
        grid.Children.Add(fields);

        verify.Margin = new Thickness(0, 10, 0, 0);
        verify.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetRow(verify, 3);
        Grid.SetColumn(verify, 4);
        grid.Children.Add(verify);

        if (!IsAdvanced)
        {
            onFail = new Segmented(
                [new("stop", "Stop the automation"), new("continue", "Keep going")],
                keepGoing ? "continue" : "stop",
                "If this step fails");

            onFail.Changed += v =>
            {
                keepGoing = v == "continue";
                Changed?.Invoke();
            };

            var failPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            failPanel.Children.Add(onFail);
            failPanel.Children.Add(Help("Stop is safest: later steps often depend on this one."));

            more = new Expander
            {
                Header = "If this step fails",
                Content = failPanel,
                Template = Fluent.ExpanderTemplate(Fluent.ChevronDown),
                Margin = new Thickness(-10, 6, 0, 0),
                // A non-default setting is never hidden behind a collapsed section.
                IsExpanded = keepGoing,
            };

            Grid.SetRow(more, 4);
            Grid.SetColumn(more, 4);
            Grid.SetColumnSpan(more, 2);
            grid.Children.Add(more);
        }

        up = Fluent.GlyphButton(Fluent.Up, "Move step up", () => MoveRequested?.Invoke(this, -1));
        down = Fluent.GlyphButton(Fluent.Down, "Move step down", () => MoveRequested?.Invoke(this, 1));
        remove = Fluent.GlyphButton(Fluent.Cross, "Remove step", () => RemoveRequested?.Invoke(this));

        moveButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
            Opacity = 0.45,
        };

        moveButtons.Children.Add(up);
        moveButtons.Children.Add(down);
        moveButtons.Children.Add(remove);
        Grid.SetColumn(moveButtons, 5);
        grid.Children.Add(moveButtons);

        // Opacity, not visibility: they stay in the tab order and the automation tree.
        void Dim() => moveButtons.Opacity = IsMouseOver || IsKeyboardFocusWithin ? 1 : 0.45;
        MouseEnter += (_, _) => Dim();
        MouseLeave += (_, _) => Dim();
        IsKeyboardFocusWithinChanged += (_, _) => Dim();

        PreviewKeyDown += (_, e) =>
        {
            var alt = Keyboard.Modifiers == (ModifierKeys.Alt | ModifierKeys.Shift);
            var key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (alt && key is Key.Up or Key.Down)
            {
                e.Handled = true;
                MoveRequested?.Invoke(this, key == Key.Up ? -1 : 1);
            }
        };

        Child = grid;
    }

    /// <summary>Any value changed.</summary>
    internal event Action? Changed;

    /// <summary>The user asked to move this card by one place.</summary>
    internal event Action<StepCard, int>? MoveRequested;

    /// <summary>The user asked to remove this card.</summary>
    internal event Action<StepCard>? RemoveRequested;

    /// <summary>A field or the picker was visited, so its errors may now show.</summary>
    internal event Action<StepCard>? Touched;

    /// <summary>The drag handle.</summary>
    internal Border Grip { get; }

    /// <summary>True for a step the form shows as JSON.</summary>
    internal bool IsAdvanced => actionId is null && advancedJson is not null;

    /// <summary>Whether the action picker has been opened and closed at least once.</summary>
    internal bool PickerTouched { get; private set; }

    /// <summary>Whether this field has lost focus at least once.</summary>
    internal bool IsTouched(string field) => touchedFields.Contains(field);

    /// <summary>Whether anything on the card has been visited.</summary>
    internal bool AnyTouched => PickerTouched || touchedFields.Count > 0;

    /// <summary>Whether an action has been chosen (or this is an Advanced step).</summary>
    internal bool HasAction => actionId is not null || IsAdvanced;

    /// <summary>The card's summary from the last preview, for the undo strip.</summary>
    internal string Summary => summary;

    /// <summary>The chosen action's title, or null.</summary>
    internal string? ActionTitle => IsAdvanced ? "Advanced step" : context.Find(actionId)?.Title;

    /// <summary>What the host needs: the step as the form holds it.</summary>
    internal BuilderStep ToStep() =>
        new(actionId, new Dictionary<string, string>(values, StringComparer.Ordinal), keepGoing, advancedJson);

    /// <summary>Renumber, and enable ↑ ↓ for the card's place in the list.</summary>
    internal void SetPosition(int index, int count)
    {
        position = index;
        total = count;
        badge.Number = index + 1;
        up.IsEnabled = index > 0;
        down.IsEnabled = index < count - 1;
        UpdateName();
    }

    /// <summary>Show what the preview says about this step.</summary>
    internal void ApplyPreview(StepPreview? preview)
    {
        summary = preview?.Summary ?? "";
        verify.Show(preview?.Check ?? StepCheck.NothingToCheck);

        if (advancedBody is not null && !editingJson)
        {
            advancedBody.Text = summary.Length > 0 ? summary : advancedJson ?? "";
        }

        UpdateName();
    }

    /// <summary>Clear every error shown on the card.</summary>
    internal void ClearErrors()
    {
        cardError.Visibility = Visibility.Collapsed;
        picker?.SetError(false);
        badge.SetError(false);

        foreach (var slot in slots.Values)
        {
            slot.Error.Visibility = Visibility.Collapsed;
            slot.SetError(false);
        }

        AutomationProperties.SetHelpText(this, "");
    }

    /// <summary>Whether the card has a field by this name.</summary>
    internal bool HasField(string name) => slots.ContainsKey(name);

    /// <summary>Show an error under a field.</summary>
    internal void ShowFieldError(string field, string message)
    {
        var slot = slots[field];
        slot.ErrorText.Text = message;
        slot.Error.Visibility = Visibility.Visible;
        slot.SetError(true);
        badge.SetError(true);
        SetFirstError(message);
    }

    /// <summary>Show an error for the whole step, under its header.</summary>
    internal void ShowCardError(string message)
    {
        cardErrorText.Text = cardError.Visibility == Visibility.Visible
            ? $"{cardErrorText.Text}{Environment.NewLine}{message}"
            : message;

        cardError.Visibility = Visibility.Visible;
        picker?.SetError(true);
        badge.SetError(true);
        SetFirstError(message);
    }

    /// <summary>Where focus goes for an error on this field, or on the card when null.</summary>
    internal FrameworkElement FocusTargetFor(string? field) =>
        field is not null && slots.TryGetValue(field, out var slot)
            ? slot.Focus
            : (FrameworkElement?)picker?.Field ?? remove;

    /// <summary>The control focus should land on to work with this card: its picker.</summary>
    internal FrameworkElement FirstControl => (FrameworkElement?)picker?.Field ?? remove;

    /// <summary>Open the action picker, as adding a step does.</summary>
    internal void OpenPicker() => picker?.Open();

    private bool editingJson;

    private void SetFirstError(string message)
    {
        if (string.IsNullOrEmpty(AutomationProperties.GetHelpText(this)))
        {
            AutomationProperties.SetHelpText(this, message);
        }
    }

    private void UpdateName()
    {
        var action = ActionTitle ?? "no action chosen";
        var text = summary.Length > 0 && !IsAdvanced ? $"{action}, {summary}" : action;
        AutomationProperties.SetName(this, $"Step {position + 1} of {total}: {text}");

        if (picker is not null)
        {
            AutomationProperties.SetName(
                picker.Field, $"Action for step {position + 1}: {ActionTitle ?? "none chosen"}");
        }

        AutomationProperties.SetName(Grip, $"Drag to reorder step {position + 1}");
    }

    private static List<DropdownItem> ActionItems(BuilderContext context) =>
    [
        .. context.Groups.SelectMany(g => g.Actions.Select(a =>
            new DropdownItem(a.Id, a.Title, a.Description, g.Name, Keywords: SearchWords(context, a)))),
    ];

    /// <summary>What else an action is found by: its own words, and the apps and options it offers.</summary>
    private static List<string> SearchWords(BuilderContext context, BuilderAction action) =>
    [
        .. action.Keywords,
        .. action.Fields
            .Where(f => f.Kind == BuilderFieldKind.App)
            .SelectMany(f => context.AllApps.Where(a => CanUse(f, a)))
            .Select(a => a.DisplayName),
        .. action.Fields.SelectMany(f => f.Choices).Select(c => c.Label),
    ];

    private static bool CanUse(BuilderField field, BuilderApp app) =>
        (!field.NeedsTargetableApp || app.CanTarget) && (!field.NeedsPathApp || app.TakesPath);

    /// <summary>
    /// Switch to another action: keep values for fields of the same name and kind, clear the rest.
    /// </summary>
    /// <remarks>
    /// Values are also kept per action for the life of the card, so choosing the old action again
    /// brings its values back. That is the undo for a mis-pick, without a confirm dialog.
    /// </remarks>
    private void ChangeAction(string id)
    {
        if (id == actionId)
        {
            return;
        }

        var old = context.Find(actionId);
        var next = context.Find(id);

        if (actionId is not null)
        {
            stash[actionId] = new Dictionary<string, string>(values, StringComparer.Ordinal);
        }

        if (stash.TryGetValue(id, out var saved))
        {
            values = new Dictionary<string, string>(saved, StringComparer.Ordinal);
        }
        else
        {
            var kept = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var field in next?.Fields ?? [])
            {
                var before = old?.Fields.FirstOrDefault(f => f.Name == field.Name && f.Kind == field.Kind);

                if (before is not null && values.TryGetValue(field.Name, out var value))
                {
                    kept[field.Name] = value;
                }
            }

            values = kept;
        }

        actionId = id;

        if (picker is not null)
        {
            picker.SelectedValue = id;
        }

        touchedFields.Clear();
        BuildFields();
        UpdateName();
        Changed?.Invoke();
    }

    private string? ValueOf(BuilderField field) =>
        values.TryGetValue(field.Name, out var value) ? value : field.DefaultValue;

    private void Set(string name, string value)
    {
        values[name] = value;
        Changed?.Invoke();
    }

    private void Visited(string name)
    {
        touchedFields.Add(name);
        Touched?.Invoke(this);
    }

    private void BuildFields()
    {
        fields.Children.Clear();
        slots.Clear();
        perApp.Clear();

        var action = context.Find(actionId);

        if (action is null)
        {
            return;
        }

        if (action.Fields.Count == 0)
        {
            fields.Children.Add(new TextBlock
            {
                Text = "Nothing else to choose.",
                FontSize = 12,
                Foreground = Palette.Muted,
                Margin = new Thickness(0, 8, 0, 0),
            });

            return;
        }

        foreach (var field in action.Fields)
        {
            fields.Children.Add(BuildField(field));
        }
    }

    private StackPanel BuildField(BuilderField field)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var name = $"{field.Label}, step {position + 1}";
        var error = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        var errorText = ErrorText();
        error.Children.Add(Fluent.Glyph(Fluent.Error, 12, Palette.Danger));
        error.Children.Add(errorText);

        FrameworkElement focus;
        Action<bool> setError;
        TextBlock? label = null;

        if (field.Kind != BuilderFieldKind.Bool)
        {
            label = Label(field.Label);
            panel.Children.Add(label);
        }

        switch (field.Kind)
        {
            case BuilderFieldKind.App:
            {
                SearchDropdown? dropdown = null;
                dropdown = new SearchDropdown(
                    AppOptions(field), "Choose an app", searchable: true, "Search apps", "apps",
                    footerText: "Browse for an app…",
                    onFooter: () => BrowseApp(field, dropdown!));
                dropdown.SelectedValue = ValueOf(field);
                AutomationProperties.SetName(dropdown.Field, name);

                var missing = new MissingApp();

                void ShowMissing() =>
                    missing.Show(context.App(dropdown.SelectedValue) is { IsInstalled: false } app ? app.DisplayName : null);

                dropdown.Chosen += item =>
                {
                    Set(field.Name, item.Value);
                    ShowMissing();
                    AllowForApp(context.App(item.Value));
                };

                dropdown.Opened += () => FindApps(field, dropdown);
                dropdown.Closed += () => Visited(field.Name);
                panel.Children.Add(dropdown);
                panel.Children.Add(missing);
                ShowMissing();
                focus = dropdown.Field;
                setError = dropdown.SetError;
                break;
            }

            case BuilderFieldKind.Folder:
            case BuilderFieldKind.File:
            case BuilderFieldKind.Path:
            {
                var box = Fluent.Input(new TextBox { Text = ValueOf(field) ?? "" });
                box.ToolTip = box.Text.Length > 0 ? box.Text : null;
                AutomationProperties.SetName(box, name);
                var allow = new StackPanel { Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
                var offeredFor = "";

                // On leaving the box and after Browse, not on every key: it looks at the disk.
                void Offer()
                {
                    if (box.Text.Trim() != offeredFor)
                    {
                        offeredFor = box.Text.Trim();
                        OfferFolder(allow, offeredFor, box);
                    }
                }

                box.TextChanged += (_, _) =>
                {
                    box.ToolTip = box.Text.Length > 0 ? box.Text : null;
                    allow.Visibility = Visibility.Collapsed;
                    offeredFor = "";
                    Set(field.Name, box.Text.Trim());
                };
                box.LostKeyboardFocus += (_, _) =>
                {
                    Offer();
                    Visited(field.Name);
                };

                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(box);

                var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };

                if (field.Kind is BuilderFieldKind.Folder or BuilderFieldKind.Path)
                {
                    var browse = Fluent.IconButton(
                        Fluent.Folder, field.Kind == BuilderFieldKind.Path ? "Choose folder…" : "Browse…",
                        () =>
                        {
                            BrowseFolder(box);
                            Offer();
                        }, null, "Choose a folder");
                    AutomationProperties.SetName(browse, $"Browse for a folder, step {position + 1}");
                    buttons.Children.Add(browse);
                }

                if (field.Kind is BuilderFieldKind.File or BuilderFieldKind.Path)
                {
                    var browse = Fluent.IconButton(
                        Fluent.Document, field.Kind == BuilderFieldKind.Path ? "Choose file…" : "Browse…",
                        () =>
                        {
                            BrowseFile(box, field.IsPicture);
                            Offer();
                        }, null, "Choose a file");
                    AutomationProperties.SetName(browse, $"Browse for a file, step {position + 1}");
                    buttons.Children.Add(browse);
                }

                Grid.SetColumn(buttons, 1);
                row.Children.Add(buttons);
                panel.Children.Add(row);
                panel.Children.Add(allow);
                Offer();
                focus = box;
                setError = e => box.BorderBrush = e ? Palette.Danger : Fluent.InputStroke;
                break;
            }

            case BuilderFieldKind.Url:
            {
                var box = Fluent.Input(new TextBox { Text = ValueOf(field) ?? "" });
                AutomationProperties.SetName(box, name);
                var added = Help("Added https:// at the start.");
                added.Visibility = Visibility.Collapsed;

                box.TextChanged += (_, _) => Set(field.Name, box.Text.Trim());
                box.LostKeyboardFocus += (_, _) =>
                {
                    // Convenience only: whether the address is acceptable is the host's call.
                    var text = box.Text.Trim();

                    if (text.Length > 0 && !text.Contains("://", StringComparison.Ordinal))
                    {
                        box.Text = $"https://{text}";
                        added.Visibility = Visibility.Visible;
                    }

                    Visited(field.Name);
                };

                panel.Children.Add(box);
                panel.Children.Add(added);
                focus = box;
                setError = e => box.BorderBrush = e ? Palette.Danger : Fluent.InputStroke;
                break;
            }

            case BuilderFieldKind.Text:
            {
                // The snippet is the one long text; everything else is a line.
                var multi = field.Name == "text";
                var box = Fluent.Input(new TextBox
                {
                    Text = ValueOf(field) ?? "",
                    AcceptsReturn = multi,
                    TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    MinLines = multi ? 2 : 1,
                    MaxLines = multi ? 6 : 1,
                    VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
                });

                AutomationProperties.SetName(box, name);

                // Verbatim: text fields are not trimmed.
                box.TextChanged += (_, _) => Set(field.Name, box.Text);
                box.LostKeyboardFocus += (_, _) => Visited(field.Name);
                panel.Children.Add(box);

                if (multi)
                {
                    panel.Children.Add(Help("Saved as plain text on this PC — don't put passwords here."));
                }

                focus = box;
                setError = e => box.BorderBrush = e ? Palette.Danger : Fluent.InputStroke;
                break;
            }

            case BuilderFieldKind.Seconds:
            {
                var stepper = new NumberStepper(
                    ValueOf(field) ?? "", 0.5, 2, "seconds", "How long, in seconds",
                    "Decrease seconds", "Increase seconds");

                stepper.Changed += text => Set(field.Name, text);
                stepper.Left += () => Visited(field.Name);
                panel.Children.Add(stepper);
                focus = stepper.Box;
                setError = stepper.SetError;
                break;
            }

            case BuilderFieldKind.Choice when field.Choices.Count <= 3:
            {
                var segmented = new Segmented(field.Choices, ValueOf(field), name);
                var missing = new MissingApp();

                void ShowMissing(string? value) =>
                    missing.Show(field.Choices.FirstOrDefault(c => c.Value == value) is { IsInstalled: false } app ? app.Label : null);

                segmented.Changed += v =>
                {
                    Set(field.Name, v);
                    ShowMissing(v);
                };
                segmented.LostKeyboardFocus += (_, _) => Visited(field.Name);
                panel.Children.Add(segmented);
                panel.Children.Add(missing);
                ShowMissing(ValueOf(field));
                focus = segmented.FocusTarget;
                setError = e => segmented.BorderBrush = e ? Palette.Danger : Palette.Edge;
                break;
            }

            case BuilderFieldKind.Choice:
            {
                var dropdown = new SearchDropdown(
                    [
                        .. field.Choices.Select(c => new DropdownItem(
                            c.Value,
                            c.Label,
                            Note: c.IsInstalled ? null : "Not found on this PC",
                            NoteInk: Palette.Warning)),
                    ],
                    "Choose one", searchable: false, "", "options");
                var missing = new MissingApp();

                void ShowMissing(string? value) =>
                    missing.Show(field.Choices.FirstOrDefault(c => c.Value == value) is { IsInstalled: false } app ? app.Label : null);

                dropdown.SelectedValue = ValueOf(field);
                AutomationProperties.SetName(dropdown.Field, name);
                dropdown.Chosen += item =>
                {
                    Set(field.Name, item.Value);
                    ShowMissing(item.Value);
                };
                dropdown.Closed += () => Visited(field.Name);
                panel.Children.Add(dropdown);
                panel.Children.Add(missing);
                ShowMissing(ValueOf(field));
                focus = dropdown.Field;
                setError = dropdown.SetError;
                break;
            }

            case BuilderFieldKind.Keys:
            {
                var keys = new KeysField(ValueOf(field), name);
                keys.Changed += v => Set(field.Name, v);
                keys.Left += () => Visited(field.Name);
                panel.Children.Add(keys);
                focus = keys.FocusTarget;
                setError = keys.SetError;
                break;
            }

            case BuilderFieldKind.Bool:
            {
                var on = string.Equals(ValueOf(field), "true", StringComparison.OrdinalIgnoreCase);
                var check = Fluent.Check(field.Label, on, v => Set(field.Name, v ? "true" : "false"), Palette.Accent);
                check.Foreground = Palette.Text;
                check.LostKeyboardFocus += (_, _) => Visited(field.Name);
                AutomationProperties.SetName(check, name);
                panel.Children.Add(check);

                if (field.NeedsTargetableApp)
                {
                    perApp.Add((field.Name, check));
                }

                focus = check;
                setError = _ => { };
                break;
            }

            default:
            {
                var unknown = Help($"This field can't be shown ({field.Kind}).");
                panel.Children.Add(unknown);
                focus = unknown;
                setError = _ => { };
                break;
            }
        }

        if (label is not null)
        {
            AutomationProperties.SetLabeledBy(focus, label);
        }

        if (field.Help is { Length: > 0 } help)
        {
            panel.Children.Add(Help(help));
        }

        panel.Children.Add(error);
        slots[field.Name] = new FieldSlot(error, errorText, focus, setError);
        return panel;
    }

    /// <summary>The apps this field can use: well-known ones, the rest of this PC's, then any not installed.</summary>
    private List<DropdownItem> AppOptions(BuilderField field)
    {
        var offered = context.AllApps
            .Where(a => CanUse(field, a))
            .Where(a => a.Name == ValueOf(field) || !context.IsReplaced(a))
            .ToList();

        // Two entries can share a name. Only then is where they are worth a second line.
        var repeated = offered
            .GroupBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return
        [
            .. offered
                .OrderBy(a => !a.IsInstalled ? 2 : a.Location is null ? 0 : 1)
                .ThenBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Select(a => new DropdownItem(
                    a.Name,
                    a.DisplayName,
                    Description: repeated.Contains(a.DisplayName) ? a.Location : null,
                    Group: !a.IsInstalled ? "Not installed" : a.Location is null ? "Popular apps" : "More on this PC",
                    Note: a.IsInstalled ? null : "Not found on this PC",
                    NoteInk: Palette.Warning,

                    // A known app's own name, such as vscode. A picked one's is made up by the app.
                    Keywords: a.Location is null ? [a.Name] : null)),
        ];
    }

    /// <summary>Show what is known straight away, then add what the Start menu holds.</summary>
    private async void FindApps(BuilderField field, SearchDropdown dropdown)
    {
        dropdown.SetItems(AppOptions(field), "Looking for more apps…");

        try
        {
            context.Remember(await context.FindApps());
        }
#pragma warning disable CA1031 // The apps already listed and Browse still work.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ShowCardError($"Couldn't look for more apps: {ex.Message}");
        }

        dropdown.SetItems(AppOptions(field), null);
    }

    private void BrowseApp(BuilderField field, SearchDropdown dropdown)
    {
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose an app",
                Filter = "Apps (*.exe)|*.exe",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                CheckFileExists = true,
            };

            if (dialog.ShowDialog(Window.GetWindow(this)) != true)
            {
                return;
            }

            var browsed = context.BrowseApp(dialog.FileName);
            var problem = browsed.App is not { } app ? browsed.Problem ?? "That app can't be used."
                : field.NeedsTargetableApp && !app.CanTarget
                    ? $"Thirdkey can't tell which window belongs to {app.DisplayName}, so this action can't use it."
                : null;

            if (problem is not null)
            {
                Window? window = null;
                var close = Fluent.TextButton("OK", () => window!.Close());
                close.IsCancel = true;
                window = Fluent.QuestionDialog(
                    Window.GetWindow(this)!, "Choose another app", Fluent.Body(problem), close);
                window.Loaded += (_, _) => close.Focus();
                window.ShowDialog();
                return;
            }

            context.Remember([browsed.App!]);
            dropdown.SetItems(AppOptions(field), null);
            dropdown.Choose(browsed.App!.Name);
        }
#pragma warning disable CA1031 // A dialog that fails to open must not take the dashboard down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ShowCardError($"Couldn't open the app dialog: {ex.Message}");
        }
    }

    /// <summary>
    /// Switch off what the chosen app cannot do, such as waiting for its window, and back on when
    /// another app can.
    /// </summary>
    private void AllowForApp(BuilderApp? app)
    {
        foreach (var (field, box) in perApp)
        {
            if (app is { CanTarget: false } && box.IsChecked == true)
            {
                switchedOff.Add(field);
                box.IsChecked = false;
            }
            else if (app is { CanTarget: true } && switchedOff.Remove(field))
            {
                box.IsChecked = true;
            }
        }
    }

    private void BrowseFolder(TextBox box)
    {
        try
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Choose a folder",
                InitialDirectory = StartFolder(box.Text),
            };

            if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            {
                box.Text = dialog.FolderName;
                box.Focus();
            }
        }
#pragma warning disable CA1031 // A dialog that fails to open must not take the dashboard down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ShowCardError($"Couldn't open the folder dialog: {ex.Message}");
        }
    }

    /// <summary>
    /// Under a path hotkeys can't use yet: a link to allow its folder, or why that isn't possible.
    /// </summary>
    private void OfferFolder(StackPanel place, string path, TextBox box)
    {
        place.Children.Clear();
        var offer = context.FolderToAllow(path);
        place.Visibility = offer is null ? Visibility.Collapsed : Visibility.Visible;

        if (offer is { Problem: { } problem })
        {
            place.Children.Add(Help(problem));
        }
        else if (offer is not null)
        {
            var link = Fluent.LinkButton($"Let hotkeys use {offer.Folder}…", () =>
            {
                if (!ConfirmFolder(offer.Folder))
                {
                    return;
                }

                if (context.AllowFolder(offer.Folder) is { } refusal)
                {
                    ShowCardError(refusal);
                    return;
                }

                OfferFolder(place, path, box);
                Changed?.Invoke();

                // The link that had the focus is gone.
                box.Focus();
            });

            place.Children.Add(link);
        }
    }

    private bool ConfirmFolder(string folder)
    {
        var agreed = false;
        Window? window = null;

        var allow = Fluent.TextButton("Allow", () =>
        {
            agreed = true;
            window!.Close();
        });

        var cancel = Fluent.TextButton("Cancel", () => window!.Close());
        cancel.IsCancel = true;

        window = Fluent.QuestionDialog(
            Window.GetWindow(this)!,
            "Let hotkeys use this folder?",
            Fluent.Body(
                $"Every hotkey will be able to list and open files in {folder} and the folders inside it. "
                + "You can change this in Settings."),
            allow,
            cancel);
        window.Loaded += (_, _) => cancel.Focus();
        window.ShowDialog();
        return agreed;
    }

    private void BrowseFile(TextBox box, bool pictures)
    {
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = pictures ? "Choose a picture" : "Choose a file",
                Filter = pictures
                    ? $"Pictures|{string.Join(';', Thirdkey.Core.Policy.Pictures.Extensions.Select(e => "*" + e))}"
                    : "All files|*.*",
                InitialDirectory = StartFolder(box.Text),
                CheckFileExists = true,
            };

            if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            {
                box.Text = dialog.FileName;
                box.Focus();
            }
        }
#pragma warning disable CA1031 // A dialog that fails to open must not take the dashboard down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ShowCardError($"Couldn't open the file dialog: {ex.Message}");
        }
    }

    /// <summary>Where a dialog opens: next to what is typed, else the first allowed folder.</summary>
    private string StartFolder(string current)
    {
        try
        {
            if (current.Length > 0)
            {
                var folder = System.IO.Directory.Exists(current) ? current : System.IO.Path.GetDirectoryName(current);

                if (folder is { Length: > 0 } && System.IO.Directory.Exists(folder))
                {
                    return folder;
                }
            }
        }
        catch (ArgumentException)
        {
            // A half-typed path; fall through to the allowed root.
        }

        return context.Roots.FirstOrDefault(System.IO.Directory.Exists) ?? "";
    }

    private void BuildAdvanced()
    {
        var code = new Border
        {
            Background = Palette.Field,
            BorderBrush = Palette.Edge,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12, 8, 12, 8),
            MaxHeight = 160,
            Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = advancedBody,
            },
        };

        ((ScrollViewer)code.Child).Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Fluent.SlimScrollBar());

        advancedBody!.Text = advancedJson ?? "";
        advancedBody.FontFamily = Fluent.MonoFont;
        advancedBody.FontSize = Fluent.Type.Caption;
        advancedBody.Foreground = Palette.Text;
        advancedBody.TextWrapping = TextWrapping.Wrap;

        var editor = Fluent.Input(new TextBox
        {
            FontFamily = Fluent.MonoFont,
            FontSize = 12,
            AcceptsReturn = true,
            AcceptsTab = false,
            TextWrapping = TextWrapping.Wrap,
            MinLines = 6,
            MaxLines = 16,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        });

        AutomationProperties.SetName(editor, $"Step {position + 1} as JSON");

        var editPanel = new StackPanel { Visibility = Visibility.Collapsed };
        editPanel.Children.Add(new TextBlock
        {
            Text = "Only edit this if you know the plan format.",
            FontSize = Fluent.Type.Caption,
            Foreground = Palette.Muted,
            Margin = new Thickness(0, 0, 0, 6),
        });
        editPanel.Children.Add(editor);

        var editButton = Fluent.IconButton(Fluent.Code, "Edit as JSON", () => { }, null, "Change this step's JSON");
        var apply = Fluent.IconButton(Fluent.Tick, "Apply", () => { }, Palette.Accent, "Use this JSON");
        var cancel = Fluent.IconButton(Fluent.Cross, "Cancel", () => { }, null, "Keep the step as it was");

        var applyRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        applyRow.Children.Add(apply);
        applyRow.Children.Add(cancel);
        editPanel.Children.Add(applyRow);

        void Editing(bool on)
        {
            editingJson = on;
            code.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            editPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            editButton.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        }

        editButton.Click += (_, _) =>
        {
            editor.Text = advancedJson ?? "";
            Editing(true);
            editor.Focus();
        };

        apply.Click += (_, _) =>
        {
            advancedJson = editor.Text;
            Editing(false);
            advancedBody.Text = advancedJson;
            Changed?.Invoke();
            editButton.Focus();
        };

        cancel.Click += (_, _) =>
        {
            Editing(false);
            editButton.Focus();
        };

        fields.Children.Add(new TextBlock
        {
            Text = "This step was written by hand, so it can't be shown as a form. Here's what it does:",
            FontSize = Fluent.Type.Body,
            Foreground = Palette.Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 8),
        });

        fields.Children.Add(code);
        fields.Children.Add(editPanel);

        editButton.HorizontalAlignment = HorizontalAlignment.Right;
        editButton.Margin = new Thickness(0, 8, 0, 0);
        fields.Children.Add(editButton);
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        FontSize = Fluent.Type.Body,
        Foreground = Palette.Text,
        Margin = new Thickness(0, 0, 0, 8),
    };

    private static TextBlock Help(string text) => new()
    {
        Text = text,
        FontSize = Fluent.Type.Caption,
        Foreground = Palette.Muted,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 5, 0, 0),
    };

    private static TextBlock ErrorText() => new()
    {
        FontSize = 12,
        Foreground = Palette.Danger,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(6, 0, 0, 0),
        MaxWidth = 440,
    };

    /// <summary>"Spotify wasn't found on this PC", under the field that chose it.</summary>
    private sealed class MissingApp : DockPanel
    {
        private readonly TextBlock text = new() { FontSize = 12, Foreground = Palette.Warning, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 0, 0, 0) };

        internal MissingApp()
        {
            Margin = new Thickness(0, 6, 0, 0);
            Children.Add(Fluent.Glyph(Fluent.Alert, 12, Palette.Warning));
            Children.Add(text);
            Show(null);
        }

        /// <summary>Name the app that is missing, or null to say nothing.</summary>
        internal void Show(string? app)
        {
            Visibility = app is null ? Visibility.Collapsed : Visibility.Visible;
            text.Text = app is null
                ? ""
                : $"{app} wasn't found on this PC. This step will fail until it's installed.";
        }
    }

    private sealed record FieldSlot(StackPanel Error, TextBlock ErrorText, FrameworkElement Focus, Action<bool> SetError);
}
