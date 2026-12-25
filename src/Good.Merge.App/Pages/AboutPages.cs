using System.Text;
using Good.Frame;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Content;

namespace Good.Merge.App.Pages;

public sealed class AboutPage : SettingsSubPage
{
    private const string Repository = "https://github.com/phillipfisher/Good.Merge";

    protected override string PageTitle => S.About;

    protected override View Rows()
    {
        var logo = new Image { Source = "splash.png", WidthRequest = 84, HeightRequest = 84, HorizontalOptions = LayoutOptions.Center };
        AutomationProperties.SetIsInAccessibleTree(logo, false);
        return Ui.Column(
            14,
            Ui.Card(Ui.Column(6, logo, Ui.Heading("Good Merge", 24, TextAlignment.Center), Ui.Text(string.Format(S.Culture, S.Version, AppInfo.Current.VersionString, AppInfo.Current.BuildString), 14, secondary: true, align: TextAlignment.Center), Ui.Text(S.Slogan, 14, bold: true, align: TextAlignment.Center))),
            Ui.Rows(
                Ui.Row(null, S.GoodGames, S.GoodGamesText, () => OpenAsync("https://github.com/phillipfisher/Good.Games")),
                Ui.Row(null, S.GoodFamily, S.GoodFamilyText, () => OpenAsync("https://github.com/phillipfisher/Good.Family")),
                Ui.Row(null, S.Philosophy, null, Go(() => new TextPage(S.Philosophy, () => Task.FromResult(S.PhilosophyText)))),
                Ui.Row(null, S.Contact, S.ContactText, () => OpenAsync(Repository + "/issues")),
                Ui.Row(null, S.Privacy, null, Go(() => new TextPage(S.Privacy, () => TextPage.AssetAsync("privacy.md")))),
                Ui.Row(null, S.Credits, null, Go(() => new TextPage(S.Credits, () => TextPage.AssetAsync("notices.md")))),
                Ui.Row(null, S.Technical, null, Go(() => new TechnicalPage()))),
            Ui.Text(S.DevelopedBy, 13.5, secondary: true, align: TextAlignment.Center));
    }

    private async Task OpenAsync(string address)
    {
        try
        {
            if (await Browser.Default.OpenAsync(address, BrowserLaunchMode.External))
            {
                return;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No browser is installed or it is blocked, for example by parental controls.
            System.Diagnostics.Debug.WriteLine(ex);
        }

        await TellAsync(S.LinkFailedTitle, address);
    }
}

/// <summary>A text that ships with the app, with just enough Markdown for headings, lists and tables.</summary>
public sealed class TextPage(string title, Func<Task<string>> load) : SettingsSubPage
{
    private string? _text;

    protected override string PageTitle => title;

    public static async Task<string> AssetAsync(string name)
    {
        using var reader = new StreamReader(await FileSystem.Current.OpenAppPackageFileAsync(name));
        return await reader.ReadToEndAsync();
    }

    protected override View Rows()
    {
        var column = Ui.Column(8);
        foreach (var raw in (_text ?? string.Empty).Split('\n'))
        {
            var line = raw.Trim().Replace("**", string.Empty, StringComparison.Ordinal).Replace("`", string.Empty, StringComparison.Ordinal);
            if (line.Length == 0 || line.StartsWith("|--", StringComparison.Ordinal) || line.StartsWith("| --", StringComparison.Ordinal) || line.StartsWith("# ", StringComparison.Ordinal))
            {
                continue;
            }

            column.Add(line[0] switch
            {
                '#' => Ui.Heading(line.TrimStart('#', ' '), 17),
                '-' => Ui.Text("•  " + line[1..].Trim(), 14.5),
                '|' => Ui.Text(string.Join(" · ", line.Trim('|').Split('|').Select(c => c.Trim()).Where(c => c.Length > 0)), 14, secondary: true),
                _ => Ui.Text(line, 14.5),
            });
        }

        return column;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_text is null)
        {
            _text = await load();
            Rebuild();
        }
    }
}

public sealed class TechnicalPage : SettingsSubPage
{
    protected override string PageTitle => S.Technical;

    protected override View Rows()
    {
        var facts = Facts();
        return Ui.Column(
            14,
            Ui.Rows([.. facts.Select(f => Ui.Row(null, f.Name, null, null, Ui.Text(f.Value, 14, secondary: true)))]),
            Ui.Soft(S.CopyTechnical, async () =>
            {
                var text = new StringBuilder();
                foreach (var (name, value) in facts)
                {
                    text.Append(name).Append(": ").AppendLine(value);
                }

                await Clipboard.Default.SetTextAsync(text.ToString());
                Toast(S.Copied);
            }));
    }

    /// <summary>Versions only. Nothing about players, files or the device's owner.</summary>
    private static List<(string Name, string Value)> Facts() =>
    [
        (S.AppVersion, AppInfo.Current.VersionString),
        (S.BuildNumber, AppInfo.Current.BuildString),
        (S.EngineVersion, EngineInfo.Version),
        (S.FrameVersion, typeof(GoodFrameShell).Assembly.GetName().Version?.ToString(3) ?? "?"),
        (S.PlatformName, $"{DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}"),
        (S.RuntimeVersion, Environment.Version.ToString()),
        .. Host.Content.Installed.Zones.Concat(Host.Content.Installed.Themes).Select(p => (p.Name, p.ContentVersion)),
    ];
}
