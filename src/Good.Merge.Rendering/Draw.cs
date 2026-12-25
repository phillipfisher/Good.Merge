using SkiaSharp;

namespace Good.Merge.Rendering;

/// <summary>Small drawing helpers shared by the scenes.</summary>
internal static class Draw
{
    public static readonly SKSamplingOptions Smooth = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);

    /// <summary>Grows slightly past its final size and settles.</summary>
    public static double Pop(double t) => t >= 1 ? 1 : 1 + (2.2 * Math.Pow(t - 1, 3)) + (1.2 * Math.Pow(t - 1, 2));

    /// <summary>Fits an image into a rectangle without stretching it.</summary>
    public static void Image(SKCanvas canvas, SKImage? image, SKRect target, float opacity = 1)
    {
        if (image is null)
        {
            return;
        }

        var scale = Math.Min(target.Width / image.Width, target.Height / image.Height);
        var fitted = SKRect.Create(target.MidX - (image.Width * scale / 2), target.MidY - (image.Height * scale / 2), image.Width * scale, image.Height * scale);
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha((byte)(Math.Clamp(opacity, 0, 1) * 255)) };
        canvas.DrawImage(image, fitted, Smooth, paint);
    }

    public static SKPaint Fill(SKColor color) => new() { Color = color, IsAntialias = true };

    public static SKPaint Stroke(SKColor color, float width) => new() { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    public static SKPath Polygon(params ReadOnlySpan<SKPoint> points)
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(points[0]);
        foreach (var point in points[1..])
        {
            builder.LineTo(point);
        }

        builder.Close();
        return builder.Detach();
    }

    /// <summary>A round marker with a plus, check or cross drawn as lines, so it needs no font.</summary>
    public static void Badge(SKCanvas canvas, SKPoint center, float radius, char symbol, SKColor fill, SKColor ink)
    {
        using var background = Fill(fill);
        using var line = Stroke(ink, radius * 0.2f);
        canvas.DrawCircle(center, radius, background);
        canvas.DrawCircle(center, radius, line);
        var r = radius * 0.42f;
        switch (symbol)
        {
            case '+':
                canvas.DrawLine(center.X - r, center.Y, center.X + r, center.Y, line);
                canvas.DrawLine(center.X, center.Y - r, center.X, center.Y + r, line);
                break;
            case 'v':
                canvas.DrawLine(center.X - r, center.Y, center.X - (r * 0.2f), center.Y + (r * 0.75f), line);
                canvas.DrawLine(center.X - (r * 0.2f), center.Y + (r * 0.75f), center.X + r, center.Y - (r * 0.7f), line);
                break;
            default:
                canvas.DrawLine(center.X - (r * 0.75f), center.Y - (r * 0.75f), center.X + (r * 0.75f), center.Y + (r * 0.75f), line);
                canvas.DrawLine(center.X - (r * 0.75f), center.Y + (r * 0.75f), center.X + (r * 0.75f), center.Y - (r * 0.75f), line);
                break;
        }
    }
}
