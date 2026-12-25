using SkiaSharp;

namespace Good.Merge.Rendering;

/// <summary>
/// Decoded images of one zone with one theme. A theme image that cannot be read falls back to the original, so a damaged
/// theme can never hide an item.
/// </summary>
/// <param name="theme">Reads the theme's file for an asset ID, or returns null when the theme does not replace it.</param>
/// <param name="original">Reads the zone's own file.</param>
public sealed class AssetImages(Func<string, byte[]?> theme, Func<string, byte[]> original) : IDisposable
{
    private readonly Dictionary<string, (SKBitmap Bitmap, SKImage Image)?> _images = [];
    private readonly Lock _gate = new();
    private bool _disposed;

    /// <summary>The image, or null when it is unreadable. Decodes on first use.</summary>
    public SKImage? Get(string assetId) => Load(assetId)?.Image;

    /// <summary>Decodes ahead of time, on a background thread.</summary>
    public void Preload(IEnumerable<string> assetIds)
    {
        foreach (var id in assetIds)
        {
            Load(id);
        }
    }

    /// <summary>Opacity at a point given as fractions of the image's size, from 0 to 255.</summary>
    public byte AlphaAt(string assetId, double x, double y)
    {
        if (x is < 0 or >= 1 || y is < 0 or >= 1)
        {
            return 0;
        }

        lock (_gate)
        {
            return !_disposed && Load(assetId) is { } image ? image.Bitmap.GetPixel((int)(x * image.Bitmap.Width), (int)(y * image.Bitmap.Height)).Alpha : (byte)0;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var image in _images.Values.OfType<(SKBitmap Bitmap, SKImage Image)>())
            {
                image.Image.Dispose();
                image.Bitmap.Dispose();
            }

            _images.Clear();
        }
    }

    private (SKBitmap Bitmap, SKImage Image)? Load(string assetId)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return null;
            }

            if (!_images.TryGetValue(assetId, out var image))
            {
                image = Decode(() => theme(assetId)) ?? Decode(() => original(assetId));
                _images.Add(assetId, image);
            }

            return image;
        }
    }

    private static (SKBitmap Bitmap, SKImage Image)? Decode(Func<byte[]?> read)
    {
        try
        {
            if (read() is not { } data || SKBitmap.Decode(data) is not { } bitmap)
            {
                return null;
            }

            // Immutable pixels are shared with the image instead of copied.
            bitmap.SetImmutable();
            return (bitmap, SKImage.FromBitmap(bitmap));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or KeyNotFoundException or ArgumentException)
        {
            return null;
        }
    }
}
