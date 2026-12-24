using System.Net;
using Good.Merge.Content;

namespace Good.Merge.Client;

public enum DownloadError
{
    None,
    Offline,

    /// <summary>The player has not allowed downloads over mobile data.</summary>
    CellularNotAllowed,

    /// <summary>The server did not answer properly.</summary>
    Unavailable,

    /// <summary>The file is not what the catalog describes.</summary>
    Damaged,

    NeedsNewerApp,

    /// <summary>It does not fit the installed zone or existing progress.</summary>
    Incompatible,

    StorageLimit,
    DeviceFull,
    Cancelled,
}

public interface INetworkStatus
{
    bool IsOnline { get; }

    /// <summary>True when the only connection is mobile data.</summary>
    bool IsCellular { get; }
}

public sealed record DownloadProgress(string Id, long Received, long Total);

/// <summary>
/// The catalog and explicit downloads. Only metadata is ever fetched without the player asking, and nothing here is needed
/// to play. One download runs at a time.
/// </summary>
public sealed class DownloadService(HttpClient http, Uri catalogUri, string cacheFolder, ContentStore store, JsonFile<DeviceSettings> settings, INetworkStatus network, ReadOnlyMemory<byte> bundledCatalog, TimeProvider? time = null)
{
    private const int MaxCatalogBytes = StrictJson.MaxBytes;
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(24);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private readonly string _cache = Path.Combine(cacheFolder, "catalog.json");
    private CatalogDocument? _catalog;
    private CancellationTokenSource? _cancel;

    /// <summary>Raised when the catalog, a download or its progress changes. May come from any thread.</summary>
    public event EventHandler? Changed;

    /// <summary>The last good catalog: downloaded, or the one that shipped with the app.</summary>
    public CatalogDocument Catalog => _catalog ??= ReadCached() ?? CatalogDocument.Read(bundledCatalog);

    public DownloadProgress? Active { get; private set; }

    /// <summary>The last failed download, until it is retried or dismissed.</summary>
    public (string Id, DownloadError Error)? Failed { get; private set; }

    /// <summary>True after a refresh failed while an older catalog is shown.</summary>
    public bool IsStale { get; private set; }

    public bool IsRefreshDue => settings.Current.DailyRefresh
        && (settings.Current.LastCatalogCheck is not { } last || _time.GetUtcNow() - last >= RefreshInterval || _time.GetUtcNow() < last);

    public bool HasUpdate(CatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var installed = entry is CatalogZone ? store.FindZone(entry.Id) : store.FindTheme(entry.Id);
        return installed is not null && EngineInfo.Compare(entry.ContentVersion, installed.ContentVersion) > 0;
    }

    public async Task<DownloadError> RefreshAsync(CancellationToken cancellationToken = default)
    {
        await _refresh.WaitAsync(cancellationToken);
        try
        {
            var error = network.IsOnline ? await FetchCatalogAsync(cancellationToken) : DownloadError.Offline;
            IsStale = error != DownloadError.None;
            if (!IsStale)
            {
                settings.Update(s => s with { LastCatalogCheck = _time.GetUtcNow() });
            }

            return error;
        }
        finally
        {
            _refresh.Release();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task<DownloadError> InstallAsync(CatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Active is not null)
        {
            return DownloadError.None;
        }

        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        Failed = null;
        Report(new DownloadProgress(entry.Id, 0, entry.SizeBytes));
        var error = Check(entry);
        if (error == DownloadError.None)
        {
            error = await Task.Run(() => DownloadAsync(entry, cancel.Token), CancellationToken.None);
        }

        _cancel = null;
        Failed = error is DownloadError.None or DownloadError.Cancelled ? null : (entry.Id, error);
        Report(null);
        return error;
    }

    public void Cancel() => _cancel?.Cancel();

    public void DismissError()
    {
        Failed = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A catalog picture as a local file, or null when there is none or it cannot be fetched now.</summary>
    public async Task<string?> FetchPreviewAsync(CatalogEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Preview is not { } preview)
        {
            return null;
        }

        var path = Path.Combine(cacheFolder, "previews", preview.Sha256 + ".img");
        if (File.Exists(path))
        {
            return path;
        }

        if (!network.IsOnline || (network.IsCellular && !settings.Current.CellularDownloads) || !IsTrusted(preview.Url))
        {
            return null;
        }

        try
        {
            using var target = new MemoryStream();
            await FetchAsync(new Uri(preview.Url), target, preview.SizeBytes, null, cancellationToken);
            if (target.Length != preview.SizeBytes || PackageWriter.Hash(target.ToArray()) != preview.Sha256)
            {
                return null;
            }

            AtomicFile.Write(path, target.ToArray());
            return path;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Removes catalog pictures and unfinished downloads.</summary>
    public long ClearTemporary()
    {
        var previews = Path.Combine(cacheFolder, "previews");
        var bytes = Active is null ? store.ClearTemporary() : 0;
        if (Directory.Exists(previews))
        {
            bytes += Directory.EnumerateFiles(previews).Sum(f => new FileInfo(f).Length);
            Directory.Delete(previews, recursive: true);
        }

        return bytes;
    }

    private DownloadError Check(CatalogEntry entry)
    {
        if (!network.IsOnline)
        {
            return DownloadError.Offline;
        }

        if (network.IsCellular && !settings.Current.CellularDownloads)
        {
            return DownloadError.CellularNotAllowed;
        }

        if (!entry.IsSupported)
        {
            return DownloadError.NeedsNewerApp;
        }

        if (!IsTrusted(entry.Url))
        {
            return DownloadError.Damaged;
        }

        // An update frees the old version's space only afterwards, so it does not count here.
        return settings.Current.StorageLimit is { } limit && store.UsedBytes + entry.SizeBytes > limit ? DownloadError.StorageLimit : DownloadError.None;
    }

    private bool IsTrusted(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host == catalogUri.Host && uri.Port == catalogUri.Port;

    private async Task<DownloadError> DownloadAsync(CatalogEntry entry, CancellationToken cancellationToken)
    {
        string? path = null;
        try
        {
            path = store.NewStagingFile();
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            await FetchAsync(new Uri(entry.Url), file, entry.SizeBytes, received => Report(new DownloadProgress(entry.Id, received, entry.SizeBytes)), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var expected = new ExpectedArchive(entry.Id, entry.ContentVersion, entry.SizeBytes, entry.Sha256);
            if (entry is CatalogZone)
            {
                store.InstallZone(file, expected);
            }
            else
            {
                store.InstallTheme(file, expected);
            }

            return DownloadError.None;
        }
        catch (OperationCanceledException)
        {
            return cancellationToken.IsCancellationRequested ? DownloadError.Cancelled : DownloadError.Unavailable;
        }
        catch (HttpRequestException)
        {
            return network.IsOnline ? DownloadError.Unavailable : DownloadError.Offline;
        }
        catch (PackageException ex)
        {
            return ex.Error switch
            {
                PackageError.NeedsNewerApp => DownloadError.NeedsNewerApp,
                PackageError.Incompatible => DownloadError.Incompatible,
                PackageError.NoSpace => DownloadError.DeviceFull,
                _ => DownloadError.Damaged,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Network streams wrap their errors in HttpRequestException or HttpIOException; what is left is the disk.
            return ex is HttpIOException ? DownloadError.Unavailable : DownloadError.DeviceFull;
        }
        finally
        {
            if (path is not null)
            {
                File.Delete(path);
            }
        }
    }

    private async Task<DownloadError> FetchCatalogAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var target = new MemoryStream();
            await FetchAsync(catalogUri, target, MaxCatalogBytes, null, cancellationToken);
            var bytes = target.ToArray();
            var catalog = CatalogDocument.Read(bytes);
            AtomicFile.Write(_cache, bytes);
            _catalog = catalog;
            return DownloadError.None;
        }
        catch (PackageException ex)
        {
            return ex.Error == PackageError.NeedsNewerApp ? DownloadError.NeedsNewerApp : DownloadError.Damaged;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
        {
            return DownloadError.Unavailable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DownloadError.Unavailable;
        }
    }

    private async Task FetchAsync(Uri uri, Stream target, long maxBytes, Action<long>? received, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK || (response.RequestMessage?.RequestUri is { } final && (final.Scheme != uri.Scheme || final.Host != uri.Host)))
        {
            throw new HttpRequestException($"Unexpected answer {(int)response.StatusCode}.");
        }

        using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[81920];
        long total = 0;
        while (true)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stall.CancelAfter(TimeSpan.FromSeconds(30));
            var read = await source.ReadAsync(buffer, stall.Token);
            if (read == 0)
            {
                return;
            }

            total += read;
            if (total > maxBytes)
            {
                throw new HttpRequestException("The answer is larger than announced.");
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received?.Invoke(total);
        }
    }

    private CatalogDocument? ReadCached()
    {
        try
        {
            return File.Exists(_cache) ? CatalogDocument.Read(File.ReadAllBytes(_cache)) : null;
        }
        catch (Exception ex) when (ex is PackageException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Report(DownloadProgress? progress)
    {
        Active = progress;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
