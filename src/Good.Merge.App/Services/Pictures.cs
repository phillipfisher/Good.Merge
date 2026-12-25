using Good.Merge.Content;
using SkiaSharp;

namespace Good.Merge.App.Services;

/// <summary>Pictures for zone and theme cards. Whole packages are never downloaded just to show a picture.</summary>
public sealed class Pictures(GameHost host)
{
    private readonly Dictionary<string, SKImage> _cache = [];

    public async Task<SKImage?> GetAsync(string id, string version)
    {
        var key = $"{id}-{version}";
        if (_cache.TryGetValue(key, out var known))
        {
            return known;
        }

        var image = await Task.Run(async () =>
        {
            try
            {
                var entry = host.Downloads.Catalog.Zones.Cast<CatalogEntry>().Concat(host.Downloads.Catalog.Themes).FirstOrDefault(e => e.Id == id && e.ContentVersion == version);
                if (entry?.Preview is not null && await host.Downloads.FetchPreviewAsync(entry) is { } path)
                {
                    return SKImage.FromEncodedData(path);
                }

                return await BundledAsync(key) ?? Installed(id);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PackageException or KeyNotFoundException)
            {
                return null;
            }
        });
        if (image is not null)
        {
            _cache[key] = image;
        }

        return image;
    }

    private static async Task<SKImage?> BundledAsync(string key)
    {
        var name = $"previews/{key}.jpg";
        if (!await FileSystem.Current.AppPackageFileExistsAsync(name))
        {
            return null;
        }

        await using var stream = await FileSystem.Current.OpenAppPackageFileAsync(name);
        using var data = SKData.Create(stream);
        return SKImage.FromEncodedData(data);
    }

    private SKImage? Installed(string id)
    {
        if (host.Content.FindTheme(id) is not null)
        {
            var theme = host.Content.LoadTheme(id);
            return SKImage.FromEncodedData(host.Content.OpenTheme(id).Read(theme.Manifest.Preview));
        }

        if (host.Content.FindZone(id) is not null)
        {
            var zone = host.Content.LoadZone(id);
            return SKImage.FromEncodedData(host.Content.OpenZone(id).Read(zone.Assets[zone.Zone.ThumbnailAssetId].Path));
        }

        return null;
    }
}
