using Good.Merge.App.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace Good.Merge.App.Infrastructure;

public enum ChipStyle
{
    Soft,
    Gold,
    Plain,
}

/// <summary>The small set of controls that every screen is made of.</summary>
public static class Ui
{
    public static Label Text(string text, double size = 15, bool bold = false, bool secondary = false, TextAlignment align = TextAlignment.Start) =>
        new Label
        {
            Text = text,
            FontSize = size * Theme.TextScale,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            HorizontalTextAlignment = align,
            LineBreakMode = LineBreakMode.WordWrap,
        }.Themed(Label.TextColorProperty, secondary ? Theme.TextSecondary : Theme.Text);

    public static Label Heading(string text, double size = 17, TextAlignment align = TextAlignment.Start)
    {
        var label = Text(text, size, bold: true, align: align);
        SemanticProperties.SetHeadingLevel(label, size >= 20 ? SemanticHeadingLevel.Level1 : SemanticHeadingLevel.Level2);
        return label;
    }

    public static VerticalStackLayout Column(double spacing, params ReadOnlySpan<View?> views)
    {
        var stack = new VerticalStackLayout { Spacing = spacing };
        foreach (var view in views)
        {
            if (view is not null)
            {
                stack.Add(view);
            }
        }

        return stack;
    }

    /// <summary>Views side by side with equal widths.</summary>
    public static Grid Split(params ReadOnlySpan<View?> views)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        foreach (var view in views)
        {
            if (view is not null)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                grid.Add(view, grid.ColumnDefinitions.Count - 1);
            }
        }

        return grid;
    }

    /// <summary>An optional leading view, a filling view and an optional trailing view.</summary>
    public static Grid Line(View? leading, View center, View? trailing = null, double spacing = 12)
    {
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = leading is null && trailing is null ? 0 : spacing };
        if (leading is not null)
        {
            leading.VerticalOptions = LayoutOptions.Center;
            grid.Add(leading, 0);
        }
        else
        {
            grid.ColumnDefinitions = [new(0), new(GridLength.Star), new(GridLength.Auto)];
            center.Margin = new Thickness(trailing is null ? 0 : -spacing, 0, 0, 0);
        }

        center.VerticalOptions = LayoutOptions.Center;
        grid.Add(center, 1);
        if (trailing is not null)
        {
            trailing.VerticalOptions = LayoutOptions.Center;
            grid.Add(trailing, 2);
        }

        return grid;
    }

    public static Border Card(View content, double padding = 14, double radius = 16) => new Border
    {
        StrokeShape = new RoundRectangle { CornerRadius = radius },
        StrokeThickness = 1,
        Padding = padding,
        Content = content,
    }.Themed(VisualElement.BackgroundColorProperty, Theme.Surface).Themed(Border.StrokeProperty, Theme.Outline);

    /// <summary>Rows in one card, separated by lines.</summary>
    public static Border Rows(params ReadOnlySpan<View?> rows)
    {
        var stack = new VerticalStackLayout();
        foreach (var row in rows)
        {
            if (row is null)
            {
                continue;
            }

            if (stack.Count > 0)
            {
                stack.Add(new BoxView { HeightRequest = 1 }.Themed(BoxView.ColorProperty, Theme.Outline));
            }

            stack.Add(row);
        }

        return Card(stack, 0);
    }

    public static Border Chip(string text, ChipStyle style = ChipStyle.Soft)
    {
        var label = Text(text, 12.5, bold: true);
        label.Themed(Label.TextColorProperty, style == ChipStyle.Gold ? Theme.OnGold : Theme.Text);
        return new Border
        {
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            StrokeThickness = 1,
            Padding = new Thickness(10, 4),
            Content = label,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center,
        }.Themed(VisualElement.BackgroundColorProperty, style switch { ChipStyle.Gold => Theme.Gold, ChipStyle.Plain => Theme.Track, _ => Theme.Soft })
            .Themed(Border.StrokeProperty, style == ChipStyle.Gold ? Theme.GoldEdge : Theme.Outline);
    }

    public static Border Note(string text, bool gold = false)
    {
        var label = Text(text, 14).Themed(Label.TextColorProperty, gold ? Theme.OnGold : Theme.Text);
        return new Border { StrokeShape = new RoundRectangle { CornerRadius = 12 }, StrokeThickness = 1, Padding = new Thickness(12, 10), Content = label }
            .Themed(VisualElement.BackgroundColorProperty, gold ? Theme.Gold : Theme.Soft).Themed(Border.StrokeProperty, gold ? Theme.GoldEdge : Theme.Outline);
    }

    public static Button Primary(string text, Func<Task> action, bool enabled = true) => MakeButton(text, action, Theme.Primary, Theme.OnPrimary, null, enabled);

    public static Button Outline(string text, Func<Task> action, bool enabled = true) => MakeButton(text, action, Theme.Surface, Theme.Text, Theme.Outline, enabled);

    public static Button Soft(string text, Func<Task> action, bool enabled = true) => MakeButton(text, action, Theme.Soft, Theme.Text, Theme.Outline, enabled);

    public static Button Danger(string text, Func<Task> action) => MakeButton(text, action, Theme.Danger, Theme.OnDanger, null, true);

    /// <summary>Makes any composed view behave as one button for touch, keyboard and screen readers.</summary>
    public static Grid Tappable(View content, string description, Func<Task> action, double radius = 16)
    {
        content.InputTransparent = true;
        AutomationProperties.SetExcludedWithChildren(content, true);
        var button = new Button { BackgroundColor = Colors.Transparent, CornerRadius = (int)radius, BorderWidth = 0, MinimumHeightRequest = Theme.MinTouch };
        SemanticProperties.SetDescription(button, description);
        OnClick(button, action);
        return new Grid { Children = { content, button } };
    }

    public static Grid IconButton(string icon, string description, Func<Task> action, double size = 48)
    {
        var view = new IconView(icon, 22) { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }.Themed(IconView.ColorProperty, Theme.Text);
        var box = Card(view, 0, 14);
        box.WidthRequest = size;
        box.HeightRequest = size;
        var grid = Tappable(box, description, action, 14);
        grid.WidthRequest = size;
        grid.HeightRequest = size;
        grid.VerticalOptions = LayoutOptions.Center;
        ToolTipProperties.SetText(grid, description);
        return grid;
    }

    /// <summary>A button with an icon next to its text, or a gold dot after it.</summary>
    public static Grid IconTextButton(string? icon, string text, Func<Task> action, bool primary = false, bool dot = false, string? description = null, bool soft = false)
    {
        var color = primary ? Theme.OnPrimary : Theme.Text;
        var row = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        if (icon is not null)
        {
            row.Add(new IconView(icon, 20) { VerticalOptions = LayoutOptions.Center }.Themed(IconView.ColorProperty, color));
        }

        var label = Text(text, 14.5, bold: true).Themed(Label.TextColorProperty, color);
        label.VerticalOptions = LayoutOptions.Center;
        label.MaxLines = 1;
        row.Add(label);
        if (dot)
        {
            row.Add(new Ellipse { WidthRequest = 9, HeightRequest = 9, StrokeThickness = 1, VerticalOptions = LayoutOptions.Center }.Themed(Shape.FillProperty, Theme.GoldEdge).Themed(Shape.StrokeProperty, Theme.OnGold));
        }

        var box = Card(row, 0, 13);
        box.MinimumHeightRequest = Theme.MinTouch;
        if (primary || soft)
        {
            box.Themed(VisualElement.BackgroundColorProperty, primary ? Theme.Primary : Theme.Soft);
        }

        return Tappable(box, description ?? text, action, 13);
    }

    public static Border Segments(IReadOnlyList<string> labels, int selected, Action<int> choose)
    {
        var grid = new Grid { ColumnSpacing = 2 };
        for (var i = 0; i < labels.Count; i++)
        {
            var index = i;
            var on = i == selected;
            // Five filters still fit one line on a phone.
            var label = Text(labels[i], labels.Count > 4 ? 12 : 13.5, bold: true, align: TextAlignment.Center).Themed(Label.TextColorProperty, on ? Theme.Accent : Theme.Text);
            label.VerticalOptions = LayoutOptions.Center;
            var box = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 11 }, Padding = new Thickness(labels.Count > 4 ? 2 : 4, 6), MinimumHeightRequest = 42, Content = label, BackgroundColor = Colors.Transparent };
            if (on)
            {
                box.Themed(VisualElement.BackgroundColorProperty, Theme.Surface);
            }

            var button = Tappable(box, on ? string.Format(S.Culture, S.A11ySelected, labels[i]) : labels[i], () =>
            {
                choose(index);
                return Task.CompletedTask;
            }, 11);
            // Longer words get more room, so that nothing is cut off on narrow phones.
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(4 + labels[i].Split(' ').Max(w => w.Length), GridUnitType.Star)));
            grid.Add(button, i);
        }

        return new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 14 }, Padding = 3, Content = grid }.Themed(VisualElement.BackgroundColorProperty, Theme.Track);
    }

    public static Grid Progress(int done, int total, string? text = null)
    {
        var fraction = total == 0 ? 0 : Math.Clamp(done / (double)total, 0, 1);
        var fill = new BoxView { CornerRadius = 4 }.Themed(BoxView.ColorProperty, Theme.Bar);
        var rest = new BoxView { CornerRadius = 4 }.Themed(BoxView.ColorProperty, Theme.Track);
        var bar = new Grid { ColumnDefinitions = [new(new GridLength(fraction, GridUnitType.Star)), new(new GridLength(1 - fraction, GridUnitType.Star))], HeightRequest = 8, VerticalOptions = LayoutOptions.Center };
        bar.Add(rest);
        Grid.SetColumnSpan(rest, 2);
        if (fraction > 0)
        {
            bar.Add(fill);
        }

        AutomationProperties.SetExcludedWithChildren(bar, true);
        return text is null ? bar : Line(null, bar, Text(text, 13, secondary: true));
    }

    /// <summary>One settings row. With an action it is a button and shows an arrow unless something else trails.</summary>
    public static View Row(string? icon, string title, string? subtitle, Func<Task>? action = null, View? trailing = null)
    {
        var texts = Column(2, Text(title, 16, bold: true), string.IsNullOrEmpty(subtitle) ? null : Text(subtitle, 13.5, secondary: true));
        if (action is not null)
        {
            var chevron = new IconView(Icons.Chevron, 18) { VerticalOptions = LayoutOptions.Center }.Themed(IconView.ColorProperty, Theme.TextSecondary);
            trailing = trailing is null ? chevron : new HorizontalStackLayout { Spacing = 6, Children = { trailing, chevron } };
        }

        var line = Line(icon is null ? null : new IconView(icon, 24), texts, trailing);
        line.Padding = new Thickness(14, 12);
        line.MinimumHeightRequest = 56;
        return action is null ? line : Tappable(line, string.IsNullOrEmpty(subtitle) ? title : $"{title}. {subtitle}", action, 12);
    }

    public static View SwitchRow(string? icon, string title, string? subtitle, bool value, Action<bool> changed)
    {
        var toggle = new Switch { IsToggled = value, VerticalOptions = LayoutOptions.Center, ThumbColor = Colors.White }.Themed(Switch.OnColorProperty, Theme.SwitchOn).Themed(Switch.OffColorProperty, Theme.TrackOff);
        SemanticProperties.SetDescription(toggle, title);
        SemanticProperties.SetHint(toggle, subtitle ?? string.Empty);
        toggle.Toggled += (_, e) => changed(e.Value);
        var row = Row(icon, title, subtitle, null, toggle);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => toggle.IsToggled = !toggle.IsToggled;
        row.GestureRecognizers.Add(tap);
        return row;
    }

    public static View RadioRow(string title, string? subtitle, bool selected, Func<Task> choose)
    {
        var mark = new Grid { WidthRequest = 24, HeightRequest = 24 };
        mark.Add(new Ellipse { StrokeThickness = 2, Fill = Brush.Transparent }.Themed(Shape.StrokeProperty, selected ? Theme.Accent : Theme.TextSecondary));
        if (selected)
        {
            mark.Add(new Ellipse { WidthRequest = 12, HeightRequest = 12, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }.Themed(Shape.FillProperty, Theme.Accent));
        }

        var line = Line(null, Column(2, Text(title, 16, bold: true), string.IsNullOrEmpty(subtitle) ? null : Text(subtitle, 13.5, secondary: true)), mark);
        line.Padding = new Thickness(14, 12);
        line.MinimumHeightRequest = 56;
        return Tappable(line, selected ? string.Format(S.Culture, S.A11ySelected, title) : title, choose, 12);
    }

    public static View Empty(string icon, string title, string message, View? action = null)
    {
        var stack = Column(12, new IconView(icon, 48) { HorizontalOptions = LayoutOptions.Center }, Heading(title, 20, TextAlignment.Center), Text(message, secondary: true, align: TextAlignment.Center), action);
        stack.Padding = new Thickness(24, 40);
        if (action is not null)
        {
            action.HorizontalOptions = LayoutOptions.Center;
        }

        return stack;
    }

    /// <summary>A grid of cards with as many columns as fit.</summary>
    public static Grid Tiles(IReadOnlyList<View> tiles, int columns, double spacing = 8)
    {
        var grid = new Grid { ColumnSpacing = spacing, RowSpacing = spacing };
        for (var c = 0; c < columns; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        for (var i = 0; i < tiles.Count; i++)
        {
            if (i % columns == 0)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            }

            grid.Add(tiles[i], i % columns, i / columns);
        }

        return grid;
    }

    /// <summary>Runs an action once per tap; more taps while it runs are ignored.</summary>
    public static void OnClick(Button button, Func<Task> action)
    {
        var busy = false;
        button.Clicked += async (_, _) =>
        {
            if (busy)
            {
                return;
            }

            busy = true;
            try
            {
                await action();
            }
            finally
            {
                busy = false;
            }
        };
    }

    private static Button MakeButton(string text, Func<Task> action, (Color, Color) back, (Color, Color) ink, (Color, Color)? edge, bool enabled)
    {
        var button = new Button
        {
            Text = text,
            FontSize = 14.5 * Theme.TextScale,
            FontAttributes = FontAttributes.Bold,
            CornerRadius = 13,
            MinimumHeightRequest = Theme.MinTouch,
            Padding = new Thickness(12, 8),
            BorderWidth = edge is null ? 0 : 1,
            LineBreakMode = LineBreakMode.WordWrap,
            IsEnabled = enabled,
        };
        button.Themed(VisualElement.BackgroundColorProperty, enabled ? back : Theme.Track).Themed(Button.TextColorProperty, enabled ? ink : Theme.TextSecondary);
        if (edge is { } line)
        {
            button.Themed(Button.BorderColorProperty, line);
        }

        OnClick(button, action);
        return button;
    }
}
