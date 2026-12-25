using Good.Frame.Controls;
using Good.Merge.App.Controls;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Client;
using Good.Merge.Engine;
using Good.Merge.Rendering;
using Microsoft.Maui.Controls.Shapes;

namespace Good.Merge.App.Pages;

/// <summary>The living main menu: the player's own world, and one tap back into it.</summary>
public sealed class HomePage : AppPage
{
    private bool? _wide;
    private bool _problemShown;
    private WorldScene? _scene;

    protected override double ContentWidth => 1100;

    protected override View Build()
    {
        var wide = _wide == true;
        var shown = Host.Shown;
        var badge = new Border { StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 32 }, Padding = new Thickness(2, 0, 6, 0), Content = new PlayerBadge(), HorizontalOptions = LayoutOptions.Start }
            .Themed(BackgroundColorProperty, Theme.Surface).Themed(Border.StrokeProperty, Theme.Outline);
        var top = Ui.Line(null, badge, Ui.IconButton(Icons.Gear, S.Settings, () => Nav.PushAsync(new SettingsPage())));
        var name = new Label { Text = "Good Merge", FontSize = 38, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }.Themed(Label.TextColorProperty, Theme.Accent);
        SemanticProperties.SetHeadingLevel(name, SemanticHeadingLevel.Level1);
        var title = new HorizontalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.Center, Children = { name, new IconView(Icons.Flower, 26) { VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 6, 0, 0) } } };

        View world = new Grid();
        if (shown is var (zone, state))
        {
            _scene = new WorldScene(zone) { State = state, Images = Host.Images, Palette = Theme.Palette, ShowSites = false, AmbientMotion = Host.Settings.AmbientAnimations, ReduceMotion = Host.ReduceMotion };
            world = new WorldCanvas(_scene, interactive: false);
        }

        var preview = new Border { StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 26 }, Content = world, MinimumHeightRequest = 170 }
            .Themed(BackgroundColorProperty, Theme.World).Themed(Border.StrokeProperty, Theme.Outline);
        var links = Ui.Split(
            Ui.IconTextButton(Icons.Compass, S.ExploreZones, () => Nav.PushAsync(new ZonesPage()), soft: true),
            Ui.IconTextButton(Icons.Palette, S.Themes, () => Nav.PushAsync(new ThemesPage()), soft: true));
        var slogan = Ui.Text(S.Slogan, 13, secondary: true, align: TextAlignment.Center);
        var card = ZoneCard();

        var grid = new Grid { Padding = new Thickness(16, 12), RowSpacing = 12, ColumnSpacing = 24, MaximumWidthRequest = ContentWidth };
        if (wide)
        {
            grid.RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)];
            grid.ColumnDefinitions = [new(new GridLength(3, GridUnitType.Star)), new(new GridLength(2, GridUnitType.Star))];
            grid.Add(top);
            Grid.SetColumnSpan(top, 2);
            grid.Add(preview, 0, 1);
            var side = Ui.Column(14, title, card, links, slogan);
            side.VerticalOptions = LayoutOptions.Center;
            grid.Add(new ScrollView { Content = side, VerticalOptions = LayoutOptions.Center }, 1, 1);
            return grid;
        }

        grid.RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)];
        View[] rows = [top, title, preview, card, links, slogan];
        for (var i = 0; i < rows.Length; i++)
        {
            grid.Add(rows[i], 0, i);
        }

        var scroll = new ScrollView();
        var fill = new FillLayout(grid, () => scroll.Height);
        scroll.SizeChanged += (_, _) => (fill as IView).InvalidateMeasure();
        scroll.Content = fill;
        return scroll;
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        var wide = width > height && width >= 640;
        if (_wide != wide && width > 0)
        {
            var first = _wide is null;
            _wide = wide;
            if (!first || wide)
            {
                Rebuild();
            }
        }
    }

    protected override async void OnAppearing()
    {
        // The world, theme or settings may have changed on another page.
        Rebuild();
        base.OnAppearing();
        IncomingSaves.Arrived += OnSaveArrived;
        if (Host.Problem is { } problem && !_problemShown)
        {
            _problemShown = true;
            await ZoneLauncher.ExplainAsync(this, problem.ZoneId, problem.Error);
            Rebuild();
        }

        OnSaveArrived();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        IncomingSaves.Arrived -= OnSaveArrived;
    }

    private static void OnSaveArrived() => MainThread.BeginInvokeOnMainThread(async () =>
    {
        if (Nav.Top is HomePage && IncomingSaves.TryTake(out var file))
        {
            await Nav.PushAsync(new ImportPage(file.Name, file.Path));
        }
    });

    private Border ZoneCard()
    {
        var open = Host.Zone;
        var zone = Host.Shown?.Zone;
        if (zone is null)
        {
            return Ui.Card(Ui.Text(S.ZoneUnavailable, secondary: true));
        }

        var done = open?.Engine.CompletedMainProjects(open.State) ?? 0;
        var total = zone.Zone.CompletionProjectIds.Count;
        var next = open?.Engine.NextProject(open.State);
        var text = open is null ? S.NewWorld
            : next is not null ? string.Format(S.Culture, S.NextProjectLine, zone.Text(next.NameKey, Host.Locale))
            : S.WorldComplete;
        return Ui.Card(Ui.Column(
            10,
            Ui.Line(null, Ui.Column(2, Ui.Heading(zone.Text(zone.Zone.NameKey, Host.Locale), 18), Ui.Text(text, 14, secondary: true)), Ui.Chip(Host.ThemeName(zone.ZoneId))),
            Ui.Progress(done, total, string.Format(S.Culture, S.ProjectsProgress, done, total)),
            Ui.Primary(open is null ? S.StartPlaying : S.ContinuePlaying, () => ZoneLauncher.PlayAsync(this, zone.ZoneId))));
    }
}

/// <summary>Gives its child at least the height of the window, so that a star row fills it and small windows scroll.</summary>
public sealed class FillLayout : ContentView
{
    private readonly Func<double> _height;

    public FillLayout(View content, Func<double> height)
    {
        _height = height;
        Content = content;
    }

    protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
    {
        var needed = ((IView)Content!).Measure(widthConstraint, double.PositiveInfinity).Height;
        return base.MeasureOverride(widthConstraint, Math.Max(needed, Math.Max(0, _height())));
    }
}
