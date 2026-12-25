using SkiaSharp;

namespace Good.Merge.Rendering;

/// <summary>Leaves and petals that fall once behind a completion message.</summary>
public sealed class Celebration(int seed)
{
    public const double Duration = 3.2;
    private static readonly SKColor[] Colors = [SKColor.Parse("#E7B65C"), SKColor.Parse("#E48AA0"), SKColor.Parse("#7FB07F"), SKColor.Parse("#F3D8A0"), SKColor.Parse("#A7C99A")];

    /// <summary>True while anything is still falling.</summary>
    public bool Render(SKCanvas canvas, double width, double height, double elapsed)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        var random = new Random(seed);
        using var paint = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 70; i++)
        {
            var start = random.NextDouble() * 1.1;
            var x = random.NextDouble() * width;
            var sway = random.NextDouble() * Math.Tau;
            var size = 5 + (random.NextDouble() * 7);
            var color = Colors[random.Next(Colors.Length)];
            var t = (elapsed - start) / (Duration - 1.1);
            if (t is < 0 or > 1)
            {
                continue;
            }

            paint.Color = color.WithAlpha((byte)(255 * Math.Min(1, (1 - t) * 3)));
            canvas.Save();
            canvas.Translate((float)(x + (Math.Sin(sway + (t * 5)) * 24)), (float)((t * (height + 40)) - 20));
            canvas.RotateRadians((float)(sway + (t * 6)));
            canvas.DrawOval(0, 0, (float)size, (float)(size * 0.5), paint);
            canvas.Restore();
        }

        return elapsed < Duration;
    }
}
