using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Good.Merge.Client;
using Good.Merge.Content;

namespace Good.Merge.Tests;

public sealed class DownloadTests : IDisposable
{
    private const string Origin = "https://content.test/";
    private readonly string _root = Directory.CreateTempSubdirectory("goodmerge").FullName;
    private readonly Server _server = new();
    private readonly Network _network = new();
    private readonly ContentStore _store;
    private readonly JsonFile<DeviceSettings> _settings;
    private readonly DownloadService _downloads;
    private readonly byte[] _catalog;

    public DownloadTests()
    {
        _store = new ContentStore(Path.Combine(_root, "content"));
        _settings = DeviceFiles.Settings(_root);
        _catalog = Publish();
        _downloads = Create();
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task A_theme_is_downloaded_verified_and_installed_only_when_asked()
    {
        Assert.Equal(DownloadError.None, await _downloads.RefreshAsync());
        Assert.Equal(1, _server.Requests);
        Assert.Empty(_store.Installed.Zones);
        Assert.Equal(DownloadError.Incompatible, await _downloads.InstallAsync(_downloads.Catalog.Themes[0]));
        Assert.Equal(DownloadError.None, await _downloads.InstallAsync(_downloads.Catalog.Zones[0]));
        Assert.Equal(DownloadError.None, await _downloads.InstallAsync(_downloads.Catalog.Themes[0]));
        Assert.Single(_store.Installed.Themes);
        Assert.Null(_downloads.Active);
        Assert.Null(_downloads.Failed);
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "content", "staging")));
    }

    [Fact]
    public async Task Failures_are_told_apart_and_install_nothing()
    {
        var zone = _downloads.Catalog.Zones[0];
        _network.IsOnline = false;
        Assert.Equal(DownloadError.Offline, await _downloads.InstallAsync(zone));
        Assert.Equal((zone.Id, DownloadError.Offline), _downloads.Failed);
        _network.IsOnline = true;
        _network.IsCellular = true;
        Assert.Equal(DownloadError.CellularNotAllowed, await _downloads.InstallAsync(zone));
        _settings.Update(s => s with { CellularDownloads = true, StorageLimit = 100 });
        Assert.Equal(DownloadError.StorageLimit, await _downloads.InstallAsync(zone));
        _settings.Update(s => s with { StorageLimit = null });
        Assert.Equal(DownloadError.NeedsNewerApp, await _downloads.InstallAsync(zone with { MinimumEngineVersion = "99.0.0" }));
        Assert.Equal(DownloadError.Damaged, await _downloads.InstallAsync(zone with { Url = "https://elsewhere.test/zone" }));
        Assert.Equal(DownloadError.Damaged, await _downloads.InstallAsync(zone with { Sha256 = new string('0', 64) }));
        Assert.Equal(DownloadError.Unavailable, await _downloads.InstallAsync(zone with { Url = Origin + "missing" }));
        Assert.Equal(DownloadError.Unavailable, await _downloads.InstallAsync(zone with { SizeBytes = 10 }));
        _server.Files["/half"] = _server.Files["/zone"][..500];
        Assert.Equal(DownloadError.Damaged, await _downloads.InstallAsync(zone with { Url = Origin + "half" }));
        Assert.Empty(_store.Installed.Zones);
        Assert.Equal(DownloadError.None, await _downloads.InstallAsync(zone));
        Assert.Null(_downloads.Failed);
    }

    [Fact]
    public async Task A_download_can_be_cancelled()
    {
        _server.Hold = new TaskCompletionSource();
        var install = _downloads.InstallAsync(_downloads.Catalog.Zones[0]);
        Assert.NotNull(_downloads.Active);
        _downloads.Cancel();
        Assert.Equal(DownloadError.Cancelled, await install);
        Assert.Null(_downloads.Failed);
        Assert.Empty(_store.Installed.Zones);
    }

    [Fact]
    public async Task A_failed_refresh_keeps_the_last_good_catalog()
    {
        await _downloads.RefreshAsync();
        _server.Files["/catalog.json"] = Encoding.UTF8.GetBytes("{\"formatVersion\":1}");
        var later = Create();
        Assert.Equal(DownloadError.Damaged, await later.RefreshAsync());
        Assert.True(later.IsStale);
        Assert.Single(later.Catalog.Themes);
        File.WriteAllText(Path.Combine(_root, "cache", "catalog.json"), "broken");
        Assert.Single(Create().Catalog.Zones);
    }

    [Fact]
    public async Task The_daily_check_is_due_once_a_day_and_can_be_turned_off()
    {
        Assert.True(_downloads.IsRefreshDue);
        await _downloads.RefreshAsync();
        Assert.False(_downloads.IsRefreshDue);
        _settings.Update(s => s with { LastCatalogCheck = DateTimeOffset.UtcNow.AddHours(-25) });
        Assert.True(_downloads.IsRefreshDue);
        _settings.Update(s => s with { DailyRefresh = false });
        Assert.False(_downloads.IsRefreshDue);
    }

    [Fact]
    public async Task Previews_are_verified_and_cached()
    {
        var entry = _downloads.Catalog.Zones[0] with { Preview = Preview("/picture", 2000) };
        var path = await _downloads.FetchPreviewAsync(entry);
        Assert.True(File.Exists(path));
        var requests = _server.Requests;
        Assert.Equal(path, await _downloads.FetchPreviewAsync(entry));
        Assert.Equal(requests, _server.Requests);
        Assert.Null(await _downloads.FetchPreviewAsync(entry with { Preview = entry.Preview! with { Sha256 = new string('1', 64) } }));
        Assert.Equal(2000, _downloads.ClearTemporary());
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void The_library_shows_progress_requirements_and_kept_saves()
    {
        const string First = "11111111-1111-4111-8111-111111111111", Second = "33333333-3333-4333-8333-333333333333";
        var zone = _downloads.Catalog.Zones[0];
        var catalog = new CatalogDocument(1, [zone with { ZoneId = Second, Name = "Second", Prerequisites = [First] }, zone], []);
        var cards = ZoneLibrary.Build(catalog, _store.Installed, new Dictionary<string, SaveHeader>());
        Assert.Equal([First, Second], cards.Select(c => c.ZoneId));
        Assert.Equal((false, true), (cards[0].IsLocked, cards[1].IsLocked));
        Assert.Equal(["Fixture zone"], cards[1].MissingZones);
        var done = new SaveHeader(2, "1.0.0", string.Empty, 6, 6, default);
        cards = ZoneLibrary.Build(catalog, _store.Installed, new Dictionary<string, SaveHeader> { [First] = done });
        Assert.Equal((ZoneProgress.Completed, null), (cards[0].Progress, cards[0].Installed));
        Assert.False(cards[1].IsLocked);
    }

    private DownloadService Create() => new(new HttpClient(_server), new Uri(Origin + "catalog.json"), Path.Combine(_root, "cache"), _store, _settings, _network, _catalog);

    private CatalogPreview Preview(string path, int size)
    {
        _server.Files[path] = new byte[size];
        return new CatalogPreview(Origin[..^1] + path, size, PackageWriter.Hash(new byte[size]), 10, 10);
    }

    private byte[] Publish()
    {
        var zone = TestContent.Pack(TestContent.Files("minimal-zone")).ToArray();
        var theme = TestContent.Pack(TestContent.Files("minimal-theme")).ToArray();
        var catalog = JsonNode.Parse(File.ReadAllBytes(TestContent.Example("catalog/catalog.json")))!;
        foreach (var (list, path, data) in new[] { ("zones", "/zone", zone), ("themes", "/theme", theme) })
        {
            _server.Files[path] = data;
            catalog[list]![0]!["url"] = Origin[..^1] + path;
            catalog[list]![0]!["sizeBytes"] = data.Length;
            catalog[list]![0]!["sha256"] = PackageWriter.Hash(data);
        }

        return _server.Files["/catalog.json"] = Encoding.UTF8.GetBytes(catalog.ToJsonString());
    }

    private sealed class Network : INetworkStatus
    {
        public bool IsOnline { get; set; } = true;

        public bool IsCellular { get; set; }
    }

    private sealed class Server : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Files { get; } = [];

        public TaskCompletionSource? Hold { get; set; }

        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            if (Hold is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken);
            }

            return Files.TryGetValue(request.RequestUri!.AbsolutePath, out var data)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data), RequestMessage = request }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request };
        }
    }
}
