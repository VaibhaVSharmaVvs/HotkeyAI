using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Thirdkey.Core.Matching;

namespace Thirdkey.Ui;

/// <summary>One option in a <see cref="SearchDropdown"/>.</summary>
/// <param name="Value">What choosing it yields.</param>
/// <param name="Title">What it is called.</param>
/// <param name="Description">A line under the title, or null.</param>
/// <param name="Group">The heading it sits under when nothing is typed, or null.</param>
/// <param name="Note">A short note beside the title, such as "Not found on this PC", or null.</param>
/// <param name="NoteInk">The note's colour.</param>
internal sealed record DropdownItem(
    string Value,
    string Title,
    string? Description = null,
    string? Group = null,
    string? Note = null,
    Brush? NoteInk = null);

/// <summary>
/// A field that looks like an input and opens a searchable list: the builder's action, app and
/// long-choice pickers.
/// </summary>
/// <remarks>
/// A <see cref="Popup"/>, not an overlay window: an overlay takes the foreground from the
/// dashboard, and this is a part of the dashboard. Ranking is <see cref="FuzzyMatcher"/>'s, over
/// title and description; this class only draws the result and handles the keys, the same split
/// as <see cref="PickerWindow"/>.
/// </remarks>
internal sealed class SearchDropdown : Border
{
    private const double RowsHeight = 9 * 40;

    private IReadOnlyList<DropdownItem> items;
    private readonly bool searchable;
    private readonly string noun;
    private readonly string placeholder;
    private readonly Button fieldButton;
    private readonly TextBlock shown;
    private readonly Popup popup;
    private readonly TextBox query = new();
    private readonly ListBox list;
    private readonly TextBlock count;
    private readonly StackPanel noMatch;
    private readonly TextBlock noMatchText;

    /// <summary>Parallel to <see cref="list"/>'s items: null for a group heading.</summary>
    private readonly List<DropdownItem?> rows = [];

    private string? selected;
    private string? busy;

    /// <summary>Create a dropdown.</summary>
    /// <param name="items">The options, in display order.</param>
    /// <param name="placeholder">Shown while nothing is chosen.</param>
    /// <param name="searchable">Whether the popup has a search box.</param>
    /// <param name="searchPlaceholder">The search box's hint.</param>
    /// <param name="noun">Plural for the count, such as "actions".</param>
    /// <param name="onDescribe">
    /// When given, "No match" offers "Try another word, or describe it with AI." as a link to this.
    /// </param>
    /// <param name="footerText">A link under the list, such as "Browse for an app…", or null.</param>
    /// <param name="onFooter">What the link does. The popup closes first.</param>
    internal SearchDropdown(
        IReadOnlyList<DropdownItem> items,
        string placeholder,
        bool searchable,
        string searchPlaceholder,
        string noun,
        Action? onDescribe = null,
        string? footerText = null,
        Action? onFooter = null)
    {
        this.items = items;
        this.searchable = searchable;
        this.noun = noun;
        this.placeholder = placeholder;

        shown = new TextBlock
        {
            Text = placeholder,
            Foreground = Palette.Muted,
            FontSize = Fluent.Type.Body,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var inner = new Grid();
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(shown, 0);
        inner.Children.Add(shown);

        var chevron = Fluent.Glyph(Fluent.ChevronDown, 12, Palette.Muted);
        chevron.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(chevron, 1);
        inner.Children.Add(chevron);

        fieldButton = new Button
        {
            Content = inner,
            Padding = new Thickness(10, 8, 10, 8),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = Cursors.Hand,
            Template = FieldTemplate(),
            BorderBrush = Fluent.ElevationStroke(),
        };

        fieldButton.Click += (_, _) => Toggle();
        fieldButton.PreviewKeyDown += OnFieldKey;

        // Search box: the same field the dashboard's search uses.
        var searchRow = Fluent.SearchBox(query, searchPlaceholder);
        searchRow.Margin = new Thickness(10, 10, 10, 8);
        searchRow.Visibility = searchable ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(query, searchPlaceholder);
        query.TextChanged += (_, _) => Fill();

        list = new ListBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            // Focus stays in the search box, as in the picker overlay. Without a search box the
            // list takes focus itself so the keys still have somewhere to go.
            Focusable = !searchable,
            ItemContainerStyle = RowStyle(),
            // One row fewer when there is a link below, so that the popup stays the same height.
            MaxHeight = footerText is null ? RowsHeight : RowsHeight - 40,
            Margin = new Thickness(0, searchable ? 0 : 6, 0, 4),
        };

        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        list.Resources.Add(typeof(ScrollBar), Fluent.SlimScrollBar());
        AutomationProperties.SetName(list, noun);

        noMatchText = new TextBlock
        {
            Foreground = Palette.Muted,
            FontSize = Fluent.Type.Body,
            TextWrapping = TextWrapping.Wrap,
        };

        noMatch = new StackPanel { Margin = new Thickness(14, 6, 14, 8), Visibility = Visibility.Collapsed };
        noMatch.Children.Add(noMatchText);

        if (onDescribe is not null)
        {
            noMatch.Children.Add(Fluent.LinkButton(
                "Try another word, or describe it with AI.",
                () =>
                {
                    popup!.IsOpen = false;
                    onDescribe();
                }));
        }

        count = new TextBlock
        {
            Foreground = Palette.Muted,
            FontSize = Fluent.Type.Caption,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var footer = new Grid { Margin = new Thickness(14, 6, 14, 10) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(count, 0);
        footer.Children.Add(count);

        var hints = Fluent.HintBar(
            Fluent.KeyHint("↑↓", "move"),
            Fluent.KeyHint("Enter", "choose"),
            Fluent.KeyHint("Esc", "close"));
        hints.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(hints, 1);
        footer.Children.Add(hints);

        var stack = new StackPanel();
        stack.Children.Add(searchRow);
        stack.Children.Add(new Border { Height = 1, Background = Palette.Edge });
        stack.Children.Add(list);
        stack.Children.Add(noMatch);

        if (footerText is not null && onFooter is not null)
        {
            var link = Fluent.LinkButton(
                footerText,
                () =>
                {
                    popup!.IsOpen = false;
                    onFooter();
                });

            link.Margin = new Thickness(14, 4, 14, 10);
            link.HorizontalAlignment = HorizontalAlignment.Left;
            stack.Children.Add(link);
        }

        stack.Children.Add(new Border { Height = 1, Background = Palette.Edge });
        stack.Children.Add(footer);

        var card = Fluent.Card(stack);
        // A Windows 11 flyout: the flyout fill, a hairline, a soft shadow. The margin is room for
        // the shadow inside the transparent popup, and the offsets below take it back out.
        card.Background = Palette.Flyout;
        card.BorderBrush = Palette.CardStroke;
        card.Margin = new Thickness(12);
        card.Effect = Fluent.FlyoutShadow(12);
        card.PreviewKeyDown += OnPopupKey;

        popup = new Popup
        {
            PlacementTarget = fieldButton,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            VerticalOffset = -8,
            HorizontalOffset = -12,
            Child = card,
        };

        popup.Opened += (_, _) => AutomationProperties.SetItemStatus(fieldButton, "expanded");
        popup.Closed += (_, _) =>
        {
            AutomationProperties.SetItemStatus(fieldButton, "collapsed");
            Closed?.Invoke();
        };

        var host = new Grid();
        host.Children.Add(fieldButton);
        host.Children.Add(popup);
        Child = host;
    }

    /// <summary>Raised when the user picks an option. Not raised for <see cref="SelectedValue"/> writes.</summary>
    internal event Action<DropdownItem>? Chosen;

    /// <summary>Raised each time the popup opens.</summary>
    internal event Action? Opened;

    /// <summary>Raised whenever the popup closes, chosen or not. Marks the field as visited.</summary>
    internal event Action? Closed;

    /// <summary>The button that is the closed field, for focus and accessible naming.</summary>
    internal Button Field => fieldButton;

    /// <summary>Whether the popup is showing.</summary>
    internal bool IsOpen => popup.IsOpen;

    /// <summary>
    /// The chosen option's value. Setting it shows that option without raising
    /// <see cref="Chosen"/>; a value not among the options is shown as-is.
    /// </summary>
    internal string? SelectedValue
    {
        get => selected;
        set
        {
            selected = value;
            var match = items.FirstOrDefault(i => string.Equals(i.Value, value, StringComparison.Ordinal));

            if (value is null or "")
            {
                shown.Text = placeholder;
                shown.Foreground = Palette.Muted;
            }
            else
            {
                shown.Text = match?.Title ?? value;
                shown.Foreground = Palette.Text;
            }
        }
    }

    /// <summary>The chosen option's title, or null.</summary>
    internal string? SelectedTitle =>
        items.FirstOrDefault(i => string.Equals(i.Value, selected, StringComparison.Ordinal))?.Title;

    /// <summary>Show the field's border as in error, or back at rest.</summary>
    internal void SetError(bool error) => fieldButton.BorderBrush = error ? Palette.Danger : Fluent.ElevationStroke();

    /// <summary>Open the popup with the search box focused.</summary>
    internal void Open()
    {
        if (popup.IsOpen)
        {
            return;
        }

        query.Text = "";
        Fill();

        if (popup.Child is FrameworkElement card)
        {
            card.MinWidth = Math.Max(fieldButton.ActualWidth, 340);
            card.MaxWidth = Math.Max(fieldButton.ActualWidth, 460);
        }

        popup.IsOpen = true;
        Opened?.Invoke();

        // After the popup has a window to hold focus.
        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                if (searchable)
                {
                    query.Focus();
                    Keyboard.Focus(query);
                }
                else
                {
                    list.Focus();
                    Keyboard.Focus(list);
                }
            }),
            System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>
    /// Replace the options, keeping what is typed, chosen and highlighted.
    /// </summary>
    /// <param name="options">The new options, in display order.</param>
    /// <param name="stillLooking">Shown in place of the count while more may come, or null.</param>
    internal void SetItems(IReadOnlyList<DropdownItem> options, string? stillLooking)
    {
        items = options;
        busy = stillLooking;
        SelectedValue = selected;

        if (popup.IsOpen)
        {
            Fill(list.SelectedIndex >= 0 && list.SelectedIndex < rows.Count
                ? rows[list.SelectedIndex]?.Value
                : null);
        }
    }

    private void Toggle()
    {
        if (popup.IsOpen)
        {
            Close(refocus: true);
        }
        else
        {
            Open();
        }
    }

    private void Close(bool refocus)
    {
        popup.IsOpen = false;

        if (refocus)
        {
            fieldButton.Focus();
        }
    }

    private void OnFieldKey(object sender, KeyEventArgs e)
    {
        var alt = e.Key == Key.System && e.SystemKey == Key.Down
            && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);

        if (e.Key == Key.F4 || alt)
        {
            Open();
            e.Handled = true;
        }
    }

    private void OnPopupKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                Move(1);
                e.Handled = true;
                break;

            case Key.Up:
                Move(-1);
                e.Handled = true;
                break;

            case Key.PageDown:
                Move(9);
                e.Handled = true;
                break;

            case Key.PageUp:
                Move(-9);
                e.Handled = true;
                break;

            case Key.N when Keyboard.Modifiers == ModifierKeys.Control:
                Move(1);
                e.Handled = true;
                break;

            case Key.P when Keyboard.Modifiers == ModifierKeys.Control:
                Move(-1);
                e.Handled = true;
                break;

            case Key.Enter:
                Accept();
                e.Handled = true;
                break;

            // Handled, so Esc closes only this and never also leaves the builder.
            case Key.Escape:
                Close(refocus: true);
                e.Handled = true;
                break;

            case Key.Tab:
                Close(refocus: true);
                fieldButton.MoveFocus(new TraversalRequest(
                    Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)
                        ? FocusNavigationDirection.Previous
                        : FocusNavigationDirection.Next));
                e.Handled = true;
                break;

            default:
                break;
        }
    }

    private void Move(int delta)
    {
        if (rows.All(r => r is null))
        {
            return;
        }

        var index = list.SelectedIndex < 0 ? (delta > 0 ? -1 : rows.Count) : list.SelectedIndex;
        var step = Math.Sign(delta);
        var remaining = Math.Abs(delta);
        var last = list.SelectedIndex;

        // Clamped, not wrapped, and headings are skipped: as in the picker overlay.
        while (remaining > 0)
        {
            index += step;

            if (index < 0 || index >= rows.Count)
            {
                break;
            }

            if (rows[index] is not null)
            {
                last = index;
                remaining--;
            }
        }

        if (last >= 0)
        {
            list.SelectedIndex = last;
            list.ScrollIntoView(list.Items[last]);
        }
    }

    private void Accept()
    {
        if (list.SelectedIndex >= 0 && list.SelectedIndex < rows.Count && rows[list.SelectedIndex] is { } item)
        {
            Choose(item);
        }
    }

    /// <summary>Choose the option with this value, as if the user had clicked it.</summary>
    internal void Choose(string value)
    {
        if (items.FirstOrDefault(i => string.Equals(i.Value, value, StringComparison.Ordinal)) is { } item)
        {
            Choose(item);
        }
    }

    private void Choose(DropdownItem item)
    {
        SelectedValue = item.Value;
        Close(refocus: true);
        Chosen?.Invoke(item);
    }

    private void Fill(string? highlighted = null)
    {
        list.Items.Clear();
        rows.Clear();

        var text = query.Text.Trim();

        if (text.Length == 0)
        {
            string? group = null;

            foreach (var item in items)
            {
                if (item.Group is { } heading && heading != group)
                {
                    group = heading;
                    AddHeading(heading);
                }

                AddRow(item, [], showGroup: false);
            }
        }
        else
        {
            // Title and description, ranked by Core. Positions past the title belong to the
            // description, offset by the separating space.
            var candidates = items.Select(i => $"{i.Title} {i.Description}").ToList();

            foreach (var (index, result) in FuzzyMatcher.Rank(candidates, text))
            {
                AddRow(items[index], result.Positions, showGroup: true);
            }
        }

        var found = rows.Count(r => r is not null);
        noMatch.Visibility = found == 0 ? Visibility.Visible : Visibility.Collapsed;
        noMatchText.Text = $"No {Singular} matches “{text}”.";
        count.Text = busy ?? $"{found} {noun}";

        var first = rows.FindIndex(r => r is not null);
        var current = rows.FindIndex(r => r is not null && string.Equals(r.Value, selected, StringComparison.Ordinal));
        var kept = highlighted is null
            ? -1
            : rows.FindIndex(r => r is not null && string.Equals(r.Value, highlighted, StringComparison.Ordinal));
        var pick = kept >= 0 ? kept : text.Length == 0 && current >= 0 ? current : first;

        if (pick >= 0)
        {
            list.SelectedIndex = pick;
            list.ScrollIntoView(list.Items[pick]);
        }
    }

    private string Singular => noun.EndsWith('s') ? noun[..^1] : noun;

    private void AddHeading(string heading)
    {
        list.Items.Add(new ListBoxItem
        {
            Content = new TextBlock
            {
                Text = heading,
                Foreground = Palette.Muted,
                FontSize = Fluent.Type.Caption,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(4, 6, 4, 0),
            },
            IsEnabled = false,
            Focusable = false,
            Template = HeadingTemplate(),
        });

        rows.Add(null);
    }

    private void AddRow(DropdownItem item, IReadOnlyList<int> positions, bool showGroup)
    {
        var titleLength = item.Title.Length;

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = Fluent.Highlighted(
            item.Title, [.. positions.Where(p => p < titleLength)], Palette.Text, 13);
        top.Children.Add(title);

        var right = item.Note ?? (showGroup ? item.Group : null);

        if (right is not null)
        {
            var note = new TextBlock
            {
                Text = right,
                FontSize = Fluent.Type.Caption,
                Foreground = item.Note is not null ? item.NoteInk ?? Palette.Muted : Palette.Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
            };

            Grid.SetColumn(note, 1);
            top.Children.Add(note);
        }

        var stack = new StackPanel();
        stack.Children.Add(top);

        if (item.Description is { Length: > 0 } description)
        {
            stack.Children.Add(Fluent.Highlighted(
                description,
                [.. positions.Where(p => p > titleLength).Select(p => p - titleLength - 1)],
                Palette.Muted,
                11.5));
        }

        var row = new ListBoxItem { Content = stack, Focusable = false };
        AutomationProperties.SetName(
            row,
            string.Join(", ", new[] { item.Title, item.Group }.Where(s => s is { Length: > 0 }))
            + (item.Description is { Length: > 0 } d ? $". {d}" : ""));

        row.PreviewMouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Choose(item);
        };

        list.Items.Add(row);
        rows.Add(item);
    }

    private static ControlTemplate FieldTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "shell");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.BackgroundProperty, Palette.Field);
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(Control.BorderBrush))
        {
            RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
        });
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding(nameof(Control.Padding))
        {
            RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
        });

        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        border.AppendChild(presenter);

        var template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = border };

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.FieldHover, "shell"));
        template.Triggers.Add(hover);

        var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focused.Setters.Add(new Setter(Border.BorderBrushProperty, Palette.Accent, "shell"));
        template.Triggers.Add(focused);

        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "shell"));
        template.Triggers.Add(off);

        return template;
    }

    private static ControlTemplate HeadingTemplate()
    {
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.MarginProperty, new Thickness(12, 2, 12, 2));
        return new ControlTemplate(typeof(ListBoxItem)) { VisualTree = presenter };
    }

    private static Style RowStyle()
    {
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(Control.TemplateProperty, RowTemplate()));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        return style;
    }

    /// <summary>The picker overlay's row, so a selected item looks the same in both places.</summary>
    private static ControlTemplate RowTemplate() =>
        PickerWindow.SelectionRowTemplate(new Thickness(4, 1, 4, 1), new Thickness(12, 7, 10, 7));
}
