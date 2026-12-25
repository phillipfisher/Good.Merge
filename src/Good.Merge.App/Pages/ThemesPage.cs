using Good.Merge.App.Controls;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Content;
using Good.Merge.Engine;
using Good.Merge.Rendering;
using Microsoft.Maui.Controls.Shapes;

namespace Good.Merge.App.Pages;

/// <summary>Zone themes and interface themes. Downloading never applies a theme.</summary>
public sealed class ThemesPage(string? zoneId = null) : LibraryPage
{
    private int _tab;

    protected override double ContentWidth => 1100;

    protected override View Build()
    {
        var tabs = Ui.Segments([S.ZoneThemes, S.GlobalThemes], _tab, i =>
        {
            _tab = i;
            Rebuild();
        });
        var column = Ui.Column(14, tabs, StaleNote());
        if (_tab == 1)
        {
            column.Add(Ui.Card(Ui.Line(null, Ui.Column(2, Ui.Heading(S.Original), Ui.Text(S.OriginalInterface, 14, secondary: true)), Ui.Chip(S.Active))));
            column.Add(Ui.Empty(Icons.Palette, S.NoGlobalThemesTitle, S.NoGlobalThemesText));
            return Scrolling(Header(S.Themes), column);
        }

        // Installed zones, the current one first.
        var current = zoneId ?? Host.Shown?.Zone.ZoneId;
        foreach (var zone in Host.Content.Installed.Zones.OrderBy(z => z.Id == current ? 0 : 1))
        {
            var active = Host.Settings.ThemeOf(zone.Id) is { } id && Host.Content.FindTheme(id) is not null ? id : null;
            var cards = new List<View> { Card(zone.Id, zone.ContentVersion, S.Original, string.Format(S.Culture, S.IncludedWith, zone.Name), active is null, null, zone.Id, null) };
            var entries = Host.Downloads.Catalog.Themes.Where(t => t.TargetZoneId == zone.Id).ToList();
            cards.AddRange(entries.Select(t => Card(t.PackId, t.ContentVersion, t.Name, t.Description ?? S.SameGameplay, active == t.PackId, t, zone.Id, Host.Content.FindTheme(t.PackId))));
            cards.AddRange(Host.Content.Installed.Themes.Where(t => t.TargetZoneId == zone.Id && entries.TrueForAll(e => e.PackId != t.Id))
                .Select(t => Card(t.Id, t.ContentVersion, t.Name, S.SameGameplay, active == t.Id, null, zone.Id, t)));
            column.Add(Ui.Line(null, Ui.Heading(zone.Name, 18), Ui.Chip(S.Zone)));
            column.Add(Ui.Tiles(cards, Width >= 760 ? 2 : 1, 12));
        }

        return Scrolling(Header(S.Themes), column);
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        var before = Width >= 760;
        base.OnSizeAllocated(width, height);
        if (IsVisiblePage && before != Width >= 760)
        {
            Rebuild();
        }
    }

    private Border Card(string id, string version, string name, string text, bool active, CatalogTheme? entry, string zone, InstalledPackage? installed)
    {
        var original = id == zone;
        var chip = active ? S.Active : original || installed is not null ? S.Installed : Size(entry!.SizeBytes);
        var column = Ui.Column(10, Ui.Line(null, Ui.Heading(name), Ui.Chip(chip, active ? ChipStyle.Soft : ChipStyle.Plain)), Ui.Text(text, 14, secondary: true));
        if (original || installed is not null)
        {
            if (!active)
            {
                column.Add(Ui.Primary(S.Preview, () => Nav.PushAsync(new ThemePreviewPage(zone, original ? null : id, name))));
            }

            if (entry is not null && Host.Downloads.HasUpdate(entry))
            {
                column.Add(DownloadControls(entry, update: true));
            }
        }
        else
        {
            column.Add(DownloadControls(entry!, update: false));
        }

        column.Padding = 14;
        return Ui.Card(Ui.Column(0, new PictureView(id, version, 160), column), 0);
    }
}

/// <summary>The player's own world in another theme. Nothing changes until Apply.</summary>
public sealed class ThemePreviewPage(string zoneId, string? packId, string name) : AppPage
{
    private AssetImages? _images;
    private WorldScene? _scene;
    private WorldCanvas? _canvas;

    protected override double ContentWidth => 1000;

    protected override View Build()
    {
        View world = new ActivityIndicator { IsRunning = true, WidthRequest = 44, HeightRequest = 44 }.Themed(ActivityIndicator.ColorProperty, Theme.Accent);
        if (_scene is not null)
        {
            _scene.Palette = Theme.Palette;
            _canvas = new WorldCanvas(_scene);
            var reset = Ui.IconButton(Icons.Home, S.ResetCamera, () =>
            {
                _scene.Camera.Reset();
                _canvas.InvalidateSurface();
                return Task.CompletedTask;
            });
            reset.HorizontalOptions = LayoutOptions.End;
            reset.VerticalOptions = LayoutOptions.Start;
            reset.Margin = 10;
            world = new Grid { Children = { _canvas, reset } };
        }

        var frame = new Border { StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 22 }, Content = world }.Themed(BackgroundColorProperty, Theme.World).Themed(Border.StrokeProperty, Theme.Outline);
        SemanticProperties.SetDescription(frame, string.Format(S.Culture, S.A11yThemePreview, name));
        var grid = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)], RowSpacing = 10, Padding = new Thickness(16, 12), MaximumWidthRequest = ContentWidth };
        grid.Add(Header(name));
        grid.Add(Ui.Note(S.PreviewOnly), 0, 1);
        grid.Add(frame, 0, 2);
        grid.Add(Ui.Card(Ui.Line(null, Ui.Column(2, Ui.Heading(name), Ui.Text(S.SameProgress, 14, secondary: true)), Ui.Chip(S.Installed))), 0, 3);
        grid.Add(Ui.Split(Ui.Outline(S.Cancel, () => Nav.PopAsync()), Ui.Primary(S.ApplyTheme, ApplyAsync, _scene is not null)), 0, 4);
        return grid;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_scene is not null)
        {
            return;
        }

        ZoneContent zone;
        ZoneState state;
        if (Host.Shown is { } shown && shown.Zone.ZoneId == zoneId)
        {
            (zone, state) = shown;
        }
        else
        {
            zone = await Task.Run(() => Host.Content.LoadZone(zoneId));
            state = new ZoneEngine(zone, new SystemRandomSource()).CreateInitialState();
        }

        _images = await Host.LoadImagesAsync(zone, packId);
        _scene = new WorldScene(zone) { State = state, Images = _images, ShowSites = false, AmbientMotion = Host.Settings.AmbientAnimations, ReduceMotion = Host.ReduceMotion };
        Rebuild();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _scene?.Images = null;
        _images?.Dispose();
    }

    private async Task ApplyAsync()
    {
        await Host.ApplyThemeAsync(zoneId, packId);
        await Nav.PopAsync();
        Nav.Top?.Toast(string.Format(S.Culture, S.ThemeApplied, name));
    }
}
