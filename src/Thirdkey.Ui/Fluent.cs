using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Thirdkey.Ui;

/// <summary>
/// The controls the app is built from, drawn the way Windows 11 draws them.
/// </summary>
/// <remarks>
/// Hand-built because WPF ships none of them in this shape: there is no toggle switch, no
/// search box, and the stock Button and CheckBox carry Windows 7 chrome. Every template here is a
/// WinUI 3 control's look — standard, accent and subtle buttons, the toggle switch, the text box
/// with its strong bottom line, the InfoBar — assembled with <see cref="FrameworkElementFactory"/>
/// and coloured only from <see cref="Palette"/>, so light and dark are one switch.
/// <para>
/// Shape follows Fluent: 4px corners on controls, 8px on cards, dialogs and flyouts, 1px strokes
/// rather than glows. Focus is a 2px accent ring drawn outside the control and only for keyboard
/// focus, through <c>FocusVisualStyle</c>, which is how Windows shows it.
/// </para>
/// <para>
/// Every icon is decorative and sits beside a word. Segoe Fluent Icons ships with Windows 11 and
/// MDL2 with Windows 10, and naming both lets WPF fall back — but a machine with neither renders
/// empty boxes, and the app must still be usable then.
/// </para>
/// </remarks>
internal static class Fluent
{
    /// <summary>Segoe Fluent Icons, falling back to the Windows 10 set.</summary>
    private static readonly FontFamily IconFont =
        new("Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <summary>Body text: Segoe UI Variable's text cut, or Segoe UI where it is absent.</summary>
    internal static FontFamily UiFont { get; } = new("Segoe UI Variable Text, Segoe UI");

    /// <summary>Titles: the display cut, tuned for large sizes.</summary>
    internal static FontFamily DisplayFont { get; } = new("Segoe UI Variable Display, Segoe UI");

    /// <summary>
    /// Monospace, for the technical views only — a plan, a transcript, a diff — where columns
    /// have to line up. Never for a hotkey.
    /// </summary>
    internal static FontFamily MonoFont { get; } = new("Cascadia Mono, Consolas");

    /// <summary>The Fluent type ramp, in WPF units.</summary>
    internal static class Type
    {
        internal const double Caption = 12;
        internal const double Body = 14;
        internal const double Subtitle = 20;
        internal const double Title = 28;
    }

    // Code points as explicit escapes, not as pasted characters. Written literally they are
    // private-use characters that no editor renders and no diff shows; an escape is greppable and
    // can be checked against the Segoe MDL2 chart. Names on the right are the chart's.
    internal const string Refresh = "\uE72C";       // Refresh
    internal const string Folder = "\uE8B7";        // FolderOpen
    internal const string Document = "\uE8A5";      // Document
    internal const string Search = "\uE721";        // Search
    internal const string ChevronDown = "\uE70D";   // ChevronDown
    internal const string Back = "\uE72B";          // Back
    internal const string Tick = "\uE73E";          // CheckMark
    internal const string Cross = "\uE711";         // Cancel
    internal const string Keyboard = "\uE765";      // KeyboardClassic
    internal const string Play = "\uE768";          // Play
    internal const string History = "\uE81C";       // History
    internal const string Repair = "\uE90F";        // Repair
    internal const string Read = "\uE7C3";          // Page
    internal const string Add = "\uE710";           // Add
    internal const string Alert = "\uE7BA";         // Warning
    internal const string Info = "\uE946";          // Info
    internal const string Error = "\uE783";         // ErrorBadge
    internal const string Setting = "\uE713";       // Setting
    internal const string Help = "\uE897";          // Help
    internal const string Edit = "\uE70F";          // Edit
    internal const string Copy = "\uE8C8";          // Copy
    internal const string Up = "\uE74A";            // Up
    internal const string Down = "\uE74B";          // Down
    internal const string Gripper = "\uE784";       // GripperBarVertical
    internal const string Code = "\uE943";          // Code
    internal const string Delete = "\uE74D";        // Delete (the bin)
    internal const string Remove = "\uE738";        // Remove (minus)
    internal const string More = "\uE712";          // More (the horizontal ellipsis)
    internal const string Power = "\uE7E8";         // PowerButton
    internal const string StatusOk = "\uEC61";      // CompletedSolid
    internal const string StatusWarn = "\uE814";    // IncidentTriangle

    /// <summary>A decorative glyph. Never the only thing saying what something does.</summary>
    internal static TextBlock Glyph(string code, double size = 14, Brush? ink = null) => new()
    {
        Text = code,
        FontFamily = IconFont,
        FontSize = size,
        Foreground = ink ?? Palette.Text,
        VerticalAlignment = VerticalAlignment.Center,
    };

    // ----------------------------- motion -----------------------------

    /// <summary>
    /// How this application moves: fast, and out of the way.
    /// </summary>
    /// <remarks>
    /// Everything is under a quarter of a second and eases out, never in: an ease-in delays the
    /// first frame, which is the frame the user is watching. Only opacity and transforms animate,
    /// except the row reveal below, which is short and explains what happened.
    /// </remarks>
    internal static class Motion
    {
        /// <summary>Hover and colour shifts.</summary>
        internal static readonly Duration Quick = new(TimeSpan.FromMilliseconds(120));

        /// <summary>Switches, chevrons, anything the user just clicked.</summary>
        internal static readonly Duration Snap = new(TimeSpan.FromMilliseconds(170));

        /// <summary>Overlays and panels arriving.</summary>
        internal static readonly Duration Enter = new(TimeSpan.FromMilliseconds(200));

        /// <summary>Decelerating hard, so movement starts immediately and settles softly.</summary>
        internal static IEasingFunction Ease { get; } =
            new CubicEase { EasingMode = EasingMode.EaseOut };

        /// <summary>Fade something in, from wherever it currently is.</summary>
        internal static void FadeIn(UIElement element, Duration over)
        {
            ArgumentNullException.ThrowIfNull(element);

            element.BeginAnimation(
                UIElement.OpacityProperty,
                new DoubleAnimation(element.Opacity, 1, over) { EasingFunction = Ease });
        }

        /// <summary>Turn something, in place.</summary>
        internal static void RotateTo(UIElement element, double degrees, Duration over)
        {
            ArgumentNullException.ThrowIfNull(element);

            if (element.RenderTransform is not RotateTransform turn)
            {
                turn = new RotateTransform(0);
                element.RenderTransformOrigin = new Point(0.5, 0.5);
                element.RenderTransform = turn;
            }

            turn.BeginAnimation(
                RotateTransform.AngleProperty,
                new DoubleAnimation(degrees, over) { EasingFunction = Ease });
        }

        /// <summary>
        /// Reveal or hide a panel by its own height.
        /// </summary>
        /// <remarks>
        /// Measured at the width it will be laid out at, and released back to automatic height on
        /// arrival, so a panel that later grows is not pinned to the height it opened at.
        /// </remarks>
        internal static void Reveal(FrameworkElement panel, bool open, Action? onClosed = null)
        {
            ArgumentNullException.ThrowIfNull(panel);

            if (open)
            {
                panel.Visibility = Visibility.Visible;

                var width = panel.ActualWidth;

                if (width <= 0 && panel.Parent is FrameworkElement parent && parent.ActualWidth > 0)
                {
                    width = Math.Max(0, parent.ActualWidth - panel.Margin.Left - panel.Margin.Right);
                }

                panel.Measure(new Size(
                    width > 0 ? width : double.PositiveInfinity, double.PositiveInfinity));

                var target = panel.DesiredSize.Height;
                var grow = new DoubleAnimation(0, target, Snap) { EasingFunction = Ease };

                grow.Completed += (_, _) =>
                {
                    panel.BeginAnimation(FrameworkElement.HeightProperty, null);
                    panel.Height = double.NaN;
                };

                panel.BeginAnimation(FrameworkElement.HeightProperty, grow);
                panel.BeginAnimation(
                    UIElement.OpacityProperty, new DoubleAnimation(0, 1, Snap) { EasingFunction = Ease });
                return;
            }

            // Exits are faster than entrances. Leaving should not be something you wait for.
            var shrink = new DoubleAnimation(panel.ActualHeight, 0, Quick) { EasingFunction = Ease };

            shrink.Completed += (_, _) =>
            {
                panel.Visibility = Visibility.Collapsed;
                panel.BeginAnimation(FrameworkElement.HeightProperty, null);
                panel.Height = double.NaN;
                onClosed?.Invoke();
            };

            panel.BeginAnimation(FrameworkElement.HeightProperty, shrink);
            panel.BeginAnimation(
                UIElement.OpacityProperty, new DoubleAnimation(1, 0, Quick) { EasingFunction = Ease });
        }
    }

    // ----------------------------- windows -----------------------------

    /// <summary>
    /// Dress a window as a Windows 11 app window: theme font and colours, a title bar that
    /// matches light or dark, and Mica behind it where Windows can draw it.
    /// </summary>
    /// <remarks>
    /// Mica needs Windows 11 22H2, hardware rendering and no high-contrast theme. Where any of
    /// those is missing the window keeps the solid base colour it was given here, which is the
    /// same colour Mica falls back to when the window is inactive — so an older machine sees the
    /// app it would have seen anyway, never a black window.
    /// </remarks>
    internal static void Chrome(Window window, bool mica = true)
    {
        ArgumentNullException.ThrowIfNull(window);

        window.FontFamily = UiFont;
        window.FontSize = Type.Body;
        window.Background = Palette.Surface;
        window.Foreground = Palette.Text;

        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            Thirdkey.Windows.WindowTheme.UseTitleBar(handle, dark: !Palette.IsLight);

            // Tier 0 is software rendering (a remote session, a broken driver), where a
            // transparent client area composites as black rather than as Mica.
            var hardware = (RenderCapability.Tier >> 16) > 0;

            if (mica && hardware && !SystemParameters.HighContrast
                && Thirdkey.Windows.WindowTheme.TryUseMica(handle)
                && HwndSource.FromHwnd(handle) is { CompositionTarget: { } target })
            {
                target.BackgroundColor = Colors.Transparent;
                window.Background = Brushes.Transparent;
            }
        };
    }

    // ----------------------------- focus -----------------------------

    /// <summary>
    /// The keyboard focus ring: 2px of accent, a pixel clear of the control, following its corners.
    /// </summary>
    /// <remarks>
    /// A focus visual rather than a trigger on <c>IsKeyboardFocused</c>, because WPF shows a focus
    /// visual only when focus arrived from the keyboard. A ring that also appears on every mouse
    /// click is noise; Windows draws it only for people navigating by keyboard.
    /// </remarks>
    internal static Style FocusRing(double radius = 4)
    {
        var ring = new FrameworkElementFactory(typeof(Border));
        ring.SetValue(Border.BorderBrushProperty, Palette.Accent);
        ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius + 3));
        ring.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
        ring.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

        var style = new Style(typeof(Control));
        style.Setters.Add(new Setter(
            Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = ring }));
        return style;
    }

    // ----------------------------- toggle switch -----------------------------

    /// <summary>
    /// A Windows 11 toggle switch.
    /// </summary>
    /// <remarks>
    /// A templated <see cref="ToggleButton"/> rather than a CheckBox with a new look, so it reports
    /// itself to UI Automation as the toggle it is — and driven by Checked and Unchecked rather
    /// than Click, because Click does not fire when UI Automation toggles it.
    /// </remarks>
    internal static ToggleButton Switch(bool on, Action<bool> changed, string? tooltip = null)
    {
        var toggle = new ToggleButton
        {
            IsChecked = on,
            Width = 40,
            Height = 20,
            Cursor = Cursors.Hand,
            Focusable = true,
            ToolTip = tooltip,
            VerticalAlignment = VerticalAlignment.Center,
            Template = SwitchTemplate(),
            FocusVisualStyle = FocusRing(10),
        };

        toggle.Checked += (_, _) => changed(true);
        toggle.Unchecked += (_, _) => changed(false);
        return toggle;
    }

    private static ControlTemplate SwitchTemplate()
    {
        var track = new FrameworkElementFactory(typeof(Border), "track");
        track.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        track.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        track.SetValue(Border.BorderBrushProperty, Palette.StrongStroke);
        track.SetValue(Border.BorderThicknessProperty, new Thickness(1));

        var thumb = new FrameworkElementFactory(typeof(Ellipse), "thumb");
        thumb.SetValue(FrameworkElement.WidthProperty, 12.0);
        thumb.SetValue(FrameworkElement.HeightProperty, 12.0);
        thumb.SetValue(Shape.FillProperty, Palette.Muted);
        thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        thumb.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        thumb.SetValue(FrameworkElement.MarginProperty, new Thickness(3, 0, 0, 0));

        track.AppendChild(thumb);

        var template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = track };

        var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Border.BackgroundProperty, Palette.Accent, "track"));
        on.Setters.Add(new Setter(Border.BorderBrushProperty, Palette.Accent, "track"));
        on.Setters.Add(new Setter(Shape.FillProperty, Palette.OnAccent, "thumb"));
        on.Setters.Add(new Setter(
            FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "thumb"));
        on.Setters.Add(new Setter(
            FrameworkElement.MarginProperty, new Thickness(0, 0, 3, 0), "thumb"));
        template.Triggers.Add(on);

        // The thumb grows under the pointer, as WinUI's does.
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(FrameworkElement.WidthProperty, 14.0, "thumb"));
        hover.Setters.Add(new Setter(FrameworkElement.HeightProperty, 14.0, "thumb"));
        template.Triggers.Add(hover);

        var offHover = new MultiTrigger();
        offHover.Conditions.Add(new System.Windows.Condition(UIElement.IsMouseOverProperty, true));
        offHover.Conditions.Add(new System.Windows.Condition(ToggleButton.IsCheckedProperty, false));
        offHover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.SubtleHover, "track"));
        template.Triggers.Add(offHover);

        var onHover = new MultiTrigger();
        onHover.Conditions.Add(new System.Windows.Condition(UIElement.IsMouseOverProperty, true));
        onHover.Conditions.Add(new System.Windows.Condition(ToggleButton.IsCheckedProperty, true));
        onHover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.AccentHover, "track"));
        onHover.Setters.Add(new Setter(Border.BorderBrushProperty, Palette.AccentHover, "track"));
        template.Triggers.Add(onHover);

        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "track"));
        template.Triggers.Add(off);

        return template;
    }

    /// <summary>
    /// A switch with its "On"/"Off" label to the left, the way a Settings card shows one.
    /// </summary>
    /// <remarks>The label is visual; the switch's own name and state are what UI Automation reads.</remarks>
    internal static StackPanel LabelledSwitch(ToggleButton toggle)
    {
        ArgumentNullException.ThrowIfNull(toggle);

        var label = new TextBlock
        {
            FontSize = Type.Body,
            Foreground = Palette.Text,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
            MinWidth = 24,
        };

        void Sync() => label.Text = toggle.IsChecked == true ? "On" : "Off";
        toggle.Checked += (_, _) => Sync();
        toggle.Unchecked += (_, _) => Sync();
        Sync();

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(label);
        row.Children.Add(toggle);
        return row;
    }

    // ----------------------------- buttons -----------------------------

    /// <summary>
    /// A standard button with a glyph and a word. <paramref name="ink"/> colours the glyph only:
    /// Fluent buttons keep their text in the text colour.
    /// </summary>
    internal static Button IconButton(
        string glyph, string text, Action onClick, Brush? ink = null, string? tooltip = null)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(Glyph(glyph, 14, ink ?? Palette.Text));
        content.Children.Add(new TextBlock
        {
            Text = text,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = Type.Body,
        });

        var button = StandardButton(content, text, onClick);
        button.ToolTip = tooltip;
        return button;
    }

    /// <summary>A standard button with only a word: Close, Cancel.</summary>
    internal static Button TextButton(string text, Action onClick, Brush? ink = null)
    {
        var button = StandardButton(
            new TextBlock { Text = text, FontSize = Type.Body, VerticalAlignment = VerticalAlignment.Center },
            text,
            onClick);

        button.Foreground = ink ?? Palette.Text;
        return button;
    }

    private static Button StandardButton(object content, string name, Action onClick)
    {
        var button = new Button
        {
            Content = content,
            Foreground = Palette.Text,
            Padding = new Thickness(12, 5, 12, 6),
            MinHeight = 32,
            MinWidth = 80,
            Margin = new Thickness(0, 0, 8, 0),
            Cursor = Cursors.Hand,
            Template = StandardTemplate(),
            FocusVisualStyle = FocusRing(),
        };

        // Named explicitly. WPF derives a button's accessible name from its content, and panel
        // content leaves it reaching a screen reader as an unnamed control.
        System.Windows.Automation.AutomationProperties.SetName(button, name);

        button.Click += (_, _) => onClick();
        return button;
    }

    /// <summary>
    /// A subtle button with only a glyph: transparent until the pointer is over it. Needs a
    /// tooltip, and always has one, which is also its accessible name.
    /// </summary>
    internal static Button GlyphButton(
        string glyph, string tooltip, Action onClick, Brush? ink = null)
    {
        var button = new Button
        {
            Content = Glyph(glyph, 16, ink ?? Palette.Text),
            Foreground = ink ?? Palette.Text,
            Width = 36,
            Height = 32,
            Padding = new Thickness(0),
            Margin = new Thickness(2, 0, 0, 0),
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Template = SubtleTemplate(),
            FocusVisualStyle = FocusRing(),
        };

        System.Windows.Automation.AutomationProperties.SetName(button, tooltip);

        button.Click += (_, _) => onClick();
        return button;
    }

    /// <summary>
    /// The standard button: a quiet fill, a hairline that is a shade heavier along the bottom,
    /// 4px corners. Used for every button that is not the one primary action.
    /// </summary>
    internal static ControlTemplate StandardTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "bg");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.BackgroundProperty, Palette.Field);
        border.SetValue(Border.BorderBrushProperty, ElevationStroke());
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetBinding(Border.PaddingProperty, Templated(nameof(Control.Padding)));

        var presenter = new FrameworkElementFactory(typeof(ContentPresenter), "content");
        presenter.SetBinding(FrameworkElement.HorizontalAlignmentProperty,
            Templated(nameof(Control.HorizontalContentAlignment)));
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);

        var template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = border };

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.FieldHover, "bg"));
        template.Triggers.Add(hover);

        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, Palette.RaisedHover, "bg"));
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.8, "content"));
        template.Triggers.Add(pressed);

        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "bg"));
        template.Triggers.Add(off);

        return template;
    }

    /// <summary>The subtle button: no fill or stroke until hovered.</summary>
    internal static ControlTemplate SubtleTemplate(double radius = 4)
    {
        var border = new FrameworkElementFactory(typeof(Border), "bg");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetBinding(Border.PaddingProperty, Templated(nameof(Control.Padding)));

        var presenter = new FrameworkElementFactory(typeof(ContentPresenter), "content");
        presenter.SetBinding(FrameworkElement.HorizontalAlignmentProperty,
            Templated(nameof(Control.HorizontalContentAlignment)));
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);

        var template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = border };

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.SubtleHover, "bg"));
        template.Triggers.Add(hover);

        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, Palette.SubtlePressed, "bg"));
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.75, "content"));
        template.Triggers.Add(pressed);

        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.35, "bg"));
        template.Triggers.Add(off);

        return template;
    }

    /// <summary>
    /// The control stroke: the edge colour, a shade heavier along the bottom pixel.
    /// </summary>
    /// <remarks>
    /// WinUI's ControlElevationBorderBrush. Absolute mapping over the first pixel, flipped to the
    /// bottom, so it is one pixel whatever the control's height.
    /// </remarks>
    internal static Brush ElevationStroke() => BottomEdgeStroke(Palette.Edge, Palette.EdgeBottom, 1);

    /// <summary>The text box stroke: the edge colour with a strong bottom line.</summary>
    internal static Brush InputStroke => BottomEdgeStroke(Palette.Edge, Palette.StrongStroke, 1);

    /// <summary>The text box stroke while typing: a 2px accent bottom line.</summary>
    private static Brush InputFocusStroke => BottomEdgeStroke(Palette.Edge, Palette.Accent, 2);

    private static LinearGradientBrush BottomEdgeStroke(Brush rest, Brush bottom, double pixels)
    {
        var restColour = ((SolidColorBrush)rest).Color;
        var bottomColour = ((SolidColorBrush)bottom).Color;

        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, pixels + 1),
            RelativeTransform = new ScaleTransform(1, -1, 0, 0.5),
            GradientStops =
            {
                new GradientStop(bottomColour, 0),
                new GradientStop(bottomColour, pixels / (pixels + 1)),
                new GradientStop(restColour, pixels / (pixels + 1)),
                new GradientStop(restColour, 1),
            },
        };

        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// The accent button: the one action on a screen or dialog that commits to something.
    /// </summary>
    /// <remarks>
    /// There is never more than one. Text only, like WinUI's, unless <paramref name="showGlyph"/>
    /// asks for the glyph — the dashboard's "New automation", where the plus earns its place. The
    /// content is always a panel of glyph then label, so callers can reach the label to relabel it.
    /// </remarks>
    internal static Button Primary(string text, string glyph, Action onClick, bool showGlyph = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Glyph(glyph, 14, Palette.OnAccent);
        icon.Margin = new Thickness(0, 0, 8, 0);
        icon.Visibility = showGlyph ? Visibility.Visible : Visibility.Collapsed;
        content.Children.Add(icon);
        content.Children.Add(new TextBlock
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = Type.Body,
        });

        var button = new Button
        {
            Content = content,
            Foreground = Palette.OnAccent,
            Padding = new Thickness(12, 5, 12, 6),
            MinHeight = 32,
            MinWidth = 80,
            Margin = new Thickness(8, 0, 0, 0),
            Cursor = Cursors.Hand,
            Template = AccentTemplate(),
            FocusVisualStyle = FocusRing(),
        };

        System.Windows.Automation.AutomationProperties.SetName(button, text);

        button.Click += (_, _) => onClick();
        return button;
    }

    private static ControlTemplate AccentTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "bg");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.BackgroundProperty, Palette.Accent);
        border.SetBinding(Border.PaddingProperty, Templated(nameof(Control.Padding)));

        var presenter = new FrameworkElementFactory(typeof(ContentPresenter), "content");
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);

        var template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = border };

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.AccentHover, "bg"));
        template.Triggers.Add(hover);

        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, Palette.AccentPressed, "bg"));
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.85, "content"));
        template.Triggers.Add(pressed);

        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(Border.BackgroundProperty, Palette.Disabled, "bg"));
        template.Triggers.Add(off);

        return template;
    }

    /// <summary>
    /// A standard button whose text takes a meaning colour — Discard in red. Kept as its own
    /// entry point for the dialogs where nothing may look like the default.
    /// </summary>
    internal static ControlTemplate OutlineButtonTemplate(Brush ink)
    {
        _ = ink;
        return StandardTemplate();
    }

    /// <summary>A quiet text-only button in the accent colour, underlined under the pointer.</summary>
    internal static Button LinkButton(string text, Action onClick, double fontSize = Type.Body)
    {
        ArgumentNullException.ThrowIfNull(onClick);

        var label = new TextBlock
        {
            Text = text,
            Foreground = Palette.AccentText,
            FontSize = fontSize,
            TextWrapping = TextWrapping.Wrap,
        };

        var button = new Button
        {
            Content = label,
            Padding = new Thickness(4, 5, 4, 6),
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            Template = SubtleTemplate(),
            FocusVisualStyle = FocusRing(),
        };

        System.Windows.Automation.AutomationProperties.SetName(button, text);

        void Underline() => label.TextDecorations = button.IsMouseOver ? TextDecorations.Underline : null;

        button.MouseEnter += (_, _) => Underline();
        button.MouseLeave += (_, _) => Underline();
        button.Click += (_, _) => onClick();
        return button;
    }

    /// <summary>A full-width row in a list: a card that brightens under the pointer.</summary>
    internal static ControlTemplate ListButtonTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "row");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.BackgroundProperty, Palette.Raised);
        border.SetValue(Border.BorderBrushProperty, Palette.CardStroke);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetBinding(Border.PaddingProperty, Templated(nameof(Control.Padding)));

        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        border.AppendChild(presenter);

        var template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = border };

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.RaisedHover, "row"));
        template.Triggers.Add(hover);

        // Dimmed rather than hidden: the version already on disk still belongs in the list, it
        // just has nothing to restore.
        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.6, "row"));
        template.Triggers.Add(off);

        return template;
    }

    // ----------------------------- text input -----------------------------

    /// <summary>
    /// A Windows 11 search box: a text box with a placeholder and a magnifier on the right.
    /// </summary>
    /// <remarks>
    /// The placeholder is a separate TextBlock behind the box, hidden when there is anything to
    /// show, so it can never be submitted as a search.
    /// </remarks>
    internal static Grid SearchBox(TextBox box, string placeholder)
    {
        ArgumentNullException.ThrowIfNull(box);

        box.Background = Brushes.Transparent;
        box.Foreground = Palette.Text;
        box.CaretBrush = Palette.Text;
        box.SelectionBrush = Palette.Accent;
        box.BorderThickness = new Thickness(0);
        box.FontSize = Type.Body;
        box.VerticalAlignment = VerticalAlignment.Center;
        box.Padding = new Thickness(0);
        box.FocusVisualStyle = null;

        var hint = new TextBlock
        {
            Text = placeholder,
            Foreground = Palette.Muted,
            FontSize = Type.Body,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 0, 0),
        };

        void Sync() => hint.Visibility =
            box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        box.TextChanged += (_, _) => Sync();
        Sync();

        var inner = new Grid();
        inner.Children.Add(hint);
        inner.Children.Add(box);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(inner, 0);
        row.Children.Add(inner);

        var magnifier = Glyph(Search, 14, Palette.Muted);
        magnifier.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(magnifier, 1);
        row.Children.Add(magnifier);

        var shell = new Border
        {
            Background = Palette.Field,
            BorderBrush = InputStroke,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            // One extra pixel at rest, which the 2px focused bottom line takes back, so the text does
            // not jump on focus. (Padding cannot go negative: WPF throws.)
            Padding = new Thickness(11, 0, 11, 1),
            MinHeight = 32,
            Child = row,
        };

        // Focus follows the whole field, not just the text inside it.
        shell.MouseLeftButtonDown += (_, _) => box.Focus();
        shell.MouseEnter += (_, _) =>
        {
            if (!box.IsKeyboardFocused)
            {
                shell.Background = Palette.FieldHover;
            }
        };
        shell.MouseLeave += (_, _) =>
        {
            if (!box.IsKeyboardFocused)
            {
                shell.Background = Palette.Field;
            }
        };
        box.GotKeyboardFocus += (_, _) =>
        {
            shell.BorderBrush = InputFocusStroke;
            shell.BorderThickness = new Thickness(1, 1, 1, 2);
            shell.Padding = new Thickness(11, 0, 11, 0);
            shell.Background = Palette.FieldFocused;
        };
        box.LostKeyboardFocus += (_, _) =>
        {
            shell.BorderBrush = InputStroke;
            shell.BorderThickness = new Thickness(1);
            shell.Padding = new Thickness(11, 0, 11, 1);
            shell.Background = Palette.Field;
        };

        var host = new Grid();
        host.Children.Add(shell);
        return host;
    }

    /// <summary>
    /// Give a text box Windows 11's chrome: a quiet fill, a hairline with a strong bottom line,
    /// and a 2px accent bottom line and darker fill while typing.
    /// </summary>
    /// <param name="box">The box to dress.</param>
    /// <param name="border">The resting stroke; defaults to <see cref="InputStroke"/>. Set
    /// <c>BorderBrush</c> to <see cref="Palette.Danger"/> for an error, and back to
    /// <see cref="InputStroke"/> to clear it.</param>
    /// <param name="fill">The resting fill; defaults to <see cref="Palette.Field"/>.</param>
    internal static TextBox Input(TextBox box, Brush? border = null, Brush? fill = null)
    {
        ArgumentNullException.ThrowIfNull(box);

        box.Background = fill ?? Palette.Field;
        box.Foreground = Palette.Text;
        box.CaretBrush = Palette.Text;
        box.SelectionBrush = Palette.Accent;
        box.BorderBrush = border ?? InputStroke;
        box.BorderThickness = new Thickness(1);
        box.Padding = new Thickness(10, 5, 10, 6);
        box.MinHeight = 32;
        box.FontSize = Type.Body;
        box.VerticalContentAlignment = VerticalAlignment.Center;
        box.Template = InputTemplate();
        box.FocusVisualStyle = null;
        return box;
    }

    private static ControlTemplate InputTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "shell");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetBinding(Border.BackgroundProperty, Templated(nameof(Control.Background)));
        border.SetBinding(Border.BorderBrushProperty, Templated(nameof(Control.BorderBrush)));
        border.SetBinding(Border.BorderThicknessProperty, Templated(nameof(Control.BorderThickness)));

        // No padding on the shell: TextBoxBase applies its Padding to the content host already,
        // and binding it here too doubled it.

        // PART_ContentHost is the name the TextBox looks for; without it the box renders but
        // never shows a caret or accepts text.
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(Control.BorderThicknessProperty, new Thickness(0));
        host.SetValue(Control.BackgroundProperty, Brushes.Transparent);
        host.SetBinding(FrameworkElement.VerticalAlignmentProperty,
            Templated(nameof(Control.VerticalContentAlignment)));
        border.AppendChild(host);

        var template = new ControlTemplate(typeof(TextBox)) { VisualTree = border };

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.FieldHover, "shell"));
        template.Triggers.Add(hover);

        var focused = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
        focused.Setters.Add(new Setter(Border.BorderBrushProperty, InputFocusStroke, "shell"));
        focused.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1, 1, 1, 2), "shell"));
        focused.Setters.Add(new Setter(Border.BackgroundProperty, Palette.FieldFocused, "shell"));
        template.Triggers.Add(focused);

        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "shell"));
        template.Triggers.Add(off);

        return template;
    }

    // ----------------------------- checkbox -----------------------------

    /// <summary>
    /// A Windows 11 checkbox. <paramref name="ink"/> is ignored: a checked box is always the
    /// accent, as in WinUI. Driven by Checked and Unchecked for UI Automation, as
    /// <see cref="Switch"/> is.
    /// </summary>
    internal static CheckBox Check(string text, bool on, Action<bool> changed, Brush ink)
    {
        _ = ink;

        var box = new CheckBox
        {
            IsChecked = on,
            Content = text,
            Foreground = Palette.Text,
            FontSize = Type.Body,
            Cursor = Cursors.Hand,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 18, 0),
            Template = CheckTemplate(),
            FocusVisualStyle = FocusRing(),
        };

        box.Checked += (_, _) => changed(true);
        box.Unchecked += (_, _) => changed(false);
        return box;
    }

    private static ControlTemplate CheckTemplate()
    {
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        row.SetValue(Panel.BackgroundProperty, Brushes.Transparent);

        var box = new FrameworkElementFactory(typeof(Border), "box");
        box.SetValue(FrameworkElement.WidthProperty, 20.0);
        box.SetValue(FrameworkElement.HeightProperty, 20.0);
        box.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        box.SetValue(Border.BackgroundProperty, Palette.Field);
        box.SetValue(Border.BorderBrushProperty, Palette.StrongStroke);
        box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

        var tick = new FrameworkElementFactory(typeof(TextBlock), "tick");
        tick.SetValue(TextBlock.TextProperty, Tick);
        tick.SetValue(TextBlock.FontFamilyProperty, IconFont);
        tick.SetValue(TextBlock.FontSizeProperty, 12.0);
        tick.SetValue(TextBlock.ForegroundProperty, Palette.OnAccent);
        tick.SetValue(UIElement.OpacityProperty, 0.0);
        tick.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        tick.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        box.AppendChild(tick);
        row.AppendChild(box);

        var label = new FrameworkElementFactory(typeof(ContentPresenter));
        label.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
        label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        row.AppendChild(label);

        var template = new ControlTemplate(typeof(CheckBox)) { VisualTree = row };

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.FieldHover, "box"));
        template.Triggers.Add(hover);

        var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Border.BackgroundProperty, Palette.Accent, "box"));
        on.Setters.Add(new Setter(Border.BorderBrushProperty, Palette.Accent, "box"));
        on.Setters.Add(new Setter(UIElement.OpacityProperty, 1.0, "tick"));
        template.Triggers.Add(on);

        return template;
    }

    // ----------------------------- surfaces -----------------------------

    /// <summary>A card: the surface every row and panel sits on.</summary>
    internal static Border Card(UIElement child, double radius = 8) => new()
    {
        Background = Palette.Raised,
        BorderBrush = Palette.CardStroke,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(radius),
        Child = child,
    };

    /// <summary>A hairline, for separating parts of a card.</summary>
    internal static Border Divider() => new()
    {
        Height = 1,
        Background = Palette.Edge,
        Margin = new Thickness(0, 10, 0, 10),
    };

    /// <summary>
    /// A thin scrollbar with no arrow buttons, the shape Windows 11 uses at rest.
    /// </summary>
    /// <remarks>
    /// Parsed from markup because a scrollbar needs a <c>Track</c>, and a Track takes its Thumb
    /// through a plain CLR property that <see cref="FrameworkElementFactory"/> cannot set. The
    /// markup is a constant, so it either parses on first use or never.
    /// </remarks>
    internal static Style SlimScrollBar()
    {
        var idle = Palette.StrongStroke.Color.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var hot = Palette.Muted.Color.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var markup =
            "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>" +
            "<Setter Property='Width' Value='12'/>" +
            "<Setter Property='Background' Value='Transparent'/>" +
            "<Setter Property='Template'><Setter.Value>" +
            "<ControlTemplate TargetType='ScrollBar'><Border Background='Transparent'>" +
            "<Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb>" +
            "<Thumb.Template><ControlTemplate TargetType='Thumb'>" +
            $"<Border x:Name='bar' Background='{idle}' CornerRadius='1.5' Margin='5,2,5,2'/>" +
            "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'>" +
            $"<Setter TargetName='bar' Property='Background' Value='{hot}'/>" +
            "<Setter TargetName='bar' Property='Margin' Value='3,2,3,2'/><Setter TargetName='bar' Property='CornerRadius' Value='3'/>" +
            "</Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template>" +
            "</Thumb></Track.Thumb></Track></Border></ControlTemplate>" +
            "</Setter.Value></Setter></Style>";

        return (Style)System.Windows.Markup.XamlReader.Parse(markup);
    }

    /// <summary>
    /// An expander whose header is a glyph and a word with a subtle hover, not WPF's circled arrow.
    /// </summary>
    internal static ControlTemplate ExpanderTemplate(string glyph)
    {
        var stack = new FrameworkElementFactory(typeof(StackPanel));

        // Built here, inside the Expander's own template, so TemplatedParent is the Expander. Built
        // inside the ToggleButton's template it resolves to the button, which has no Header.
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

        var icon = new FrameworkElementFactory(typeof(TextBlock));
        icon.SetValue(TextBlock.TextProperty, glyph);
        icon.SetValue(TextBlock.FontFamilyProperty, IconFont);
        icon.SetValue(TextBlock.FontSizeProperty, 12.0);
        icon.SetValue(TextBlock.ForegroundProperty, Palette.Muted);
        icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        row.AppendChild(icon);

        var caption = new FrameworkElementFactory(typeof(TextBlock));
        caption.SetBinding(TextBlock.TextProperty,
            new System.Windows.Data.Binding(nameof(Expander.Header))
            {
                RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
            });
        caption.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 0, 0));
        caption.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        caption.SetValue(TextBlock.ForegroundProperty, Palette.Text);
        caption.SetValue(TextBlock.FontSizeProperty, Type.Body);
        row.AppendChild(caption);

        var header = new FrameworkElementFactory(typeof(ToggleButton), "toggle");
        header.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        header.SetValue(FrameworkElement.CursorProperty, Cursors.Hand);
        header.SetValue(FrameworkElement.FocusVisualStyleProperty, FocusRing());
        header.SetBinding(ToggleButton.IsCheckedProperty,
            new System.Windows.Data.Binding(nameof(Expander.IsExpanded))
            {
                RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
                Mode = System.Windows.Data.BindingMode.TwoWay,
            });

        header.AppendChild(row);
        header.SetValue(Control.TemplateProperty, HeaderChromeTemplate());
        stack.AppendChild(header);

        var content = new FrameworkElementFactory(typeof(ContentPresenter), "content");
        content.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
        content.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 8, 2, 0));
        stack.AppendChild(content);

        var template = new ControlTemplate(typeof(Expander)) { VisualTree = stack };
        var open = new Trigger { Property = Expander.IsExpandedProperty, Value = true };
        open.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "content"));
        template.Triggers.Add(open);

        return template;
    }

    /// <summary>Chrome for a header that highlights subtly on hover.</summary>
    private static ControlTemplate HeaderChromeTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "hb");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.PaddingProperty, new Thickness(10, 6, 12, 6));
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

        var template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = border };

        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, Palette.SubtleHover, "hb"));
        template.Triggers.Add(over);

        return template;
    }

    // ----------------------------- keys and status -----------------------------

    /// <summary>
    /// A key combination drawn as separate key chips — Ctrl, Shift, M — the way Windows shows a
    /// shortcut.
    /// </summary>
    /// <param name="chord">A rendered chord, "Ctrl + Shift + M".</param>
    /// <param name="ink">The text colour; defaults to <see cref="Palette.Text"/>.</param>
    /// <param name="fontSize">The key text size; Caption by default, larger where the chord is the subject.</param>
    internal static StackPanel KeyChips(string chord, Brush? ink = null, double fontSize = Type.Caption)
    {
        ArgumentNullException.ThrowIfNull(chord);

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var keys = chord.Split(" + ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (keys.Length == 0)
        {
            keys = [chord];
        }

        for (var i = 0; i < keys.Length; i++)
        {
            var chip = KeyChip(keys[i], ink, fontSize);
            chip.Margin = new Thickness(i == 0 ? 0 : fontSize / 3, 0, 0, 0);
            row.Children.Add(chip);
        }

        System.Windows.Automation.AutomationProperties.SetName(row, chord);
        return row;
    }

    /// <summary>One key, as a chip.</summary>
    internal static Border KeyChip(string key, Brush? ink = null, double fontSize = Type.Caption) => new()
    {
        Background = Palette.Selection,
        BorderBrush = ElevationStroke(),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(fontSize > Type.Body ? 6 : 4),
        Padding = new Thickness(fontSize * 0.6, fontSize * 0.17, fontSize * 0.6, fontSize * 0.25),
        MinWidth = fontSize * 2.2,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = key,
            FontSize = fontSize,
            Foreground = ink ?? Palette.Text,
            HorizontalAlignment = HorizontalAlignment.Center,
        },
    };

    /// <summary>
    /// A line of status: a small glyph and plain words, coloured only when it is news.
    /// </summary>
    internal static StackPanel Status(string glyph, string text, Brush glyphInk, Brush? textInk = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Glyph(glyph, 12, glyphInk);
        icon.Margin = new Thickness(0, 1, 6, 0);
        row.Children.Add(icon);
        row.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = Type.Caption,
            Foreground = textInk ?? Palette.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        return row;
    }

    // ----------------------------- overlays -----------------------------

    /// <summary>A key drawn as a key, followed by what it does — for an overlay's footer.</summary>
    internal static StackPanel KeyHint(string key, string does)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 16, 0),
        };

        row.Children.Add(KeyChip(key));

        row.Children.Add(new TextBlock
        {
            Text = does,
            Foreground = Palette.Muted,
            FontSize = Type.Caption,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        });

        return row;
    }

    /// <summary>The strip of key hints along the bottom of an overlay.</summary>
    internal static StackPanel HintBar(params StackPanel[] hints)
    {
        ArgumentNullException.ThrowIfNull(hints);

        var bar = new StackPanel { Orientation = Orientation.Horizontal };

        foreach (var hint in hints)
        {
            bar.Children.Add(hint);
        }

        return bar;
    }

    /// <summary>The soft, wide shadow under a Windows 11 flyout.</summary>
    internal static DropShadowEffect FlyoutShadow(double depth = 8) => new()
    {
        BlurRadius = depth * 4,
        ShadowDepth = depth / 2,
        Direction = 270,
        Opacity = Palette.ShadowOpacity,
        Color = Colors.Black,
    };

    // ----------------------------- menus -----------------------------

    /// <summary>A menu flyout: the shape for the tray menu and the dashboard's More options.</summary>
    internal static Style MenuStyle()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Palette.Flyout);
        border.SetValue(Border.BorderBrushProperty, Palette.CardStroke);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetValue(FrameworkElement.MarginProperty, new Thickness(12, 4, 12, 16));
        border.SetValue(Border.PaddingProperty, new Thickness(4));
        border.SetValue(FrameworkElement.MinWidthProperty, 200.0);
        border.SetValue(UIElement.EffectProperty, FlyoutShadow());

        var items = new FrameworkElementFactory(typeof(StackPanel));
        items.SetValue(StackPanel.IsItemsHostProperty, true);
        items.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
        border.AppendChild(items);

        var template = new ControlTemplate(typeof(ContextMenu)) { VisualTree = border };

        var style = new Style(typeof(ContextMenu));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        // Transparent so the rounded corners and shadow are not drawn on a grey square.
        style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(UIElement.SnapsToDevicePixelsProperty, true));
        style.Setters.Add(new Setter(Control.FontFamilyProperty, UiFont));
        style.Setters.Add(new Setter(ContextMenu.HasDropShadowProperty, false));
        return style;
    }

    /// <summary>
    /// A menu item: icon column, label, and — when <c>IsCheckable</c> — a check in front of the
    /// icon for a setting that is on, as WinUI's ToggleMenuFlyoutItem draws it.
    /// </summary>
    /// <param name="interactive">False for a caption row that is not a command.</param>
    /// <param name="checkColumn">Reserve the check column, for a menu with a toggle in it.</param>
    internal static Style MenuItemStyle(bool interactive = true, bool checkColumn = false)
    {
        var border = new FrameworkElementFactory(typeof(Border), "bg");
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 1, 0, 1));
        border.SetValue(Border.PaddingProperty, new Thickness(11, 7, 16, 8));

        var grid = new FrameworkElementFactory(typeof(Grid));
        var checkCol = new FrameworkElementFactory(typeof(ColumnDefinition));
        checkCol.SetValue(ColumnDefinition.WidthProperty, new GridLength(checkColumn ? 28 : 0));
        var iconCol = new FrameworkElementFactory(typeof(ColumnDefinition));
        iconCol.SetValue(ColumnDefinition.WidthProperty, new GridLength(28));
        var textCol = new FrameworkElementFactory(typeof(ColumnDefinition));
        textCol.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
        grid.AppendChild(checkCol);
        grid.AppendChild(iconCol);
        grid.AppendChild(textCol);

        var check = new FrameworkElementFactory(typeof(TextBlock), "check");
        check.SetValue(TextBlock.TextProperty, Tick);
        check.SetValue(TextBlock.FontFamilyProperty, IconFont);
        check.SetValue(TextBlock.FontSizeProperty, 12.0);
        check.SetValue(TextBlock.ForegroundProperty, Palette.Text);
        check.SetValue(UIElement.VisibilityProperty, Visibility.Hidden);
        check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        check.SetValue(Grid.ColumnProperty, 0);
        grid.AppendChild(check);

        var icon = new FrameworkElementFactory(typeof(ContentPresenter));
        icon.SetValue(ContentPresenter.ContentSourceProperty, "Icon");
        icon.SetValue(Grid.ColumnProperty, 1);
        icon.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        grid.AppendChild(icon);

        var text = new FrameworkElementFactory(typeof(ContentPresenter));
        text.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        text.SetValue(Grid.ColumnProperty, 2);
        text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        grid.AppendChild(text);

        border.AppendChild(grid);

        var template = new ControlTemplate(typeof(MenuItem)) { VisualTree = border };

        if (interactive)
        {
            var hover = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.SubtleHover, "bg"));
            template.Triggers.Add(hover);

            var pressed = new Trigger { Property = MenuItem.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, Palette.SubtlePressed, "bg"));
            template.Triggers.Add(pressed);
        }

        var on = new Trigger { Property = MenuItem.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "check"));
        template.Triggers.Add(on);

        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, interactive ? 0.45 : 1.0, "bg"));
        template.Triggers.Add(off);

        var style = new Style(typeof(MenuItem));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        style.Setters.Add(new Setter(Control.ForegroundProperty, interactive ? Palette.Text : Palette.Muted));
        style.Setters.Add(new Setter(Control.FontSizeProperty, interactive ? Type.Body : Type.Caption));
        style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
        return style;
    }

    /// <summary>A menu separator: a hairline across the flyout.</summary>
    internal static Style MenuSeparatorStyle()
    {
        var line = new FrameworkElementFactory(typeof(Border));
        line.SetValue(Border.BackgroundProperty, Palette.Edge);
        line.SetValue(FrameworkElement.HeightProperty, 1.0);
        line.SetValue(FrameworkElement.MarginProperty, new Thickness(-4, 3, -4, 3));

        var style = new Style(typeof(Separator));
        style.Setters.Add(new Setter(
            Control.TemplateProperty,
            new ControlTemplate(typeof(Separator)) { VisualTree = line }));

        return style;
    }

    /// <summary>A menu item's icon.</summary>
    internal static TextBlock MenuGlyph(string glyph) => Glyph(glyph, 16, Palette.Text);

    // ----------------------------- dialogs -----------------------------

    /// <summary>
    /// A dialog window in the same clothes as the dashboard.
    /// </summary>
    /// <remarks>
    /// One factory because there are several, and hand-built windows drift apart: different
    /// paddings, different button chrome, a title bar of the wrong theme.
    /// </remarks>
    internal static Window Dialog(Window owner, string title, double width, double height, bool mica = true)
    {
        var window = new Window
        {
            Title = title,
            Width = width,
            Height = height,
            Owner = owner,
            Icon = TrayIcon.WindowIcon(),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };

        Chrome(window, mica);
        CloseOnEscape(window);
        return window;
    }

    /// <summary>
    /// Esc closes the window, unless something inside it used the key first, such as an open list.
    /// </summary>
    internal static void CloseOnEscape(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && System.Windows.Input.Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                window.Close();
            }
        };
    }

    /// <summary>
    /// A small question dialog laid out like WinUI's ContentDialog: title and message on the
    /// layer colour, and a footer band of equal-width buttons beneath.
    /// </summary>
    /// <param name="owner">The window it belongs to.</param>
    /// <param name="title">Window title and heading.</param>
    /// <param name="body">What it is asking about.</param>
    /// <param name="buttons">The footer buttons, left to right; the primary one last.</param>
    internal static Window QuestionDialog(Window owner, string title, UIElement body, params Button[] buttons)
    {
        ArgumentNullException.ThrowIfNull(buttons);

        var window = Dialog(owner, title, 460, 240, mica: false);
        window.SizeToContent = SizeToContent.Height;
        window.ResizeMode = ResizeMode.NoResize;
        window.Background = Palette.Flyout;

        var top = new StackPanel { Margin = new Thickness(24, 20, 24, 24) };
        top.Children.Add(Heading(title));
        top.Children.Add(body);

        var row = new Grid();

        for (var i = 0; i < buttons.Length; i++)
        {
            if (i > 0)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            }

            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var button = buttons[i];
            button.Margin = new Thickness(0);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(button, i * 2);
            row.Children.Add(button);
        }

        var footer = new Border
        {
            Background = Palette.Surface,
            BorderBrush = Palette.CardStroke,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24),
            Child = row,
        };

        var layout = new StackPanel();
        layout.Children.Add(top);
        layout.Children.Add(footer);
        window.Content = layout;
        return window;
    }

    /// <summary>The heading inside a dialog: Fluent's Subtitle.</summary>
    internal static TextBlock Heading(string text) => new()
    {
        Text = text,
        FontFamily = DisplayFont,
        FontSize = Type.Subtitle,
        FontWeight = FontWeights.SemiBold,
        Foreground = Palette.Text,
        TextWrapping = TextWrapping.Wrap,
    };

    /// <summary>A page title: Fluent's Title.</summary>
    internal static TextBlock Title(string text) => new()
    {
        Text = text,
        FontFamily = DisplayFont,
        FontSize = Type.Title,
        FontWeight = FontWeights.SemiBold,
        Foreground = Palette.Text,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    /// <summary>Body text a dialog is asking about: primary colour, allowed to wrap.</summary>
    internal static TextBlock Body(string text) => new()
    {
        Text = text,
        FontSize = Type.Body,
        Foreground = Palette.Text,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 12, 0, 0),
    };

    /// <summary>Explanatory text: secondary colour, allowed to wrap.</summary>
    internal static TextBlock Caption(string text) => new()
    {
        Text = text,
        FontSize = Type.Body,
        Foreground = Palette.Muted,
        TextWrapping = TextWrapping.Wrap,
    };

    /// <summary>A section label above a group of settings: Body Strong.</summary>
    internal static TextBlock Section(string text) => new()
    {
        Text = text,
        FontSize = Type.Body,
        FontWeight = FontWeights.SemiBold,
        Foreground = Palette.Text,
    };

    /// <summary>The row of buttons along the bottom of a dialog, right-aligned.</summary>
    internal static StackPanel Buttons(params UIElement[] buttons)
    {
        ArgumentNullException.ThrowIfNull(buttons);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0),
        };

        foreach (var button in buttons)
        {
            if (button is FrameworkElement element)
            {
                element.Margin = new Thickness(8, 0, 0, 0);
            }

            row.Children.Add(button);
        }

        return row;
    }

    private static System.Windows.Data.Binding Templated(string property) =>
        new(property) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent };

    /// <summary>
    /// Text with the characters a fuzzy query matched drawn in semibold accent.
    /// </summary>
    /// <remarks>
    /// Shared by the picker overlay and the builder's dropdowns so a match looks the same
    /// everywhere. Positions come from <c>FuzzyMatcher</c>; this only paints them.
    /// </remarks>
    internal static TextBlock Highlighted(
        string text, IReadOnlyList<int> positions, Brush foreground, double fontSize)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(positions);

        var block = new TextBlock
        {
            Foreground = foreground,
            FontSize = fontSize,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var marked = new HashSet<int>(positions);
        var run = new System.Text.StringBuilder();
        var runIsMatch = false;

        void Flush()
        {
            if (run.Length == 0)
            {
                return;
            }

            block.Inlines.Add(runIsMatch
                ? new System.Windows.Documents.Run(run.ToString())
                {
                    Foreground = Palette.AccentText,
                    FontWeight = FontWeights.SemiBold,
                }
                : new System.Windows.Documents.Run(run.ToString()));

            run.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var isMatch = marked.Contains(i);

            if (isMatch != runIsMatch)
            {
                Flush();
                runIsMatch = isMatch;
            }

            run.Append(text[i]);
        }

        Flush();
        return block;
    }

    /// <summary>
    /// A message strip, as WinUI's InfoBar: an error on the critical fill, information on the card.
    /// </summary>
    internal static Border Banner(bool error, out StackPanel lines)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var glyph = Glyph(error ? Error : Info, 16, error ? Palette.Danger : Palette.AccentText);
        glyph.VerticalAlignment = VerticalAlignment.Top;
        glyph.Margin = new Thickness(0, 1, 12, 0);
        Grid.SetColumn(glyph, 0);
        row.Children.Add(glyph);

        lines = new StackPanel();
        Grid.SetColumn(lines, 1);
        row.Children.Add(lines);

        return new Border
        {
            Background = error ? Palette.DangerFill : Palette.Raised,
            BorderBrush = Palette.CardStroke,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(14, 12, 14, 12),
            Child = row,
        };
    }

    /// <summary>One line of a banner.</summary>
    internal static TextBlock BannerLine(string text) => new()
    {
        Text = text,
        Foreground = Palette.Text,
        FontSize = Type.Body,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 2),
    };

    /// <summary>Steps in words, numbered, one per line, scrolling when there are many.</summary>
    internal static ScrollViewer StepList(IReadOnlyList<string> steps, double maxHeight = 260)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var lines = new StackPanel();

        for (var i = 0; i < steps.Count; i++)
        {
            var line = Body($"{i + 1}. {steps[i]}");
            line.Margin = new Thickness(0, 0, 0, 4);
            lines.Children.Add(line);
        }

        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = maxHeight,
            Margin = new Thickness(0, 12, 0, 12),
            Content = lines,
        };

        scroller.Resources.Add(typeof(ScrollBar), SlimScrollBar());
        return scroller;
    }

    /// <summary>
    /// A block of plan or transcript text, in a card, scrolling on its own.
    /// </summary>
    /// <remarks>
    /// Monospaced because it is always a rendered plan, JSON or a timestamped transcript, and all
    /// three depend on their columns lining up. This is the "Advanced" view, never a primary one.
    /// </remarks>
    internal static ScrollViewer CodePanel(string text, double minHeight = 0)
    {
        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,

            // Off, or the text is given endless width and never wraps.
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MinHeight = minHeight,
            Content = new TextBlock
            {
                Text = text,
                Foreground = Palette.Text,
                FontFamily = MonoFont,
                FontSize = Type.Caption,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(14, 12, 14, 12),
            },
        };

        scroller.Resources.Add(typeof(ScrollBar), SlimScrollBar());
        return scroller;
    }

    /// <summary><see cref="CodePanel"/> on a card, which is how every caller wants it.</summary>
    internal static Border CodeCard(string text, double minHeight = 0)
    {
        var card = Card(CodePanel(text, minHeight));
        card.ClipToBounds = true;
        return card;
    }
}
