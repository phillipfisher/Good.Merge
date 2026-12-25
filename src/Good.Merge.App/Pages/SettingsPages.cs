using System.Globalization;
using Good.Merge.App.Controls;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Client;
using Microsoft.Maui.Controls.Shapes;

namespace Good.Merge.App.Pages;

/// <summary>Base for the pages below Settings: a header and a scrolling column.</summary>
public abstract class SettingsSubPage : AppPage
{
    protected static PlayerSettings Current => Host.Settings;

    protected abstract string PageTitle { get; }

    protected static void Set(Func<PlayerSettings, PlayerSettings> change) => Host.Player.Settings.Update(change);

    protected static Func<Task> Go(Func<Page> page) => () => Nav.PushAsync(page());

    protected abstract View Rows();

    protected override View Build() => Scrolling(Header(PageTitle), Rows());
}

public sealed class SettingsPage : SettingsSubPage
{
    protected override string PageTitle => S.Settings;

    protected override View Rows() => Ui.Rows(
        Ui.Row(Icons.Gamepad, S.Gameplay, S.GameplayText, Go(() => new GameplayPage())),
        Ui.Row(Icons.Music, S.Audio, S.AudioText, Go(() => new AudioPage())),
        Ui.Row(Icons.Palette, S.Appearance, S.AppearanceText, Go(() => new AppearancePage())),
        Ui.Row(Icons.Accessibility, S.Accessibility, S.AccessibilityText, Go(() => new AccessibilityPage())),
        Ui.Row(Icons.CloudDownload, S.StorageDownloads, S.StorageDownloadsText, Go(() => new StoragePage())),
        Ui.Row(Icons.Archive, S.Backups, S.BackupsText, Go(() => new BackupsPage())),
        Ui.Row(Icons.Language, S.Language, S.LanguageText, Go(() => new LanguagePage())),
        Ui.Row(Icons.Info, S.About, S.AboutText, Go(() => new AboutPage())));
}

public sealed class GameplayPage : SettingsSubPage
{
    protected override string PageTitle => S.Gameplay;

    protected override View Rows() => Ui.Column(
        14,
        Ui.Rows(
            Ui.SwitchRow(null, S.MergeHints, S.MergeHintsText, Current.MergeHints, v => Set(s => s with { MergeHints = v })),
            Ui.SwitchRow(null, S.ConfirmRecycling, S.ConfirmRecyclingText, Current.ConfirmRecycling, v => Set(s => s with { ConfirmRecycling = v })),
            Ui.SwitchRow(null, S.OutputPreview, S.OutputPreviewText, Current.OutputPreview, v => Set(s => s with { OutputPreview = v })),
            Ui.SwitchRow(null, S.Celebrations, S.CelebrationsText, Current.Celebrations, v => Set(s => s with { Celebrations = v })),
            Ui.SwitchRow(null, S.TutorialTips, S.TutorialTipsText, Current.TutorialTips, v => Set(s => s with { TutorialTips = v }))),
        Ui.Rows(Ui.Row(null, S.ReplayTutorial, S.ReplayTutorialText, ReplayAsync)));

    /// <summary>Shows the tips again over the player's real game. No progress changes.</summary>
    private async Task ReplayAsync()
    {
        if (!await AskAsync(S.ReplayTutorial, S.ReplayTutorialQuestion, S.Cancel, S.Start))
        {
            return;
        }

        Set(s => s with { TutorialTips = true });
        Host.Player.View.Update(v => v with { Tutorial = TutorialStep.Generate });
        if (Host.Shown?.Zone.ZoneId is { } zone)
        {
            Host.Player.View.Update(v => v.With(v.Zone(zone) with { View = PlayView.Merge }));
        }

        await Nav.HomeAsync();
        if (Nav.Top is { } home && Host.Shown is { } shown)
        {
            await ZoneLauncher.PlayAsync(home, shown.Zone.ZoneId);
        }
    }
}

public sealed class AudioPage : SettingsSubPage
{
    protected override string PageTitle => S.Audio;

    protected override View Rows() => Ui.Column(
        14,
        Ui.Rows(
            Ui.SwitchRow(Icons.Music, S.Music, S.MusicText, Current.Music, v => Set(s => s with { Music = v })),
            Ui.SwitchRow(Icons.Sound, S.Sound, S.SoundText, Current.Sound, v => Set(s => s with { Sound = v })),
            Ui.SwitchRow(Icons.Haptics, S.Haptics, S.HapticsText, Current.Haptics, v => Set(s => s with { Haptics = v }))),
        Volume(S.MusicVolume, Current.MusicVolume, v => Set(s => s with { MusicVolume = v }), null),
        Volume(S.SoundVolume, Current.SoundVolume, v => Set(s => s with { SoundVolume = v }), () => Host.Feedback.Play(SoundKind.Merge)),
        Ui.Note(S.AudioNote));

    private static Border Volume(string title, double value, Action<double> changed, Action? released)
    {
        var percent = Ui.Text(value.ToString("P0", CultureInfo.CurrentCulture), 14, bold: true);
        var slider = new Slider(0, 1, value).Themed(Slider.MinimumTrackColorProperty, Theme.Bar).Themed(Slider.MaximumTrackColorProperty, Theme.TrackOff).Themed(Slider.ThumbColorProperty, Theme.Accent);
        SemanticProperties.SetDescription(slider, title);
        slider.ValueChanged += (_, e) => percent.Text = e.NewValue.ToString("P0", CultureInfo.CurrentCulture);
        void Commit()
        {
            changed(Math.Round(slider.Value, 2));
            released?.Invoke();
        }

        slider.DragCompleted += (_, _) => Commit();
#if WINDOWS
        // Keyboard changes have no drag; save them a moment after the last one.
        var version = 0;
        slider.ValueChanged += async (_, _) =>
        {
            var mine = ++version;
            await Task.Delay(400);
            if (mine == version)
            {
                changed(Math.Round(slider.Value, 2));
            }
        };
#endif
        return Ui.Card(Ui.Column(4, Ui.Line(null, Ui.Text(title, 16, bold: true), percent), slider));
    }
}

public sealed class AppearancePage : SettingsSubPage
{
    protected override string PageTitle => S.Appearance;

    protected override View Rows() => Ui.Column(
        14,
        Ui.Column(8, Ui.Heading(S.InterfaceMode, 16), Ui.Segments([S.System, S.Light, S.Dark], (int)Current.Mode, i => Set(s => s with { Mode = (InterfaceMode)i }))),
        Ui.Rows(
            Ui.Row(null, S.InterfaceTheme, S.Original, Go(() => new ThemesPage())),
            Ui.Row(null, S.ZoneThemes, Host.Shown is { } shown ? $"{shown.Zone.Text(shown.Zone.Zone.NameKey, Host.Locale)}: {Host.ThemeName(shown.Zone.ZoneId)}" : S.Original, Go(() => new ThemesPage())),
            Ui.SwitchRow(null, S.AmbientAnimations, S.AmbientAnimationsText, Current.AmbientAnimations, v => Set(s => s with { AmbientAnimations = v }))));
}

public sealed class AccessibilityPage : SettingsSubPage
{
    protected override string PageTitle => S.Accessibility;

    protected override View Rows() => Ui.Column(
        14,
        Ui.Column(8, Ui.Heading(S.InterfaceText, 16), Ui.Segments([S.System, S.Large, S.ExtraLarge], (int)Current.TextSize, i => Set(s => s with { TextSize = (TextSize)i }))),
        Ui.Rows(
            Ui.SwitchRow(null, S.ReduceMotion, S.ReduceMotionText, Current.ReduceMotion, v => Set(s => s with { ReduceMotion = v })),
            Ui.SwitchRow(null, S.HighContrast, S.HighContrastText, Current.HighContrast, v => Set(s => s with { HighContrast = v })),
            Ui.SwitchRow(null, S.TierNumbers, S.TierNumbersText, Current.TierNumbers, v => Set(s => s with { TierNumbers = v })),
            Ui.SwitchRow(null, S.Indicators, S.IndicatorsText, Current.ExtraIndicators, v => Set(s => s with { ExtraIndicators = v })),
            Ui.SwitchRow(null, S.TapToMerge, S.TapToMergeText, Current.TapToMerge, v => Set(s => s with { TapToMerge = v }))),
        Ui.Note(S.AccessibilityNote));
}

public sealed class LanguagePage : SettingsSubPage
{
    /// <summary>The languages the app is really translated into.</summary>
    private static readonly string[] Shipped = ["en"];

    protected override string PageTitle => S.Language;

    protected override View Rows() => Ui.Column(
        14,
        Ui.Rows([Ui.RadioRow(S.SystemLanguage, S.SystemLanguageText, Current.Language is null, () => Choose(null)),
            .. Shipped.Select(code => Ui.RadioRow(new CultureInfo(code).NativeName, null, Current.Language == code, () => Choose(code)))]),
        Ui.Note(S.LanguageNote));

    private Task Choose(string? code)
    {
        Set(s => s with { Language = code });
        Rebuild();
        return Task.CompletedTask;
    }
}

// ---- Storage & Downloads ----
public sealed class StoragePage : LibraryPage
{
    protected override View Build()
    {
        var installed = Host.Content.Installed;
        var zones = installed.Zones.Sum(z => z.Bytes);
        var themes = installed.Themes.Sum(t => t.Bytes);
        var total = Math.Max(1, zones + themes);
        var bar = new Grid { HeightRequest = 12, ColumnDefinitions = [new(new GridLength(zones / (double)total, GridUnitType.Star)), new(new GridLength(themes / (double)total, GridUnitType.Star))] };
        bar.Add(new BoxView { CornerRadius = 6 }.Themed(BoxView.ColorProperty, Theme.Bar), 0);
        if (themes > 0)
        {
            bar.Add(new BoxView { CornerRadius = 6 }.Themed(BoxView.ColorProperty, Theme.GoldEdge), 1);
        }

        var device = Host.Device;
        return Scrolling(Header(S.StorageDownloads), Ui.Column(
            14,
            Ui.Card(Ui.Column(4, Ui.Text(S.InstalledContent, 13.5, secondary: true), Ui.Heading(Size(zones + themes), 19), bar, new HorizontalStackLayout { Spacing = 14, Children = { Legend(Theme.Bar, $"{S.Zones} {Size(zones)}"), Legend(Theme.GoldEdge, $"{S.Themes} {Size(themes)}") } })),
            Ui.Rows(
                Ui.Row(null, S.ManageZones, null, () => Nav.PushAsync(new ManageContentPage(zones: true))),
                Ui.Row(null, S.ManageThemes, null, () => Nav.PushAsync(new ManageContentPage(zones: false))),
                Ui.Row(null, S.StorageLimit, S.StorageLimitText, () => Nav.PushAsync(new StorageLimitPage()), Ui.Text(device.Current.StorageLimit is { } limit ? StorageLimitPage.Name(limit) : S.Unlimited, 14, secondary: true)),
                Ui.SwitchRow(null, S.Cellular, S.CellularText, device.Current.CellularDownloads, v => device.Update(s => s with { CellularDownloads = v })),
                Ui.SwitchRow(null, S.DailyRefresh, S.DailyRefreshText, device.Current.DailyRefresh, v => device.Update(s => s with { DailyRefresh = v })),
                Ui.Row(null, S.CheckContent, device.Current.LastCatalogCheck is { } last ? string.Format(S.Culture, S.LastChecked, last.ToLocalTime()) : S.NeverChecked, CheckAsync),
                Ui.Row(null, S.ClearCache, S.ClearCacheText, ClearAsync))));

        static HorizontalStackLayout Legend((Color, Color) color, string text) => new() { Spacing = 6, Children = { new BoxView { WidthRequest = 10, HeightRequest = 10, CornerRadius = 3, VerticalOptions = LayoutOptions.Center }.Themed(BoxView.ColorProperty, color), Ui.Text(text, 13, secondary: true) } };
    }

    private async Task CheckAsync()
    {
        var before = Host.Downloads.Catalog.Zones.Count + Host.Downloads.Catalog.Themes.Count;
        var error = await Host.Downloads.RefreshAsync();
        var found = Host.Downloads.Catalog.Zones.Count + Host.Downloads.Catalog.Themes.Count - before;
        Rebuild();
        Toast(error != DownloadError.None ? Explain(error) : found > 0 ? S.NewContent : S.ContentUpToDate);
    }

    private async Task ClearAsync()
    {
        var freed = await Task.Run(Host.Downloads.ClearTemporary);
        Toast(string.Format(S.Culture, S.CacheCleared, Size(freed)));
    }
}

public sealed class ManageContentPage(bool zones) : LibraryPage
{
    protected override View Build()
    {
        var packages = zones ? Host.Content.Installed.Zones : Host.Content.Installed.Themes;
        var column = Ui.Column(12);
        foreach (var package in packages)
        {
            var picture = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, WidthRequest = 84, HeightRequest = 58, Content = new PictureView(package.Id, package.ContentVersion, 58) };
            var text = Ui.Column(2, Ui.Heading(package.Name, 16), Ui.Text($"{Size(package.Bytes)} · {(package.Bundled ? S.BundledStarter : package.ContentVersion)}", 13.5, secondary: true));
            column.Add(Ui.Card(Ui.Line(picture, text, package.Bundled ? Ui.Chip(S.Required, ChipStyle.Plain) : Ui.Outline(S.Remove, () => RemoveAsync(package)))));
        }

        if (packages.Count == 0)
        {
            column.Add(Ui.Empty(Icons.Palette, S.NoThemesTitle, S.NoThemesText, Ui.Soft(S.Themes, () => Nav.PushAsync(new ThemesPage()))));
        }

        column.Add(Ui.Text(zones ? S.RemoveZonesNote : S.RemoveThemesNote, 13.5, secondary: true));
        return Scrolling(Header(zones ? S.DownloadedZones : S.DownloadedThemes), column);
    }

    private async Task RemoveAsync(Content.InstalledPackage package)
    {
        if (!await AskAsync(string.Format(S.Culture, S.RemoveTitle, package.Name), string.Format(S.Culture, zones ? S.RemoveZoneText : S.RemoveThemeText, Size(package.Bytes)), S.Cancel, S.Remove, danger: true))
        {
            return;
        }

        try
        {
            if (zones)
            {
                if (Host.Zone?.Zone.ZoneId == package.Id)
                {
                    // Its art is on screen in the menu; choose another zone first.
                    await TellAsync(S.ZoneInUseTitle, S.ZoneInUseText);
                    return;
                }

                Host.Content.RemoveZone(package.Id);
            }
            else
            {
                if (package.TargetZoneId is { } zone && Host.Settings.ThemeOf(zone) == package.Id)
                {
                    await Host.ApplyThemeAsync(zone, null);
                }

                Host.Content.RemoveTheme(package.Id);
            }

            Rebuild();
            Toast(string.Format(S.Culture, S.Removed, package.Name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await TellAsync(S.RemoveFailedTitle, S.RemoveFailedText);
        }
    }
}

public sealed class StorageLimitPage : SettingsSubPage
{
    private const long Megabyte = 1024 * 1024;
    private static readonly long?[] Presets = [null, 250 * Megabyte, 500 * Megabyte, 1024 * Megabyte, 2048 * Megabyte];
    private long? _limit = Host.Device.Current.StorageLimit;

    protected override string PageTitle => S.StorageLimit;

    public static string Name(long? limit) => limit switch
    {
        null => S.Unlimited,
        >= 1024 * Megabyte when limit % (1024 * Megabyte) == 0 => $"{limit / (1024 * Megabyte)} GB",
        _ => $"{limit / Megabyte} MB",
    };

    protected override View Build() => Scrolling(Header(PageTitle), Rows(), Ui.Split(Ui.Outline(S.Cancel, () => Nav.PopAsync()), Ui.Primary(S.Save, () =>
    {
        Host.Device.Update(s => s with { StorageLimit = _limit });
        return Nav.PopAsync();
    })));

    protected override View Rows()
    {
        var custom = !Presets.Contains(_limit);
        return Ui.Column(
            14,
            Ui.Rows([.. Presets.Select(p => Ui.RadioRow(Name(p), null, _limit == p, () => Choose(p))), Ui.RadioRow(S.CustomLimit, custom ? Name(_limit) : null, custom, CustomAsync)]),
            Ui.Note(S.StorageLimitNote));
    }

    private Task Choose(long? limit)
    {
        _limit = limit;
        Rebuild();
        return Task.CompletedTask;
    }

    private async Task CustomAsync()
    {
        var entry = new Entry { Keyboard = Keyboard.Numeric, MaxLength = 6, Text = _limit is { } l ? (l / Megabyte).ToString(CultureInfo.CurrentCulture) : "100", FontSize = 16 * Theme.TextScale, BackgroundColor = Colors.Transparent }.Themed(Entry.TextColorProperty, Theme.Text);
        SemanticProperties.SetDescription(entry, S.CustomLimit);
        if (await AskAsync(S.CustomLimit, S.CustomLimitText, S.Cancel, S.Ok, content: Ui.Card(entry, 6, 12)))
        {
            if (int.TryParse(entry.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var megabytes) && megabytes >= 10)
            {
                await Choose(megabytes * Megabyte);
            }
            else
            {
                Toast(S.CustomLimitInvalid);
            }
        }
    }
}
