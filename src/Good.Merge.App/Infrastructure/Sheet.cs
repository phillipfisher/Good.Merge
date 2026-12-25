using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;

namespace Good.Merge.App.Infrastructure;

/// <summary>
/// A modal panel: title, scrolling body and a footer that always stays visible. The content is built by functions so that
/// it can be refreshed in place when the game changes.
/// </summary>
public sealed class Sheet(string title, Func<Sheet, View> body, Func<Sheet, View>? footer = null)
{
    private readonly TaskCompletionSource<string?> _result = new();
    private readonly ScrollView _scroll = new();
    private readonly ContentView _footer = new();
    private readonly Label _title = Ui.Heading(title, 20);

    /// <summary>Completes with the result, or null when the player closed the sheet.</summary>
    public Task<string?> Result => _result.Task;

    public bool CanDismiss { get; init; } = true;

    public string Title
    {
        get => _title.Text;
        set => _title.Text = value;
    }

    /// <summary>Called after every refresh request, for sheets whose title depends on the game.</summary>
    public Action<Sheet>? Refreshing { get; init; }

    internal AppPage? Page { get; set; }

    internal Label TitleView => _title;

    public void Close(string? result = null)
    {
        Page?.Remove(this);
        _result.TrySetResult(result);
    }

    public Task CloseAsync(string? result = null)
    {
        Close(result);
        return Task.CompletedTask;
    }

    public void Refresh()
    {
        Refreshing?.Invoke(this);
        _scroll.Content = body(this);
        _footer.Content = footer?.Invoke(this);
        _footer.IsVisible = footer is not null;
    }

    internal Border CreateView()
    {
        Refresh();
        var handle = new BoxView { WidthRequest = 36, HeightRequest = 4, CornerRadius = 2, HorizontalOptions = LayoutOptions.Center }.Themed(BoxView.ColorProperty, Theme.Bar);
        AutomationProperties.SetIsInAccessibleTree(handle, false);
        var header = Ui.Column(8, handle, Ui.Line(null, _title, CanDismiss ? Ui.IconButton(Icons.Close, S.Close, () => CloseAsync()) : null));
        header.Padding = new Thickness(0, 0, 0, 10);
        _footer.Padding = new Thickness(0, 12, 0, 0);
        return new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 22 },
            Padding = new Thickness(16, 10, 16, 14),
            Content = new SheetLayout { Children = { header, _scroll, _footer } },
        }.Themed(VisualElement.BackgroundColorProperty, Theme.Background).Themed(Border.StrokeProperty, Theme.Outline);
    }

    /// <summary>Header, body, footer. Only the body gives up height, and the whole is never taller than its content.</summary>
    private sealed class SheetLayout : Layout
    {
        protected override ILayoutManager CreateLayoutManager() => new Manager(this);

        private sealed class Manager(SheetLayout layout) : ILayoutManager
        {
            public Size Measure(double widthConstraint, double heightConstraint)
            {
                var header = layout[0].Measure(widthConstraint, double.PositiveInfinity).Height;
                var footer = layout[2].Measure(widthConstraint, double.PositiveInfinity).Height;
                var available = Math.Max(0, heightConstraint - header - footer);
                var needed = ((IView)((ScrollView)layout[1]).Content).Measure(widthConstraint, double.PositiveInfinity).Height;
                var body = Math.Min(needed, available);
                layout[1].Measure(widthConstraint, body);
                return new Size(widthConstraint, header + body + footer);
            }

            public Size ArrangeChildren(Rect bounds)
            {
                var header = layout[0].DesiredSize.Height;
                var footer = layout[2].DesiredSize.Height;
                layout[0].Arrange(new Rect(bounds.X, bounds.Y, bounds.Width, header));
                layout[1].Arrange(new Rect(bounds.X, bounds.Y + header, bounds.Width, Math.Max(0, bounds.Height - header - footer)));
                layout[2].Arrange(new Rect(bounds.X, bounds.Bottom - footer, bounds.Width, footer));
                return bounds.Size;
            }
        }
    }
}
