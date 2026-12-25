using Good.Merge.App.Infrastructure;
using Good.Merge.Client;
using Good.Merge.Content;
using Good.Merge.Engine;
using Good.Merge.Rendering;

namespace Good.Merge.App.Services;

/// <summary>Everything the pages share: installed content, downloads and the current player's session.</summary>
public sealed class GameHost : INetworkStatus
{
    private const string CatalogUrl = "https://raw.githubusercontent.com/phillipfisher/Good.Merge.Content/main/catalog.json";
    private static readonly Lazy<GameHost> Instance = new(() => new GameHost());
    private readonly string _starter;
    private PlayerSettings? _applied;
    private (ZoneContent Zone, ZoneState State)? _starterPreview;

    private GameHost()
    {
        var root = Path.Combine(FileSystem.Current.AppDataDirectory, "shared");
        Directory.CreateDirectory(root);
        Content = new ContentStore(Path.Combine(root, "content"));
        Device = DeviceFiles.Settings(root);
        using (var archive = Asset("starter.goodmerge"))
        {
            _starter = StarterContent.Ensure(Content, archive);
        }

        using var catalog = Asset("catalog.json");
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GoodMerge");
        Downloads = new DownloadService(http, new Uri(CatalogUrl), Path.Combine(FileSystem.Current.CacheDirectory, "catalog"), Content, Device, this, catalog.ToArray());
        Feedback = new Feedback(PlatformFeedback.CreateAudio(), PlatformFeedback.CreateHaptics());
        Pictures = new Pictures(this);
    }

    /// <summary>Created on first use, off the UI thread, because it may unpack the starter zone.</summary>
    public static GameHost Current => Instance.Value;

    public static GameHost? IfReady => Instance.IsValueCreated ? Instance.Value : null;

    public ContentStore Content { get; }

    public JsonFile<DeviceSettings> Device { get; }

    public DownloadService Downloads { get; }

    public Feedback Feedback { get; }

    public Pictures Pictures { get; }

    public PlayerSession Player { get; private set; } = null!;

    public string PlayerName { get; private set; } = string.Empty;

    /// <summary>The open zone, or null when it could not be opened.</summary>
    public ZoneSession? Zone => Player.Zone;

    public string StarterZoneId => _starter;

    /// <summary>Images of the open zone with the player's theme.</summary>
    public AssetImages? Images { get; private set; }

    /// <summary>Set when the last zone could not be opened at the start of the session.</summary>
    public (string ZoneId, Exception Error)? Problem { get; private set; }

    /// <summary>What the main menu shows: the open zone, or an untouched starter zone before the first start.</summary>
    public (ZoneContent Zone, ZoneState State)? Shown => Zone is { } open ? (open.Zone, open.State) : _starterPreview;

    /// <summary>Raised when the app leaves the screen.</summary>
    public event Action? Leaving;

    public PlayerSettings Settings => Player.Settings.Current;

    public string Locale => (Settings.Language is { } language ? new System.Globalization.CultureInfo(language) : System.Globalization.CultureInfo.CurrentUICulture).Name;

    public bool ReduceMotion => Settings.ReduceMotion || PlatformMotion.IsReduceMotionEnabled();

    public bool IsOnline => Connectivity.Current.NetworkAccess is NetworkAccess.Internet or NetworkAccess.ConstrainedInternet;

    public bool IsCellular => Connectivity.Current.ConnectionProfiles.ToList() is var all && all.Contains(ConnectionProfile.Cellular)
        && !all.Contains(ConnectionProfile.WiFi) && !all.Contains(ConnectionProfile.Ethernet);

    /// <summary>Called when a player was chosen. Slow work happens in the background, but completes before the menu appears.</summary>
    public async Task StartPlayerAsync(string folder, string name)
    {
        var player = await Task.Run(() => new PlayerSession(folder, Content));
        PlayerName = name;
        Player = player;
        Problem = null;
        await MainThread.InvokeOnMainThreadAsync(ApplySettings);
        player.Settings.Changed += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Player == player)
            {
                ApplySettings();
            }
        });

        // First start: show the starter world, but do not create progress before the player starts playing.
        await ReopenAsync();
        _ = Feedback.PrepareAsync();
        if (Downloads.IsRefreshDue)
        {
            _ = Downloads.RefreshAsync();
        }
    }

    /// <summary>Opens the last zone again, or shows the starter zone when there is none, for example after a reset.</summary>
    public async Task ReopenAsync()
    {
        Problem = null;
        if (Player.View.Current.LastZoneId is { } last)
        {
            try
            {
                await OpenZoneAsync(last);
            }
            catch (Exception ex) when (ex is DamagedSaveException or PackageException or IOException or UnauthorizedAccessException or KeyNotFoundException)
            {
                Problem = (last, ex);
            }
        }

        if (Zone is null)
        {
            var zone = await Task.Run(() => Content.LoadZone(_starter));
            _starterPreview = (zone, new ZoneEngine(zone, new SystemRandomSource()).CreateInitialState());
            await UseThemeAsync(zone);
        }
    }

    public void StopPlayer()
    {
        Feedback.Use(null);
        Images?.Dispose();
        Images = null;
    }

    public Task FlushAsync() => Player?.FlushAsync() ?? Task.CompletedTask;

    /// <summary>Opens a zone with the player's theme, starting it if needed.</summary>
    public async Task<ZoneSession> OpenZoneAsync(string zoneId)
    {
        var previous = Zone;
        var session = await Task.Run(() => Player.OpenZoneAsync(zoneId));
        if (session != previous || Images is null)
        {
            await UseThemeAsync(session.Zone);
        }

        Problem = null;
        return session;
    }

    /// <summary>Images of a zone with a theme, or with its original art when the theme is missing or does not fit.</summary>
    public async Task<AssetImages> LoadImagesAsync(ZoneContent zone, string? packId)
    {
        return await Task.Run(() =>
        {
            var original = Content.OpenZone(zone.ZoneId);
            Func<string, byte[]?> themed = _ => null;
            if (packId is not null && Content.FindTheme(packId) is not null)
            {
                try
                {
                    var theme = Content.LoadTheme(packId);
                    if (theme.FindMismatch(zone) is null)
                    {
                        var files = Content.OpenTheme(packId);
                        themed = id => theme.Assets.TryGetValue(id, out var asset) ? files.Read(asset.Path) : null;
                    }
                }
                catch (Exception ex) when (ex is PackageException or IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
            }

            var images = new AssetImages(themed, id => original.Read(zone.Assets[id].Path));
            images.Preload([zone.Layout.BackgroundAssetId, .. zone.Generators.Select(g => g.AssetId), .. zone.Items.Select(i => i.AssetId)]);
            return images;
        });
    }

    /// <summary>Applies a theme choice to a zone. Null is the original art. Gameplay and progress are not touched.</summary>
    public async Task ApplyThemeAsync(string zoneId, string? packId)
    {
        Player.Settings.Update(s => s.WithTheme(zoneId, packId));
        if (Zone is { } session && session.Zone.ZoneId == zoneId)
        {
            await UseThemeAsync(session.Zone);
        }
    }

    public string ThemeName(string zoneId) => Settings.ThemeOf(zoneId) is { } id && Content.FindTheme(id) is { } theme ? theme.Name : S.Original;

    public void OnBackground()
    {
        Feedback.SetForeground(false);
        Leaving?.Invoke();
        _ = SaveQuietlyAsync();
    }

    public void OnForeground()
    {
        Feedback.SetForeground(true);
        if (Player is not null && Downloads.IsRefreshDue)
        {
            _ = Downloads.RefreshAsync();
        }
    }

    private async Task SaveQuietlyAsync()
    {
        try
        {
            await FlushAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Every action was already saved or is held back; the play page shows the problem.
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private async Task UseThemeAsync(ZoneContent zone)
    {
        var old = Images;
        Images = await LoadImagesAsync(zone, Settings.ThemeOf(zone.ZoneId));
        old?.Dispose();
    }

    private void ApplySettings()
    {
        var settings = Settings;
        var look = _applied is null || _applied.Mode != settings.Mode || _applied.HighContrast != settings.HighContrast || _applied.TextSize != settings.TextSize || _applied.Language != settings.Language;
        _applied = settings;
        Feedback.Use(settings);
        if (look)
        {
            S.Culture = settings.Language is { } language ? new System.Globalization.CultureInfo(language) : null;
            Theme.Apply(settings);
        }
    }

    private static MemoryStream Asset(string name)
    {
        using var stream = FileSystem.Current.OpenAppPackageFileAsync(name).GetAwaiter().GetResult();
        var copy = new MemoryStream();
        stream.CopyTo(copy);
        copy.Position = 0;
        return copy;
    }
}
