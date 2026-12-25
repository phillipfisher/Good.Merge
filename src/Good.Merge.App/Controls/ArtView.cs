using Good.Merge.App.Services;
using Good.Merge.Rendering;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace Good.Merge.App.Controls;

/// <summary>Art of the open zone in the player's theme. Decorative: the text next to it carries the name.</summary>
public sealed class ArtView : SKCanvasView
{
    private readonly string _assetId;
    private readonly AssetImages? _images;

    public ArtView(string assetId, double size, AssetImages? images = null)
    {
        _assetId = assetId;
        _images = images;
        HeightRequest = size;
        WidthRequest = size;
        HorizontalOptions = LayoutOptions.Center;
        VerticalOptions = LayoutOptions.Center;
        InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(this, false);
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        if ((_images ?? GameHost.Current.Images)?.Get(_assetId) is not { } image)
        {
            return;
        }

        var scale = Math.Min((float)e.Info.Width / image.Width, (float)e.Info.Height / image.Height);
        var target = SKRect.Create((e.Info.Width - (image.Width * scale)) / 2, (e.Info.Height - (image.Height * scale)) / 2, image.Width * scale, image.Height * scale);
        canvas.DrawImage(image, target, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }
}

/// <summary>A picture that fills its space, cropped evenly, with rounded top corners when asked.</summary>
public sealed class PictureView : SKCanvasView
{
    private SKImage? _image;

    /// <param name="height">A fixed height for small pictures. Without it the height follows the width.</param>
    public PictureView(string id, string version, double? height = null)
    {
        HeightRequest = height ?? 230;
        if (height is null)
        {
            SizeChanged += (_, _) => HeightRequest = Math.Clamp(Math.Round(Width * 0.63), 120, 340);
        }

        InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(this, false);
        _ = LoadAsync(id, version);
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(Infrastructure.Theme.Resolve(Infrastructure.Theme.World).ToSKColor());
        if (_image is not { } image)
        {
            return;
        }

        var scale = Math.Max((float)e.Info.Width / image.Width, (float)e.Info.Height / image.Height);
        var target = SKRect.Create((e.Info.Width - (image.Width * scale)) / 2, (e.Info.Height - (image.Height * scale)) / 2, image.Width * scale, image.Height * scale);
        canvas.DrawImage(image, target, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    private async Task LoadAsync(string id, string version)
    {
        _image = await GameHost.Current.Pictures.GetAsync(id, version);
        InvalidateSurface();
    }
}
