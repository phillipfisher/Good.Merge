using Good.Merge.App.Controls;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Client;
using Good.Merge.Content;
using Microsoft.Maui.Controls.Shapes;

namespace Good.Merge.App.Pages;

/// <summary>Everything here acts on the active player's Good Merge progress and nothing else.</summary>
public sealed class BackupsPage : SettingsSubPage
{
    protected override string PageTitle => S.Backups;

    protected override View Rows()
    {
        var problem = Host.Zone?.HasSaveProblem == true;
        return Ui.Column(
            14,
            Ui.Card(Ui.Line(new IconView(problem ? Icons.Warning : Icons.CheckCircle, 26), Ui.Column(2, Ui.Heading(problem ? S.SaveFailedTitle : S.ProgressSaved), Ui.Text(string.Format(S.Culture, S.ProgressSavedText, Host.PlayerName), 13.5, secondary: true)))),
            Ui.Rows(
                Ui.Row(null, S.Export, S.ExportText, Go(() => new ChooseSavePage(reset: false))),
                Ui.Row(null, S.Import, S.ImportText, () => PickImportAsync(this)),
                Ui.Row(null, S.ResetZone, S.ResetZoneText, Go(() => new ChooseSavePage(reset: true))),
                Ui.Row(null, S.ResetAll, S.ResetAllText, ResetAllAsync)));
    }

    /// <summary>The system's file picker; the chosen file is copied before anything reads it.</summary>
    internal static async Task PickImportAsync(AppPage page)
    {
        try
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = S.Import,
                FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                {
                    [DevicePlatform.WinUI] = [FileHelpers.SaveExtension],
                    [DevicePlatform.Android] = ["*/*"],
                    [DevicePlatform.iOS] = ["com.phillipfisher.goodmerge.save", "public.data"],
                    [DevicePlatform.MacCatalyst] = ["com.phillipfisher.goodmerge.save", "public.data"],
                }),
            });
            if (file is null)
            {
                return;
            }

            await using var stream = await file.OpenReadAsync();
            if (await FileHelpers.CopyBoundedAsync(stream, file.FileName) is { } path)
            {
                await Nav.PushAsync(new ImportPage(file.FileName, path));
            }
            else
            {
                await page.TellAsync(S.ImportInvalidTitle, S.ImportInvalid);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await page.TellAsync(S.ImportInvalidTitle, S.ImportUnreadable);
        }
    }

    private async Task ResetAllAsync()
    {
        if (Host.Player.Progress().Count == 0)
        {
            Toast(S.NoProgress);
            return;
        }

        if (await AskAsync(S.ResetAllTitle, string.Format(S.Culture, S.ResetAllQuestion, Host.PlayerName), S.Cancel, S.ResetAllAction, danger: true))
        {
            await ResetAsync(this, () => Host.Player.ResetAll());
        }
    }

    internal static async Task ResetAsync(AppPage page, Action reset)
    {
        try
        {
            await Host.FlushAsync();
            reset();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await page.TellAsync(S.ResetFailedTitle, S.ResetFailedText);
            return;
        }

        await Host.ReopenAsync();
        await Nav.HomeAsync();
        Nav.Top?.Toast(S.ResetDone);
    }
}

/// <summary>Chooses one zone with progress, to export or to reset it.</summary>
public sealed class ChooseSavePage(bool reset) : SettingsSubPage
{
    private string? _zone;

    protected override string PageTitle => reset ? S.ResetZone : S.Export;

    protected override View Build() => Scrolling(Header(PageTitle), Rows(), _zone is null ? null
        : reset ? Ui.Danger(S.ResetZoneAction, ResetAsync) : Ui.Primary(S.ChooseDestination, () => ExportAsync()));

    protected override View Rows()
    {
        var saves = Host.Player.Progress();
        _zone = _zone is not null && saves.ContainsKey(_zone) ? _zone : saves.Keys.FirstOrDefault(k => k == Host.Zone?.Zone.ZoneId) ?? saves.Keys.FirstOrDefault();
        if (_zone is null)
        {
            return Ui.Empty(Icons.Archive, S.NoProgress, S.NoProgressText);
        }

        var column = Ui.Column(12);
        foreach (var (id, save) in saves)
        {
            var picture = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, WidthRequest = 84, HeightRequest = 58, Content = new PictureView(id, Host.Content.FindZone(id)?.ContentVersion ?? save.ContentVersion, 58) };
            var info = $"{string.Format(S.Culture, S.ProjectsProgress, save.Completed, save.Total)} · {Host.PlayerName}";
            var card = Ui.Card(Ui.Line(picture, Ui.Column(2, Ui.Heading(ZoneName(id), 16), Ui.Text(info, 13.5, secondary: true)), id == _zone ? Ui.Chip(S.Selected) : null));
            column.Add(Ui.Tappable(card, id == _zone ? string.Format(S.Culture, S.A11ySelected, ZoneName(id)) : ZoneName(id), () =>
            {
                _zone = id;
                Rebuild();
                return Task.CompletedTask;
            }));
        }

        column.Add(Ui.Note(reset ? S.ResetNote : S.ExportNote, gold: reset));
        return column;
    }

    internal static string ZoneName(string id) => Host.Content.FindZone(id)?.Name ?? Host.Downloads.Catalog.Zones.FirstOrDefault(z => z.ZoneId == id)?.Name ?? S.UnknownZone;

    private async Task ExportAsync()
    {
        var name = FileHelpers.FileTitle(ZoneName(_zone!), FileHelpers.SaveExtension);
        var path = System.IO.Path.Combine(FileHelpers.ShareDir, name);
        try
        {
            await using (var target = File.Create(path))
            {
                await Host.Player.ExportAsync(_zone!, target, DateTimeOffset.UtcNow);
            }

            var result = await PlatformFilesFactory.Create().ExportAsync(path, name, FileHelpers.SaveMime);
            if (result == FileOpResult.Done)
            {
                Toast(S.ExportDone);
            }
            else if (result != FileOpResult.Cancelled)
            {
                await TellAsync(S.ExportFailedTitle, S.ExportFailedText);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DamagedSaveException)
        {
            await TellAsync(S.ExportFailedTitle, S.ExportFailedText);
        }
        finally
        {
            FileHelpers.TryDelete(path);
        }
    }

    private async Task ResetAsync()
    {
        var zone = _zone!;
        if (await AskAsync(string.Format(S.Culture, S.ResetTitle, ZoneName(zone)), string.Format(S.Culture, S.ResetQuestion, Host.PlayerName), S.Cancel, S.ResetZoneAction, danger: true, extra: (S.ExportFirst, ExportAsync)))
        {
            await BackupsPage.ResetAsync(this, () => Host.Player.ResetZone(zone));
        }
    }
}

/// <summary>Shows what a checked save contains before it may replace anything.</summary>
public sealed class ImportPage(string fileName, string path) : SettingsSubPage
{
    private ImportCandidate? _candidate;

    protected override string PageTitle => S.Import;

    protected override View Build()
    {
        if (_candidate is null)
        {
            return Scrolling(Header(PageTitle), new ActivityIndicator { IsRunning = true, HeightRequest = 60 }.Themed(ActivityIndicator.ColorProperty, Theme.Accent));
        }

        var buttons = _candidate.Problem == ImportProblem.None
            ? Ui.Split(Ui.Outline(S.Cancel, () => Nav.PopAsync()), Ui.Primary(S.ReviewReplacement, ReplaceAsync))
            : Ui.Split(Ui.Outline(S.Close, () => Nav.PopAsync()), Ui.Primary(S.ChooseAnother, ChooseAnotherAsync));
        return Scrolling(Header(PageTitle), Rows(), buttons);
    }

    protected override View Rows()
    {
        var candidate = _candidate!;
        if (candidate.Problem != ImportProblem.None)
        {
            var reason = candidate.Problem switch
            {
                ImportProblem.NeedsNewerApp => S.ImportNeedsApp,
                ImportProblem.ZoneNotInstalled => string.Format(S.Culture, S.ImportNeedsZone, ChooseSavePage.ZoneName(candidate.Save!.ZoneId)),
                ImportProblem.NeedsNewerZone => S.ImportNeedsNewerZone,
                _ => S.ImportInvalid,
            };
            return Ui.Empty(Icons.Warning, S.ImportInvalidTitle, reason + " " + S.ImportUnchanged);
        }

        var (save, zone) = (candidate.Save!, candidate.Zone!);
        var total = zone.Zone.CompletionProjectIds.Count;
        var imported = zone.Zone.CompletionProjectIds.Count(save.State.CompletedProjects.Contains);
        var current = Host.Player.Progress().GetValueOrDefault(save.ZoneId);
        var name = zone.Text(zone.Zone.NameKey, Host.Locale);
        return Ui.Column(
            12,
            Ui.Card(Ui.Column(4, Ui.Text(S.SelectedFile, 13.5, secondary: true), Ui.Heading(fileName, 16), Ui.Text($"{name} · {save.ContentVersion} · {string.Format(S.Culture, S.ExportedAt, save.ExportedAt.ToLocalTime())}", 13.5, secondary: true),
                Ui.Line(null, Ui.Text(S.ImportedProgress, 14, bold: true), Ui.Chip(string.Format(S.Culture, S.ProjectsProgress, imported, total))))),
            Ui.Card(Ui.Column(8, Ui.Heading(string.Format(S.Culture, S.CurrentProgress, Host.PlayerName), 16), current is null ? Ui.Text(S.NoProgress, secondary: true) : Ui.Progress(current.Completed, current.Total, string.Format(S.Culture, S.ProjectsProgress, current.Completed, current.Total)))),
            current is null ? null : Ui.Note(string.Format(S.Culture, S.ImportReplaces, name), gold: true));
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_candidate is not null)
        {
            return;
        }

        _candidate = await Task.Run(() =>
        {
            try
            {
                using var stream = File.OpenRead(path);
                return Host.Player.CheckImport(stream);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PackageException)
            {
                return new ImportCandidate(ImportProblem.Invalid, ex.Message, null, null);
            }
        });
        FileHelpers.TryDelete(path);
        Rebuild();
    }

    private async Task ChooseAnotherAsync()
    {
        await Nav.PopAsync();
        if (Nav.Top is { } page)
        {
            await BackupsPage.PickImportAsync(page);
        }
    }

    private async Task ReplaceAsync()
    {
        var zone = _candidate!.Zone!;
        var name = zone.Text(zone.Zone.NameKey, Host.Locale);
        if (!await AskAsync(string.Format(S.Culture, S.ReplaceTitle, name), string.Format(S.Culture, S.ReplaceText, Host.PlayerName), S.Cancel, S.Replace, danger: true))
        {
            return;
        }

        try
        {
            await Host.FlushAsync();
            await Host.Player.ReplaceAsync(_candidate);
            await Host.OpenZoneAsync(zone.ZoneId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DamagedSaveException or PackageException)
        {
            await TellAsync(S.ImportFailedTitle, S.ImportFailedText);
            return;
        }

        await Nav.HomeAsync();
        Nav.Top?.Toast(S.ImportDone);
    }
}
