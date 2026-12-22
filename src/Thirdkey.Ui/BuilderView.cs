using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Thirdkey.Core;
using Thirdkey.Core.Dsl;

namespace Thirdkey.Ui;

/// <summary>What the builder hands back to the dashboard.</summary>
/// <param name="Back">Leave to the list. Only called once leaving is confirmed.</param>
/// <param name="Saved">It saved: the file name, the name and the hotkey it saved with.</param>
/// <param name="Paste">Open "Paste a plan". The draft stays, to come back to.</param>
/// <param name="Example">Choose an example to open in place of this draft. Only called once leaving is confirmed.</param>
internal sealed record BuilderExits(
    Action Back,
    Action<string, string, IReadOnlyList<KeyName>> Saved,
    Action Paste,
    Action Example);

/// <summary>
/// The builder: name, hotkey, and an ordered list of steps, with a live preview.
/// </summary>
/// <remarks>
/// One instance per visit, thrown away on leaving. It is a renderer like the rest of the
/// dashboard: the host compiles, validates, places every error and decides whether it can save.
/// What this class decides is only form behaviour — which field has been visited, when an error
/// may be shown, which control gets focus.
/// </remarks>
internal sealed class BuilderView : Grid
{
    private const double NarrowWidth = 820;
    private const double FooterWrapWidth = 700;

    private readonly Window owner;
    private readonly IDashboardHost host;
    private readonly BuilderContext context;
    private readonly BuilderExits exits;
    private readonly string? fileName;
    private readonly bool isEnabled;
    private readonly string? description;
    private readonly string? advancedVariables;
    private readonly string? revision;

    private readonly TextBox nameBox;
    private readonly StackPanel nameError;
    private readonly TextBlock nameErrorText;
    private readonly ChordField chord;
    private readonly StackPanel hotkeyError;
    private readonly TextBlock hotkeyErrorText;
    private readonly TextBlock sameName = Small("");
    private readonly TextBlock hotkeyNote = Small(
        "If the hotkey does nothing after you save, another app is already using these keys. Choose "
        + "different ones.");

    /// <summary>The names of the other automations, as they were when this opened.</summary>
    private readonly HashSet<string> otherNames;
    private readonly TextBlock counter = new() { FontSize = 12, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Border overLimit;
    private readonly StackPanel overLimitLines;
    private readonly StackPanel stepsPanel = new();
    private readonly Canvas dragLayer = new() { IsHitTestVisible = false };
    private readonly Border insertion = new() { Height = 2, Background = Palette.Accent, Visibility = Visibility.Collapsed };
    private readonly TextBlock announcer = new() { FontSize = 1, Opacity = 0, Height = 1 };
    private readonly Button addButton;
    private readonly StackPanel limitRow = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBlock limitText = new() { FontSize = 12, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Border errorBanner;
    private readonly StackPanel errorLines;
    private readonly StackPanel infoBanners = new();
    private readonly Grid body = new();
    private readonly ScrollViewer formScroller;
    private readonly ScrollViewer wideHolder;
    private readonly Expander narrowHolder;
    private readonly Border paneCard;
    private readonly Border paneKeys = new() { Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel paneLines = new() { Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBlock paneChecked = new() { FontSize = Fluent.Type.Caption, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
    private readonly Expander paneDetail;
    private readonly TextBlock paneDetailText = new() { FontFamily = Fluent.MonoFont, FontSize = Fluent.Type.Caption, Foreground = Palette.Text, TextWrapping = TextWrapping.Wrap };
    private readonly Grid footer = new();
    private readonly TextBlock caption = new() { FontSize = 12, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel footerButtons;
    private readonly Button cancelButton;
    private readonly Button testButton;
    private readonly Button saveButton;
    private readonly TextBlock saveLabel;
    private readonly DispatcherTimer debounce;
    private readonly List<StepCard> cards = [];
    private readonly string initial;

    private (StepCard Card, int Index, FrameworkElement Strip)? removed;
    private StepLimit limit;
    private bool attempted;
    private bool nameTouched;
    private bool saving;
    private bool captionIsError;

    /// <summary>What the problems shown are in the way of: "saving" or "testing".</summary>
    private string blocked = "saving";

    /// <summary>Whether the user ran exactly this draft and said it worked.</summary>
    private bool tested;

    /// <summary>The last test's failure, and the draft it happened to.</summary>
    private (string Snapshot, int? Step, string Said)? testFailure;
    private bool dirty;

    private StepCard? dragging;
    private double dragStart;
    private int dragTarget;

    internal BuilderView(
        Window owner,
        IDashboardHost host,
        BuilderContext context,
        BuilderExits exits,
        string? fileName,
        BuilderDraft? draft,
        int advancedSteps,
        bool isEnabled)
    {
        this.owner = owner;
        this.host = host;
        this.context = context;
        this.exits = exits;
        this.fileName = fileName;
        this.isEnabled = isEnabled;
        description = draft?.Description;
        advancedVariables = draft?.AdvancedVariables;
        revision = draft?.Revision;
        nameError = ErrorSlot(out nameErrorText);
        hotkeyError = ErrorSlot(out hotkeyErrorText);

        limit = SafeLimit();
        otherNames = OtherNames();

        Margin = new Thickness(20);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // ---- header
        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        var back = Fluent.GlyphButton(Fluent.Back, "Back to automations", () => RequestLeave(exits.Back), Palette.Text);
        back.Margin = new Thickness(0, 0, 12, 0);
        top.Children.Add(back);
        top.Children.Add(new TextBlock
        {
            Text = fileName is null ? "New automation" : $"Edit {draft?.Name}",
            FontSize = 26,
            FontWeight = FontWeights.SemiBold,
            Foreground = Palette.Text,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        Children.Add(top);

        // ---- banners
        errorBanner = Fluent.Banner(error: true, out errorLines);
        errorBanner.Visibility = Visibility.Collapsed;
        errorBanner.Margin = new Thickness(0, 0, 0, 10);

        var banners = new StackPanel();
        banners.Children.Add(errorBanner);
        banners.Children.Add(infoBanners);
        SetRow(banners, 1);
        Children.Add(banners);

        if (advancedSteps > 0 && draft is not null)
        {
            var info = Fluent.Banner(error: false, out var lines);
            info.Margin = new Thickness(0, 0, 0, 10);
            lines.Children.Add(Fluent.BannerLine(advancedSteps >= draft.Steps.Count
                ? "This automation was made outside the builder, so its steps are shown as written. "
                  + "You can still change the name and hotkey, reorder or remove steps, and add new ones."
                : $"{advancedSteps} of its steps were written by hand, so they're shown as written. "
                  + "You can still reorder or remove them."));
            infoBanners.Children.Add(info);
        }

        // ---- form
        var form = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };

        if (fileName is null && draft is null)
        {
            var examples = LinkLine("Not sure where to start?", "Start from an example…", () => RequestLeave(exits.Example));
            examples.Margin = new Thickness(0, 0, 0, 16);
            form.Children.Add(examples);
        }

        form.Children.Add(Section("Name", first: true));
        nameBox = Fluent.Input(new TextBox { MaxLength = 80, Text = draft?.Name ?? "" });
        AutomationProperties.SetName(nameBox, "Name");
        form.Children.Add(Placeholder(nameBox, "e.g. Music"));
        form.Children.Add(nameError);
        sameName.Foreground = Palette.Warning;
        AutomationProperties.SetLiveSetting(sameName, AutomationLiveSetting.Polite);
        form.Children.Add(sameName);
        nameBox.TextChanged += (_, _) =>
        {
            ShowSameName();
            Edited();
        };
        ShowSameName();
        nameBox.LostKeyboardFocus += (_, _) =>
        {
            nameTouched = true;
            Schedule();
        };

        form.Children.Add(Section("Hotkey"));
        chord = new ChordField(host, fileName ?? "", required: true);

        if (draft?.Hotkey is { Count: > 0 } keys)
        {
            chord.SetChord(keys);
        }

        chord.Changed += () =>
        {
            ShowHotkeyNote();
            Edited();
        };
        form.Children.Add(chord);
        form.Children.Add(hotkeyError);

        if (fileName is not null)
        {
            form.Children.Add(Small("Until you save, this hotkey runs the saved version."));
        }

        form.Children.Add(hotkeyNote);
        ShowHotkeyNote();

        var stepsLabel = new Grid { Margin = new Thickness(0, 18, 0, 8) };
        stepsLabel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stepsLabel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var stepsTitle = Section("Steps");
        stepsTitle.Margin = new Thickness(0);
        stepsLabel.Children.Add(stepsTitle);
        SetColumn(counter, 1);
        stepsLabel.Children.Add(counter);
        form.Children.Add(stepsLabel);

        overLimit = Fluent.Banner(error: false, out overLimitLines);
        overLimit.Margin = new Thickness(0, 0, 0, 10);
        overLimit.Visibility = Visibility.Collapsed;
        form.Children.Add(overLimit);

        var stepsHost = new Grid();
        stepsHost.Children.Add(stepsPanel);
        dragLayer.Children.Add(insertion);
        stepsHost.Children.Add(dragLayer);
        form.Children.Add(stepsHost);

        AutomationProperties.SetLiveSetting(announcer, AutomationLiveSetting.Polite);
        form.Children.Add(announcer);

        var addRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        addButton = Fluent.IconButton(Fluent.Add, "Add step", AddStep, Palette.Accent, "Add a step at the end");
        addRow.Children.Add(addButton);
        limitRow.Children.Add(limitText);
        limitRow.Children.Add(Fluent.LinkButton("Change the limit in Settings", OpenSettings, 12));
        addRow.Children.Add(limitRow);
        form.Children.Add(addRow);

        var links = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
        links.Children.Add(LinkLine("Advanced: have a plan as JSON?", "Paste a plan…", PastePlan));
        form.Children.Add(links);

        // ---- preview
        paneDetail = new Expander
        {
            Header = "Show every detail",
            Template = Fluent.ExpanderTemplate(Fluent.Read),
            Margin = new Thickness(-10, 12, 0, 0),
            Content = new Border
            {
                Background = Palette.Surface,
                BorderBrush = Palette.Edge,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Child = paneDetailText,
            },
        };

        var pane = new StackPanel();
        pane.Children.Add(new TextBlock { Text = "When you press", FontSize = Fluent.Type.Body, FontWeight = FontWeights.SemiBold, Foreground = Palette.Text });
        pane.Children.Add(paneKeys);
        pane.Children.Add(paneLines);
        pane.Children.Add(paneChecked);
        pane.Children.Add(paneDetail);
        pane.Children.Add(new TextBlock
        {
            Text = fileName is null
                ? "Nothing runs until you test or save it."
                : "Your changes don't run until you test or save them.",
            FontSize = Fluent.Type.Caption,
            Foreground = Palette.Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 14, 0, 0),
        });

        paneCard = Fluent.Card(pane);
        paneCard.Padding = new Thickness(16);
        AutomationProperties.SetName(paneCard, "Preview");

        wideHolder = Scroller(null);
        narrowHolder = new Expander
        {
            Header = "Preview",
            Template = Fluent.ExpanderTemplate(Fluent.Read),
            IsExpanded = true,
            Margin = new Thickness(-10, 18, 0, 0),
            Visibility = Visibility.Collapsed,
        };
        form.Children.Add(narrowHolder);

        formScroller = Scroller(form);

        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
        body.Children.Add(formScroller);
        SetColumn(wideHolder, 2);
        body.Children.Add(wideHolder);
        SetRow(body, 2);
        Children.Add(body);

        // ---- footer, pinned outside the scroller
        cancelButton = Fluent.TextButton("Cancel", () => RequestLeave(exits.Back));
        testButton = Fluent.IconButton(Fluent.Play, "Test", TestDraft, null, "Run it once now, before you save it");
        saveButton = Fluent.Primary(SaveText, Fluent.Tick, Save);
        saveLabel = (TextBlock)((StackPanel)saveButton.Content).Children[1];
        footerButtons = Fluent.Buttons(cancelButton, testButton, saveButton);
        footerButtons.Margin = new Thickness(0);

        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        footer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        caption.Margin = new Thickness(0, 0, 12, 0);
        footer.Children.Add(caption);
        SetColumn(footerButtons, 1);
        footer.Children.Add(footerButtons);

        var footerStack = new StackPanel();
        footerStack.Children.Add(Fluent.Divider());
        footerStack.Children.Add(footer);
        SetRow(footerStack, 3);
        Children.Add(footerStack);
        DefaultCaption();

        // ---- steps
        var steps = draft?.Steps is { Count: > 0 } given
            ? given
            : [new BuilderStep(null, new Dictionary<string, string>())];

        foreach (var step in steps)
        {
            cards.Add(NewCard(step));
        }

        Rebuild();
        UpdateLimit();

        debounce = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(250),
        };

        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            RefreshPreview();
        };

        initial = Snapshot(Draft());

        KeyDown += OnKey;
        PreviewKeyDown += OnPreviewKey;
        owner.SizeChanged += OnWindowSize;
        Loaded += (_, _) =>
        {
            ApplyWidth(owner.ActualWidth);
            RefreshPreview();
        };
    }

    /// <summary>Whether the draft differs from what it opened with.</summary>
    internal bool IsDirty => dirty;

    /// <summary>Whether a save or a test is under way, so nothing may be left or closed.</summary>
    internal bool IsBusy => saving;

    /// <summary>The automation being edited, or null for a new one.</summary>
    internal string? FileName => fileName;

    /// <summary>Put focus where the builder starts: the name.</summary>
    internal void FocusStart() => Dispatcher.BeginInvoke(
        new Action(() => nameBox.Focus()), DispatcherPriority.Input);

    /// <summary>Go to the step that failed in the last run, and mark it until something is changed.</summary>
    internal void GoToFailedStep(int index)
    {
        testFailure = (Snapshot(Draft()), index, "This step didn't work in the last run.");
        GoToStep(index);
        Schedule();
    }

    /// <summary>Go to a step, counted from zero. Does nothing if there is no such step.</summary>
    internal void GoToStep(int index)
    {
        if (index < 0 || index >= cards.Count)
        {
            return;
        }

        // After layout, or there is nowhere to scroll to yet.
        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                if (index < cards.Count)
                {
                    cards[index].BringIntoView();
                    cards[index].FirstControl.Focus();
                }
            }),
            DispatcherPriority.Input);
    }

    private HashSet<string> OtherNames()
    {
        try
        {
            return host.Load()
                .Where(e => !string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase))
                .Select(e => e.Name.Trim())
                .ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        }
#pragma warning disable CA1031 // Only a hint depends on this; the form must still open.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            UiThread.Report?.Invoke($"Builder: could not read the other names: {ex.Message}");
            return [];
        }
    }

    /// <summary>A hint, not an error: two automations may share a name, and are then hard to tell apart.</summary>
    private void ShowSameName()
    {
        var name = nameBox.Text.Trim();
        var taken = otherNames.Contains(name);
        sameName.Visibility = taken ? Visibility.Visible : Visibility.Collapsed;
        sameName.Text = taken ? $"You already have an automation called \u201c{name}\u201d." : "";
    }

    private void ShowHotkeyNote() =>
        hotkeyNote.Visibility = chord.Chord is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Say why the user was brought here, above the form.</summary>
    internal void ShowNotice(string message)
    {
        var banner = Fluent.Banner(error: true, out var lines);
        banner.Margin = new Thickness(0, 0, 0, 10);
        lines.Children.Add(Fluent.BannerLine(message));
        infoBanners.Children.Clear();
        infoBanners.Children.Add(banner);
    }

    /// <summary>Give every hotkey back if the hotkey field is listening.</summary>
    internal void ReleaseCapture() => chord.StopListening();

    /// <summary>Stop listening to the window, before the view is thrown away.</summary>
    internal void Detach()
    {
        debounce.Stop();
        chord.StopListening();
        owner.SizeChanged -= OnWindowSize;
    }

    /// <summary>
    /// Leave if nothing would be lost, or if the user says to discard. Calls
    /// <paramref name="then"/> only when leaving is confirmed.
    /// </summary>
    internal void RequestLeave(Action then)
    {
        chord.StopListening();

        if (saving)
        {
            return;
        }

        if (dirty && !ConfirmDiscard())
        {
            return;
        }

        then();
    }

    /// <summary>The discard prompt. True to discard.</summary>
    internal bool ConfirmDiscard()
    {
        var discard = false;
        var name = nameBox.Text.Trim();

        var text = Fluent.Body(
            $"{(name.Length > 0 ? name : "This automation")} hasn't been saved. If you leave now, your changes are lost.");
        text.Margin = new Thickness(0, 12, 0, 0);

        Window? window = null;

        // Keeping is the safe answer, so it is the accent button, the default and the cancel.
        var keep = Fluent.Primary("Keep editing", Fluent.Back, () => window!.Close());
        keep.IsDefault = true;
        keep.IsCancel = true;

        var drop = Fluent.TextButton("Discard", () =>
        {
            discard = true;
            window!.Close();
        }, Palette.Danger);

        AutomationProperties.SetName(drop, "Discard");

        window = Fluent.QuestionDialog(owner, "Discard your changes?", text, keep, drop);
        window.Loaded += (_, _) => keep.Focus();
        window.ShowDialog();
        return discard;
    }

    /// <summary>The draft's preview when it would save, or null.</summary>
    private DraftPreview? WouldSave(BuilderDraft draft)
    {
        try
        {
            return host.PreviewDraft(draft, fileName) is { CanSave: true } preview ? preview : null;
        }
#pragma warning disable CA1031 // Unknown: let SaveDraft run and report the real reason.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <summary>
    /// The approval alert in front of a builder save. True to save.
    /// </summary>
    /// <remarks>
    /// Saving signs the plan, so from then on the hotkey runs it without asking. Defaults point at
    /// "no", as in <see cref="ConfirmWindow"/>: Escape and the focused button cancel, and there is no
    /// default button, so a reflexive Enter cannot approve.
    /// </remarks>
    private bool ConfirmApproval(BuilderDraft draft, DraftPreview preview)
    {
        var name = draft.Name.Trim().Length > 0 ? draft.Name.Trim() : "This automation";
        var keys = draft.Hotkey.Count > 0
            ? PlanRenderer.DescribeTrigger(new Thirdkey.Core.Dsl.Trigger { Keys = draft.Hotkey })
            : "its hotkey";
        var steps = draft.Steps.Count == 1 ? "1 step" : $"{draft.Steps.Count} steps";
        var after = fileName is null
            ? "It will be turned on straight away."
            : isEnabled
                ? "It stays on, and the hotkey runs the new version."
                : "It stays off until you switch it on.";

        var approved = false;

        var text = Fluent.Body(
            $"Saving approves \u201c{name}\u201d. From now on, pressing {keys} runs its {steps} "
            + $"without asking first. {after}{PickedAppLines(draft)}"
            + (chord.Availability is { IsWarning: true } taken ? $"\n\n{taken.Message}" : ""));

        var body = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        body.Children.Add(text);
        body.Children.Add(Fluent.StepList([.. preview.Steps.Select(s => s.Summary)]));
        body.Children.Add(Fluent.Caption(preview.Tested
            ? "You tested this version."
            : "You haven't tested this version, so the list will show it as \u201cNot tested\u201d."));

        Window? window = null;

        var cancel = Fluent.TextButton("Cancel", () => window!.Close());
        cancel.IsCancel = true;
        AutomationProperties.SetName(cancel, "Cancel");

        var approve = Fluent.Primary("Approve and save", Fluent.Tick, () =>
        {
            approved = true;
            window!.Close();
        });

        AutomationProperties.SetName(approve, "Approve and save");

        // Cancel first and focused, and no IsDefault anywhere: a reflexive Enter cancels.
        window = Fluent.QuestionDialog(owner, "Approve this automation?", body, cancel, approve);
        window.Loaded += (_, _) => cancel.Focus();
        window.ShowDialog();
        return approved;
    }

    /// <summary>
    /// Which programs the picked apps are. Approving adds them to this PC's list, and a name alone
    /// does not say what will be started.
    /// </summary>
    private string PickedAppLines(BuilderDraft draft)
    {
        var lines = draft.Steps
            .Where(s => !s.IsAdvanced)
            .SelectMany(s => s.Values.Values)
            .Select(context.App)
            .Where(a => a?.Location is not null)
            .Distinct()
            .Select(a => $"\n\u2022 {a!.DisplayName}: {a.Location}")
            .ToList();

        return lines.Count == 0 ? "" : $"\n\nIt can start:{string.Concat(lines)}";
    }

    // ------------------------------------------------------------------ editing

    private StepCard NewCard(BuilderStep step)
    {
        var card = new StepCard(context, step);
        card.Changed += Edited;
        card.Touched += _ => Schedule();
        card.MoveRequested += Move;
        card.RemoveRequested += Remove;
        card.Grip.MouseLeftButtonDown += (_, e) => BeginDrag(card, e);
        card.Grip.MouseMove += (_, e) => DragMove(e);
        card.Grip.MouseLeftButtonUp += (_, _) => EndDrag(commit: true);
        card.Grip.LostMouseCapture += (_, _) => EndDrag(commit: false);
        return card;
    }

    private void Edited()
    {
        dirty = Snapshot(Draft()) != initial;
        Schedule();
    }

    private void Schedule()
    {
        debounce.Stop();
        debounce.Start();
    }

    private void AddStep()
    {
        if (!CanAdd)
        {
            return;
        }

        var card = NewCard(new BuilderStep(null, new Dictionary<string, string>()));
        cards.Add(card);
        DropUndo();
        Rebuild();
        UpdateLimit();
        Edited();

        card.Visibility = Visibility.Collapsed;
        Fluent.Motion.Reveal(card, true);
        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                card.BringIntoView();
                card.OpenPicker();
            }),
            DispatcherPriority.Loaded);
    }

    private void Move(StepCard card, int delta)
    {
        var from = cards.IndexOf(card);
        var to = from + delta;

        if (from < 0 || to < 0 || to >= cards.Count)
        {
            return;
        }

        MoveTo(card, to);
    }

    private void MoveTo(StepCard card, int to)
    {
        var from = cards.IndexOf(card);

        if (from < 0 || to == from)
        {
            return;
        }

        // Focus stays on the same control in the moved card.
        var focused = Keyboard.FocusedElement as IInputElement;

        cards.RemoveAt(from);
        cards.Insert(to, card);
        DropUndo();
        Rebuild();
        Edited();

        if (focused is not null)
        {
            Dispatcher.BeginInvoke(new Action(() => focused.Focus()), DispatcherPriority.Input);
        }

        Live.Say(announcer, $"Step moved to position {to + 1} of {cards.Count}.");
    }

    private void Remove(StepCard card)
    {
        var index = cards.IndexOf(card);

        if (index < 0)
        {
            return;
        }

        cards.RemoveAt(index);
        DropUndo();

        var what = card.Summary.Length > 0 ? card.Summary : card.ActionTitle ?? "no action chosen";
        var strip = new Grid { Margin = new Thickness(0, 0, 0, 8), MinHeight = 36 };
        strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        strip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var said = new TextBlock
        {
            Text = $"Step {index + 1} removed ({what}).",
            FontSize = Fluent.Type.Body,
            Foreground = Palette.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        strip.Children.Add(said);
        var undo = Fluent.IconButton(Fluent.Back, "Undo", () => Undo(), null, "Put the step back");
        SetColumn(undo, 1);
        strip.Children.Add(undo);

        removed = (card, index, strip);
        Rebuild();
        UpdateLimit();
        Edited();

        Dispatcher.BeginInvoke(new Action(() => undo.Focus()), DispatcherPriority.Input);
    }

    private void Undo()
    {
        if (removed is not { } r)
        {
            return;
        }

        removed = null;
        cards.Insert(Math.Min(r.Index, cards.Count), r.Card);
        Rebuild();
        UpdateLimit();
        Edited();
        Dispatcher.BeginInvoke(new Action(() => r.Card.FirstControl.Focus()), DispatcherPriority.Input);
    }

    private void DropUndo() => removed = null;

    /// <summary>Lay the cards out in order, with the undo strip in the removed card's place.</summary>
    private void Rebuild()
    {
        stepsPanel.Children.Clear();

        for (var i = 0; i < cards.Count; i++)
        {
            if (removed is { } r && r.Index == i)
            {
                stepsPanel.Children.Add(r.Strip);
            }

            cards[i].SetPosition(i, cards.Count);
            stepsPanel.Children.Add(cards[i]);
        }

        if (removed is { } last && last.Index >= cards.Count)
        {
            stepsPanel.Children.Add(last.Strip);
        }

        if (cards.Count == 0 && removed is null)
        {
            stepsPanel.Children.Add(new TextBlock
            {
                Text = "No steps yet. Choose Add step to start.",
                FontSize = Fluent.Type.Body,
                Foreground = Palette.Muted,
                Margin = new Thickness(0, 0, 0, 8),
            });
        }
    }

    private bool CanAdd => cards.Count < limit.Value;

    private void UpdateLimit()
    {
        var count = cards.Count;
        counter.Text = $"{count} of {limit.Value}";
        counter.Foreground = count > limit.Value ? Palette.Warning : Palette.Muted;

        addButton.IsEnabled = CanAdd;
        limitRow.Visibility = CanAdd ? Visibility.Collapsed : Visibility.Visible;
        limitText.Text = $"You've reached the limit of {limit.Value} {(limit.Value == 1 ? "step" : "steps")}.";
        AutomationProperties.SetHelpText(addButton, CanAdd ? "" : limitText.Text);

        overLimit.Visibility = count > limit.Value ? Visibility.Visible : Visibility.Collapsed;
        overLimitLines.Children.Clear();

        if (count > limit.Value)
        {
            overLimitLines.Children.Add(Fluent.BannerLine(
                $"This automation has {count} steps and your limit is now {limit.Value}. It still runs, "
                + $"and you can change or remove steps. You can add steps again once it has fewer than {limit.Value}."));
        }
    }

    private void OpenSettings()
    {
        SettingsDialog.Show(owner, host);
        limit = SafeLimit();
        UpdateLimit();
        Schedule();
    }

    private StepLimit SafeLimit()
    {
        try
        {
            return host.GetStepLimit();
        }
#pragma warning disable CA1031 // A settings read that fails must not take the builder down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            UiThread.Report?.Invoke($"Builder: could not read the step limit: {ex.Message}");
            return new StepLimit(10, 1, 50, 10);
        }
    }

    private void PastePlan()
    {
        chord.StopListening();
        exits.Paste();
    }

    // ------------------------------------------------------------------ preview and errors

    private BuilderDraft Draft() => new(
        nameBox.Text.Trim(),
        description,
        chord.Chord ?? [],
        [.. cards.Select(c => c.ToStep())],
        advancedVariables,
        revision);

    /// <summary>A comparable picture of the draft, for "has anything changed".</summary>
    private static string Snapshot(BuilderDraft draft)
    {
        var text = new StringBuilder();
        text.Append(draft.Name).Append('\u0001').Append(string.Join("+", draft.Hotkey)).Append('\u0001');

        foreach (var step in draft.Steps)
        {
            text.Append(step.ActionId).Append('\u0002').Append(step.KeepGoingOnError).Append('\u0002')
                .Append(step.AdvancedJson).Append('\u0002');

            foreach (var (key, value) in step.Values.OrderBy(v => v.Key, StringComparer.Ordinal))
            {
                text.Append(key).Append('=').Append(value).Append('\u0003');
            }

            text.Append('\u0001');
        }

        return text.ToString();
    }

    private void RefreshPreview()
    {
        var draft = Draft();
        DraftPreview preview;

        try
        {
            preview = host.PreviewDraft(draft, fileName);
        }
#pragma warning disable CA1031 // A failed preview is a message, never a dead dashboard.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            preview = new DraftPreview(
                null, [new DraftProblem(null, null, $"Couldn't build the preview: {ex.Message}")], [], false);
        }

        for (var i = 0; i < cards.Count; i++)
        {
            cards[i].ApplyPreview(preview.Steps.FirstOrDefault(s => s.StepIndex == i));
        }

        UpdatePane(draft, preview);
        var (shown, _) = ShowProblems(preview.Problems);
        var changed = tested != preview.Tested;
        tested = preview.Tested;

        if (ShowTestFailure(draft))
        {
            return;
        }

        if (changed && !captionIsError)
        {
            DefaultCaption();
        }

        if (captionIsError)
        {
            if (shown == 0)
            {
                DefaultCaption();
            }
            else
            {
                SayCaption(Things(shown, selected: false), error: true);
            }
        }
    }

    private void UpdatePane(BuilderDraft draft, DraftPreview preview)
    {
        // Key chips, the same as on the list, so the hotkey looks like keys everywhere it appears.
        paneKeys.Child = draft.Hotkey.Count > 0
            ? Fluent.KeyChips(PlanRenderer.DescribeTrigger(new Thirdkey.Core.Dsl.Trigger { Keys = draft.Hotkey }))
            : new TextBlock { Text = "No hotkey yet", FontSize = Fluent.Type.Body, Foreground = Palette.Muted };

        paneLines.Children.Clear();

        if (!cards.Any(c => c.HasAction))
        {
            paneLines.Children.Add(new TextBlock
            {
                Text = "Your automation appears here as you build it.",
                FontSize = Fluent.Type.Body,
                Foreground = Palette.Muted,
                TextWrapping = TextWrapping.Wrap,
            });

            paneChecked.Visibility = Visibility.Collapsed;
            paneDetail.Visibility = Visibility.Collapsed;
            return;
        }

        var checkable = 0;
        var checkedCount = 0;

        for (var i = 0; i < cards.Count; i++)
        {
            var step = preview.Steps.FirstOrDefault(s => s.StepIndex == i);
            var line = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            line.Children.Add(new TextBlock
            {
                Text = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                FontSize = Fluent.Type.Caption,
                Foreground = Palette.Muted,
                Margin = new Thickness(0, 2, 0, 0),
            });

            var right = new StackPanel();
            var incomplete = step is null || step.Check == StepCheck.Incomplete || step.Summary.Length == 0;

            right.Children.Add(new TextBlock
            {
                Text = incomplete ? $"Not finished — see step {i + 1}" : step!.Summary,
                FontSize = Fluent.Type.Body,
                Foreground = incomplete ? Palette.Warning : Palette.Text,
                TextWrapping = TextWrapping.Wrap,
            });

            if (!incomplete)
            {
                var badge = new VerifyBadge { Margin = new Thickness(0, 3, 0, 0) };
                badge.Show(step!.Check);
                right.Children.Add(badge);

                if (step.Check is StepCheck.Verified or StepCheck.PartlyVerified or StepCheck.Unverified)
                {
                    checkable++;
                }

                if (step.Check is StepCheck.Verified)
                {
                    checkedCount++;
                }
            }

            SetColumn(right, 1);
            line.Children.Add(right);
            paneLines.Children.Add(line);
        }

        paneChecked.Visibility = checkable > 0 ? Visibility.Visible : Visibility.Collapsed;
        paneChecked.Text = checkedCount == checkable
            ? (checkable == 1
                ? "The app will check that this step worked."
                : "The app will check that each of these steps worked.")
            : checkedCount == 0
                ? "The app can't check whether these steps worked. Use Test to see for yourself."
                : $"The app will check {checkedCount} of these steps. Use Test to see the rest work.";

        paneDetail.Visibility = preview.Rendered is null ? Visibility.Collapsed : Visibility.Visible;
        paneDetailText.Text = preview.Rendered ?? "";
    }

    /// <summary>
    /// Put each problem where it belongs. Returns how many are shown and the first control to
    /// focus. Never parses a message: placement is by step index and field name only.
    /// </summary>
    private (int Shown, FrameworkElement? First) ShowProblems(IReadOnlyList<DraftProblem> problems)
    {
        nameError.Visibility = Visibility.Collapsed;
        nameBox.BorderBrush = Fluent.InputStroke;
        hotkeyError.Visibility = Visibility.Collapsed;
        errorLines.Children.Clear();

        foreach (var card in cards)
        {
            card.ClearErrors();
        }

        var anyPicked = cards.Any(c => c.HasAction);
        var shown = 0;
        FrameworkElement? first = null;

        foreach (var problem in problems)
        {
            if (problem.StepIndex is { } index)
            {
                if (index < 0 || index >= cards.Count)
                {
                    if (attempted || anyPicked)
                    {
                        errorLines.Children.Add(Fluent.BannerLine(problem.Message));
                        shown++;
                    }

                    continue;
                }

                var card = cards[index];

                if (problem.Field is { } field && card.HasField(field))
                {
                    if (attempted || card.IsTouched(field))
                    {
                        card.ShowFieldError(field, problem.Message);
                        first ??= card.FocusTargetFor(field);
                        shown++;
                    }
                }
                else if (attempted || card.AnyTouched)
                {
                    card.ShowCardError(problem.Message);
                    first ??= card.FocusTargetFor(null);
                    shown++;
                }

                continue;
            }

            switch (problem.Field)
            {
                case "name" when attempted || nameTouched:
                    nameErrorText.Text = problem.Message;
                    nameError.Visibility = Visibility.Visible;
                    nameBox.BorderBrush = Palette.Danger;
                    AutomationProperties.SetHelpText(nameBox, problem.Message);
                    first ??= nameBox;
                    shown++;
                    break;

                case "hotkey" when attempted:
                    hotkeyErrorText.Text = problem.Message;
                    hotkeyError.Visibility = Visibility.Visible;
                    first ??= chord.Button;
                    shown++;
                    break;

                case "name" or "hotkey":
                    break;

                default:
                    if (attempted || anyPicked)
                    {
                        errorLines.Children.Add(Fluent.BannerLine(problem.Message));
                        shown++;
                    }

                    break;
            }
        }

        if (nameError.Visibility != Visibility.Visible)
        {
            AutomationProperties.SetHelpText(nameBox, "");
        }

        errorBanner.Visibility = errorLines.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        return (shown, first);
    }

    // ------------------------------------------------------------------ footer

    private string SaveText => fileName is null ? "Save and turn on" : "Save changes";

    private void DefaultCaption()
    {
        // Honest about what Save does: it approves, and it turns on only what is new. Saving keeps
        // an existing automation's switch as it was.
        var text = fileName is null
            ? "Saving approves it and turns it on."
            : isEnabled
                ? "Saving approves this version. The hotkey keeps working."
                : "Saving approves this version. It stays off until you switch it on.";

        SayCaption(tested ? $"Tested. {text}" : text, error: false);
    }

    private void SayCaption(string text, bool error)
    {
        captionIsError = error;
        caption.Foreground = error ? Palette.Danger : Palette.Muted;
        AutomationProperties.SetLiveSetting(caption, error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        Live.Say(caption, text);
    }

    private string Things(int count, bool selected) => (count, selected) switch
    {
        (1, true) => $"1 thing to fix before {blocked}. It's selected.",
        (1, false) => $"1 thing to fix before {blocked}.",
        (_, true) => $"{count} things to fix before {blocked}. The first one is selected.",
        _ => $"{count} things to fix before {blocked}.",
    };

    /// <summary>
    /// Test the draft as it stands: check it, list the steps, run it once, ask if it was right.
    /// </summary>
    private void TestDraft()
    {
        if (saving)
        {
            return;
        }

        // The run must never start while hotkeys — the panic key among them — are suspended.
        chord.StopListening();
        attempted = true;
        debounce.Stop();
        testFailure = null;

        var draft = Draft();
        SetSaving(true, testing: true);

        try
        {
            var offer = host.OfferDraftTest(draft, fileName);

            if (offer.Ticket is not { } ticket)
            {
                // Enabled again first: a disabled form cannot take the focus.
                SetSaving(false);
                Refuse(offer.Problems, "testing");
                return;
            }

            if (!ConfirmTest(offer, draft))
            {
                host.WithdrawDraftTest();
                RefreshPreview();
                SayCaption("Not tested. Nothing was run.", error: false);
                return;
            }

            var (result, liked) = DraftTestWindow.Run(owner, host, offer);

            if (result.Succeeded)
            {
                if (liked)
                {
                    host.ConfirmDraftTest(ticket, fileName);
                }

                RefreshPreview();
                DefaultCaption();
                return;
            }

            if (!result.Stopped)
            {
                var reason = result.Reason ?? "The log has the details.";
                testFailure = (
                    Snapshot(draft),
                    result.FailedStep,
                    result.FailedStep is null
                        ? $"The test didn't finish: {reason}"
                        : $"This step didn't work in the test: {reason}");
            }

            RefreshPreview();
            SayCaption(
                result.Stopped ? "Test stopped." : "The test didn't finish. Fix it, then test again from the start.",
                error: !result.Stopped);
        }
#pragma warning disable CA1031 // A failed test run is reported, never fatal.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            SayCaption($"Couldn't run the test: {ex.Message}", error: true);
        }
        finally
        {
            SetSaving(false);
        }
    }

    /// <summary>Show, on the step that failed, why the last test failed. Gone once anything changes.</summary>
    private bool ShowTestFailure(BuilderDraft draft)
    {
        if (testFailure is not { } failure || failure.Snapshot != Snapshot(draft))
        {
            testFailure = null;
            return false;
        }

        if (failure.Step is { } step && step < cards.Count)
        {
            cards[step].ShowCardError(failure.Said);
            cards[step].BringIntoView();
        }
        else
        {
            errorLines.Children.Add(Fluent.BannerLine(failure.Said));
            errorBanner.Visibility = Visibility.Visible;
        }

        return true;
    }

    /// <summary>List every step and say this is real. True to start.</summary>
    /// <remarks>Cancel is focused and nothing is the default, as in <see cref="ConfirmApproval"/>.</remarks>
    private bool ConfirmTest(DraftTestOffer offer, BuilderDraft draft)
    {
        var start = false;
        var body = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        body.Children.Add(Fluent.Body(
            $"This runs for real, once. What it does can't be undone.{PickedAppLines(draft)}"));
        body.Children.Add(Fluent.StepList(offer.Steps));
        body.Children.Add(Fluent.Caption(
            "This window moves out of the way first. "
            + (fileName is null
                ? "The hotkey stays off until you save."
                : "The hotkey keeps running the saved version until you save.")));

        Window? window = null;
        var cancel = Fluent.TextButton("Cancel", () => window!.Close());
        cancel.IsCancel = true;
        AutomationProperties.SetName(cancel, "Cancel");

        var go = Fluent.Primary("Start test", Fluent.Play, () =>
        {
            start = true;
            window!.Close();
        });

        AutomationProperties.SetName(go, "Start test");

        window = Fluent.QuestionDialog(owner, "Test this automation?", body, cancel, go);
        window.Loaded += (_, _) => cancel.Focus();
        window.ShowDialog();
        return start;
    }

    private void Save()
    {
        if (saving)
        {
            return;
        }

        chord.StopListening();
        attempted = true;
        debounce.Stop();

        var draft = Draft();

        // Saving from the builder approves the automation (PLAN.md control 4), so say so before it
        // happens, not after. Only asked when the draft would actually save: a draft with problems
        // goes straight to SaveDraft, which reports them, rather than asking the user to approve
        // something that is then refused.
        if (WouldSave(draft) is { } preview && !ConfirmApproval(draft, preview))
        {
            SayCaption("Not saved. Your changes are still here.", error: false);
            return;
        }

        SetSaving(true);
        DraftSaveResult result;

        try
        {
            result = host.SaveDraft(draft, fileName);
        }
#pragma warning disable CA1031 // A failed save keeps the draft and says why.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            result = new DraftSaveResult(
                null, [new DraftProblem(null, null, $"Couldn't save: {ex.Message}. Your changes are still here.")]);
        }

        SetSaving(false);

        if (result.Saved)
        {
            dirty = false;
            Detach();
            exits.Saved(result.FileName!, draft.Name, draft.Hotkey);
            return;
        }

        Refuse(
            result.Problems.Count > 0
                ? result.Problems
                : [new DraftProblem(null, null, "It didn't save, and no reason was given. Your changes are still here.")],
            "saving");
    }

    /// <summary>Show what stops the draft being saved or tested, and go to the first of them.</summary>
    private void Refuse(IReadOnlyList<DraftProblem> problems, string before)
    {
        var (shown, first) = ShowProblems(problems);
        blocked = before;
        SayCaption(Things(Math.Max(shown, 1), selected: first is not null), error: true);

        if (first is not null)
        {
            first.BringIntoView();
            first.Focus();
        }
        else
        {
            errorBanner.BringIntoView();
        }
    }

    private void SetSaving(bool on, bool testing = false)
    {
        saving = on;
        saveButton.IsEnabled = !on;
        cancelButton.IsEnabled = !on;
        testButton.IsEnabled = !on;
        formScroller.IsEnabled = !on;
        saveLabel.Text = on && !testing ? "Saving…" : SaveText;
    }

    // ------------------------------------------------------------------ keys

    private void OnPreviewKey(object sender, KeyEventArgs e)
    {
        if (dragging is not null && e.Key == Key.Escape)
        {
            EndDrag(commit: false);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control && !chord.IsListening)
        {
            // Here rather than in OnKey: a focused Button — every step's action field is one —
            // treats Ctrl+Enter as a click and marks it handled, so the shortcut never bubbles up
            // and reopens the picker instead of adding a step. The hotkey field, while listening,
            // keeps it: Ctrl+Enter is a chord someone may want.
            AddStep();
            e.Handled = true;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        // Bubbling, so anything an inner control handled — a dropdown's Esc, the hotkey field
        // while listening — never reaches here.
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Save();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            RequestLeave(exits.Back);
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------ drag to reorder

    private void BeginDrag(StepCard card, MouseButtonEventArgs e)
    {
        if (saving || cards.Count < 2)
        {
            return;
        }

        dragging = card;
        dragStart = e.GetPosition(stepsPanel).Y;
        dragTarget = cards.IndexOf(card);
        card.RenderTransform = new TranslateTransform();
        card.Opacity = 0.7;
        Panel.SetZIndex(card, 1);
        card.Grip.CaptureMouse();
        e.Handled = true;
    }

    private void DragMove(MouseEventArgs e)
    {
        if (dragging is null)
        {
            return;
        }

        var y = e.GetPosition(stepsPanel).Y;
        ((TranslateTransform)dragging.RenderTransform).Y = y - dragStart;

        // Where it would land: after every other card whose middle is above the pointer.
        var others = cards.Where(c => c != dragging).ToList();
        var target = 0;
        double lineY = 0;

        foreach (var card in others)
        {
            var top = card.TranslatePoint(new Point(0, 0), stepsPanel).Y;

            if (y > top + (card.ActualHeight / 2))
            {
                target++;
                lineY = top + card.ActualHeight + 3;
            }
            else
            {
                if (target == others.IndexOf(card))
                {
                    lineY = top - 5;
                }

                break;
            }
        }

        dragTarget = target;
        insertion.Width = stepsPanel.ActualWidth;
        Canvas.SetTop(insertion, Math.Max(0, lineY));
        insertion.Visibility = Visibility.Visible;
    }

    private void EndDrag(bool commit)
    {
        if (dragging is not { } card)
        {
            return;
        }

        dragging = null;
        insertion.Visibility = Visibility.Collapsed;
        card.RenderTransform = Transform.Identity;
        card.Opacity = 1;
        Panel.SetZIndex(card, 0);

        if (card.Grip.IsMouseCaptured)
        {
            card.Grip.ReleaseMouseCapture();
        }

        if (commit)
        {
            MoveTo(card, Math.Clamp(dragTarget, 0, cards.Count - 1));
        }
    }

    // ------------------------------------------------------------------ layout

    private void OnWindowSize(object sender, SizeChangedEventArgs e) => ApplyWidth(e.NewSize.Width);

    /// <summary>Preview beside the form when there is room, below it when there is not.</summary>
    private void ApplyWidth(double width)
    {
        var narrow = width > 0 && width < NarrowWidth;

        if (narrow && narrowHolder.Content != paneCard)
        {
            wideHolder.Content = null;
            narrowHolder.Content = paneCard;
            narrowHolder.Visibility = Visibility.Visible;
            wideHolder.Visibility = Visibility.Collapsed;
            body.ColumnDefinitions[1].Width = new GridLength(0);
            body.ColumnDefinitions[2].Width = new GridLength(0);
        }
        else if (!narrow && wideHolder.Content != paneCard)
        {
            narrowHolder.Content = null;
            wideHolder.Content = paneCard;
            narrowHolder.Visibility = Visibility.Collapsed;
            wideHolder.Visibility = Visibility.Visible;
            body.ColumnDefinitions[1].Width = new GridLength(20);
            body.ColumnDefinitions[2].Width = new GridLength(280);
        }

        // Under 700 pixels the caption takes its own line rather than being squeezed.
        var wrap = width > 0 && width < FooterWrapWidth;
        SetColumnSpan(caption, wrap ? 2 : 1);
        SetRow(footerButtons, wrap ? 1 : 0);
        caption.Margin = wrap ? new Thickness(0, 0, 0, 8) : new Thickness(0, 0, 12, 0);
    }

    // ------------------------------------------------------------------ small parts

    private static ScrollViewer Scroller(UIElement? content)
    {
        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = content,
        };

        scroller.Resources.Add(typeof(ScrollBar), Fluent.SlimScrollBar());
        return scroller;
    }

    private static TextBlock Section(string text, bool first = false) => new()
    {
        Text = text,
        FontSize = Fluent.Type.Body,
        FontWeight = FontWeights.SemiBold,
        Foreground = Palette.Text,
        Margin = new Thickness(0, first ? 0 : 24, 0, 8),
    };

    private static TextBlock Small(string text) => new()
    {
        Text = text,
        FontSize = Fluent.Type.Caption,
        Foreground = Palette.Muted,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 6, 0, 0),
    };

    private static StackPanel ErrorSlot(out TextBlock text)
    {
        text = new TextBlock
        {
            FontSize = 12,
            Foreground = Palette.Danger,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(6, 0, 0, 0),
            MaxWidth = 460,
        };

        var slot = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 6, 0, 0),
        };

        slot.Children.Add(Fluent.Glyph(Fluent.Error, 12, Palette.Danger));
        slot.Children.Add(text);
        return slot;
    }

    /// <summary>A box with a hint behind it, the search field's trick.</summary>
    private static Grid Placeholder(TextBox box, string hint)
    {
        var text = new TextBlock
        {
            Text = hint,
            Foreground = Palette.Muted,
            FontSize = Fluent.Type.Body,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };

        void Sync() => text.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) => Sync();
        Sync();

        var grid = new Grid();
        grid.Children.Add(box);
        grid.Children.Add(text);
        return grid;
    }

    private static StackPanel LinkLine(string lead, string link, Action onClick)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = lead,
            FontSize = Fluent.Type.Body,
            Foreground = Palette.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        });
        row.Children.Add(Fluent.LinkButton(link, onClick));
        return row;
    }
}
