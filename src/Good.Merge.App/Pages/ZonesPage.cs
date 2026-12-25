using Good.Merge.App.Controls;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Client;
using Good.Merge.Content;

namespace Good.Merge.App.Pages;

/// <summary>A page with cards for downloadable content. It follows running downloads and explains failures once.</summary>
public abstract class LibraryPage : AppPage
{
    private bool _explaining;
    private volatile bool _updating;
    private object? _shown;
    private ContentView? _progress;
    private int _percent;

    protected static string Size(long bytes) => bytes < 1024 * 1024 ? string.Format(S.Culture, S.SizeKb, bytes / 1024.0) : string.Format(S.Culture, S.SizeMb, bytes / 1048576.0);

    protected static string Explain(DownloadError error) => error switch
    {
        DownloadError.Offline => S.ErrorOffline,
        DownloadError.CellularNotAllowed => S.ErrorCellular,
        DownloadError.Damaged => S.ErrorDamaged,
        DownloadError.NeedsNewerApp => S.ErrorNeedsUpdate,
        DownloadError.Incompatible => S.ErrorIncompatible,
        DownloadError.StorageLimit => S.ErrorStorageLimit,
        DownloadError.DeviceFull => S.ErrorDeviceFull,
        _ => S.ErrorUnavailable,
    };

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _shown = Shown();
        Rebuild();
        Host.Downloads.Changed += OnDownloads;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        Host.Downloads.Changed -= OnDownloads;
    }

    protected static Border? StaleNote() => Host.Downloads.IsStale ? Ui.Note(S.CatalogOffline, gold: true) : null;

    /// <summary>Download button, or progress with a cancel button while this entry is loading.</summary>
    protected View DownloadControls(CatalogEntry entry, bool update)
    {
        if (Host.Downloads.Active is { } active && active.Id == entry.Id)
        {
            _progress = new ContentView();
            _percent = -1;
            ShowProgress(active);
            return Ui.Column(8, _progress, Ui.Outline(S.CancelDownload, () =>
            {
                Host.Downloads.Cancel();
                return Task.CompletedTask;
            }));
        }

        if (!entry.IsSupported)
        {
            return Ui.Note(S.ErrorNeedsUpdate, gold: true);
        }

        return Ui.Primary(update ? S.Update : S.Download, () => DownloadAsync(entry), Host.Downloads.Active is null);
    }

    protected async Task DownloadAsync(CatalogEntry entry)
    {
        var error = await Host.Downloads.InstallAsync(entry);
        if (error is DownloadError.None or DownloadError.Cancelled || _explaining)
        {
            Host.Downloads.DismissError();
            return;
        }

        _explaining = true;
        var again = await AskAsync(S.DownloadFailedTitle, string.Format(S.Culture, S.DownloadFailedText, entry.Name, Explain(error)), S.Close, S.TryAgain);
        _explaining = false;
        Host.Downloads.DismissError();
        if (again)
        {
            await DownloadAsync(entry);
        }
    }

    /// <summary>Everything about the library that changes the cards, as opposed to the progress of one download.</summary>
    private static object Shown() => (Host.Downloads.Active?.Id, Host.Downloads.Catalog, Host.Downloads.IsStale, Host.Content.Installed);

    private void ShowProgress(DownloadProgress active)
    {
        var percent = active.Total == 0 ? 0 : (int)(active.Received * 100 / active.Total);
        if (percent != _percent)
        {
            _percent = percent;
            _progress!.Content = Ui.Progress(percent, 100, string.Format(S.Culture, S.Downloading, percent));
        }
    }

    /// <summary>Downloads report every piece they receive, far more often than the screen can or should follow.</summary>
    private void OnDownloads(object? sender, EventArgs e)
    {
        if (_updating)
        {
            return;
        }

        _updating = true;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            await Task.Delay(100);
            _updating = false;
            if (!IsVisiblePage)
            {
                return;
            }

            var shown = Shown();
            if (!shown.Equals(_shown))
            {
                _shown = shown;
                Rebuild();
            }
            else if (Host.Downloads.Active is { } active && _progress is not null)
            {
                ShowProgress(active);
            }
        });
    }
}

/// <summary>Explore Zones.</summary>
public sealed class ZonesPage : LibraryPage
{
    private int _filter;

    protected override double ContentWidth => 1100;

    protected override View Build()
    {
        var all = ZoneLibrary.Build(Host.Downloads.Catalog, Host.Content.Installed, Host.Player.Progress());
        var zones = all.Where(z => _filter switch
        {
            1 => z.Progress == ZoneProgress.InProgress,
            2 => z.Progress == ZoneProgress.NotStarted,
            3 => z.Progress == ZoneProgress.Completed,
            4 => z.Installed is not null,
            _ => true,
        }).ToList();
        var filters = Ui.Segments([S.FilterAll, S.FilterInProgress, S.FilterNotStarted, S.FilterCompleted, S.FilterDownloaded], _filter, Filter);
        View body = zones.Count > 0
            ? Ui.Tiles([.. zones.Select(Card)], Width >= 760 ? 2 : 1, 12)
            : Ui.Empty(Icons.Compass, S.NoZonesTitle, _filter == 3 ? S.NoZonesCompleted : S.NoZonesText, Ui.Soft(S.ShowAllZones, () =>
            {
                Filter(0);
                return Task.CompletedTask;
            }));
        return Scrolling(Header(S.ExploreZones, S.ExploreZonesText), Ui.Column(12, filters, StaleNote(), body, Host.Downloads.IsStale ? Ui.Outline(S.RetryCatalog, () => Host.Downloads.RefreshAsync()) : null));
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

    private void Filter(int filter)
    {
        _filter = filter;
        Rebuild();
    }

    private Border Card(LibraryZone zone)
    {
        var column = Ui.Column(10, Ui.Line(null, Ui.Heading(zone.Name, 18), Ui.Chip(zone.IsLocked ? S.Locked : Host.ThemeName(zone.ZoneId), zone.IsLocked ? ChipStyle.Plain : ChipStyle.Soft)));
        if (zone.Entry?.Description is { } description)
        {
            column.Add(Ui.Text(description, 14, secondary: true));
        }

        if (zone.Save is { } save)
        {
            column.Add(Ui.Progress(save.Completed, save.Total, string.Format(S.Culture, S.ProjectsProgress, save.Completed, save.Total)));
        }

        if (zone.IsLocked)
        {
            column.Add(Ui.Text(string.Format(S.Culture, S.ZoneLockedText, string.Join(", ", zone.MissingZones)), 14, secondary: true));
        }
        else if (zone.Installed is null)
        {
            if (zone.Entry is { } entry)
            {
                column.Add(Ui.Text(string.Format(S.Culture, S.NotDownloaded, Size(entry.SizeBytes)), 13.5, secondary: true));
                column.Add(DownloadControls(entry, update: false));
            }
        }
        else
        {
            column.Add(Ui.Primary(zone.Progress switch { ZoneProgress.NotStarted => S.StartPlaying, ZoneProgress.Completed => S.Revisit, _ => S.Continue }, () => ZoneLauncher.PlayAsync(this, zone.ZoneId)));
            if (zone.Entry is { } entry && Host.Downloads.HasUpdate(entry))
            {
                column.Add(Ui.Text(string.Format(S.Culture, S.UpdateAvailable, entry.ContentVersion, Size(entry.SizeBytes)), 13.5, secondary: true));
                column.Add(DownloadControls(entry, update: true));
            }
        }

        column.Padding = 14;
        var version = zone.Entry?.ContentVersion ?? zone.Installed?.ContentVersion ?? string.Empty;
        return Ui.Card(Ui.Column(0, new PictureView(zone.ZoneId, version), column), 0);
    }
}
