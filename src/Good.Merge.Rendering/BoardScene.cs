using System.Globalization;
using Good.Merge.Engine;
using SkiaSharp;

namespace Good.Merge.Rendering;

/// <summary>
/// Where every cell of a board of any size goes. Cells are always square and the whole board is always visible. The board
/// starts at the top, so it stays in place when a notice below it appears or goes away.
/// </summary>
public readonly record struct BoardLayout(float X, float Y, float Cell, float Gap, float Padding, int Columns, int Rows)
{
    public SKRect Bounds => SKRect.Create(X, Y, (Padding * 2) + (Columns * Cell) + ((Columns - 1) * Gap), (Padding * 2) + (Rows * Cell) + ((Rows - 1) * Gap));

    public static BoardLayout Fit(double width, double height, int columns, int rows)
    {
        // The frame shrinks with the board so that small screens keep their space for the cells.
        var unit = Math.Min(width / columns, height / rows);
        var padding = Math.Clamp(unit * 0.13, 3, 12);
        var gap = Math.Clamp(unit * 0.08, 2, 8);
        var cell = Math.Max(1, Math.Floor(Math.Min((width - (2 * padding) - ((columns - 1) * gap)) / columns, (height - (2 * padding) - ((rows - 1) * gap)) / rows)));
        var size = new BoardLayout(0, 0, (float)cell, (float)gap, (float)padding, columns, rows).Bounds;
        return new BoardLayout((float)((width - size.Width) / 2), 0, (float)cell, (float)gap, (float)padding, columns, rows);
    }

    public SKRect CellRect(int x, int y) => SKRect.Create(X + Padding + (x * (Cell + Gap)), Y + Padding + (y * (Cell + Gap)), Cell, Cell);

    /// <summary>The cell at a point. Gaps belong to the nearest cell so that a finger never falls between two.</summary>
    public Cell? CellAt(double x, double y)
    {
        if (!Bounds.Contains((float)x, (float)y))
        {
            return null;
        }

        var step = Cell + Gap;
        return new Cell(
            Math.Clamp((int)((x - X - Padding + (Gap / 2)) / step), 0, Columns - 1),
            Math.Clamp((int)((y - Y - Padding + (Gap / 2)) / step), 0, Rows - 1));
    }
}

public sealed record BoardDrag(string InstanceId, double X, double Y, Cell? Target, bool IsValid);

/// <summary>Draws the merge board and its short animations. It knows nothing about input or rules.</summary>
public sealed class BoardScene(ZoneContent zone)
{
    private const double GenerateTime = 0.28;
    private const double MergeTime = 0.34;
    private const double MoveTime = 0.16;
    private readonly List<Effect> _effects = [];

    private enum EffectKind
    {
        Appear,
        Merge,
        Slide,
        Vanish,
        Refuse,
    }

    public AssetImages? Images { get; set; }

    public ZoneState? State { get; set; }

    public ScenePalette Palette { get; set; } = ScenePalette.Light;

    public BoardLayout Layout { get; private set; }

    public string? Selected { get; set; }

    /// <summary>The cell the keyboard is on, or null while the pointer is used.</summary>
    public Cell? Focus { get; set; }

    public IReadOnlyCollection<string> Hints { get; set; } = [];

    public BoardDrag? Drag { get; set; }

    public bool ShowTiers { get; set; }

    /// <summary>Extra shapes besides color for players who asked for them.</summary>
    public bool ShowIndicators { get; set; }

    public bool ReduceMotion { get; set; }

    /// <summary>Turns committed events into animations. Purely cosmetic: the state is already final.</summary>
    public void Play(IReadOnlyList<GameEvent> events, double now, string? dropped = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (ReduceMotion)
        {
            return;
        }

        foreach (var e in events)
        {
            switch (e)
            {
                case ItemGenerated g when State?.Board.Find(g.GeneratorInstanceId) is { } source:
                    _effects.Add(new Effect(EffectKind.Appear, g.Item.InstanceId, new Cell(source.X, source.Y), now, GenerateTime, null));
                    break;
                case ItemsMerged m:
                    _effects.Add(new Effect(EffectKind.Merge, m.Result.InstanceId, new Cell(m.Result.X, m.Result.Y), now, MergeTime, null));
                    break;
                case ItemMoved m when m.InstanceId != dropped:
                    _effects.Add(new Effect(EffectKind.Slide, m.InstanceId, m.From, now, MoveTime, null));
                    break;
            }
        }
    }

    /// <summary>Lets removed items fade out where they were.</summary>
    public void PlayRemovals(IReadOnlyList<GameEvent> events, ZoneState before, double now)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(before);
        if (ReduceMotion)
        {
            return;
        }

        foreach (var removed in events.OfType<ItemRemoved>())
        {
            if (before.Board.Find(removed.InstanceId) is { } place)
            {
                _effects.Add(new Effect(EffectKind.Vanish, removed.InstanceId, new Cell(place.X, place.Y), now, 0.2, removed.ItemId));
            }
        }
    }

    /// <summary>A short shake for something that is not possible.</summary>
    public void Refuse(string instanceId, double now)
    {
        if (!ReduceMotion)
        {
            _effects.Add(new Effect(EffectKind.Refuse, instanceId, new Cell(0, 0), now, 0.3, null));
        }
    }

    /// <summary>Draws one frame in logical units. True when another frame is needed soon.</summary>
    public bool Render(SKCanvas canvas, double width, double height, double now)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (State is not { } state)
        {
            return false;
        }

        _effects.RemoveAll(e => now - e.Start >= e.Duration);
        var board = state.Board;
        var layout = Layout = BoardLayout.Fit(width, height, board.Width, board.Height);
        DrawFrame(canvas, layout);
        for (var y = 0; y < board.Height; y++)
        {
            for (var x = 0; x < board.Width; x++)
            {
                DrawCell(canvas, layout.CellRect(x, y), board, x, y);
            }
        }

        foreach (var placement in board.Placements.Where(p => p.InstanceId != Drag?.InstanceId))
        {
            DrawPlacement(canvas, layout, placement, now);
        }

        foreach (var effect in _effects.Where(e => e.Kind == EffectKind.Vanish))
        {
            var t = (float)((now - effect.Start) / effect.Duration);
            Draw.Image(canvas, Images?.Get(zone.ItemsById[effect.ItemId!].AssetId), Scale(Art(layout.CellRect(effect.From.X, effect.From.Y)), 1 - (t * 0.5f)), 1 - t);
        }

        DrawDrag(canvas, layout, board);
        return _effects.Count > 0;
    }

    private static SKRect Art(SKRect cell)
    {
        cell.Inflate(-cell.Width * 0.06f, -cell.Height * 0.06f);
        return cell;
    }

    private static SKRect Scale(SKRect rect, float scale) => SKRect.Create(rect.MidX - (rect.Width * scale / 2), rect.MidY - (rect.Height * scale / 2), rect.Width * scale, rect.Height * scale);

    private static float Radius(SKRect cell) => Math.Max(3, cell.Width * 0.14f);

    private void DrawFrame(SKCanvas canvas, BoardLayout layout)
    {
        using var frame = Draw.Fill(Palette.Frame);
        using var edge = Draw.Stroke(Palette.FrameEdge, 1);
        var radius = layout.Padding + (layout.Cell * 0.14f);
        canvas.DrawRoundRect(layout.Bounds, radius, radius, frame);
        canvas.DrawRoundRect(layout.Bounds, radius, radius, edge);
    }

    private void DrawCell(SKCanvas canvas, SKRect rect, BoardState board, int x, int y)
    {
        var r = Radius(rect);
        if (!board.IsOpen(x, y))
        {
            using var closed = Draw.Fill(Palette.Frame);
            using var mark = Draw.Stroke(Palette.FrameEdge, Math.Max(1.5f, rect.Width * 0.03f));
            canvas.DrawRoundRect(rect, r, r, closed);
            canvas.DrawRoundRect(rect, r, r, mark);
            var d = rect.Width * 0.28f;
            canvas.DrawLine(rect.Left + d, rect.Top + d, rect.Right - d, rect.Bottom - d, mark);
            canvas.DrawLine(rect.Left + d, rect.Bottom - d, rect.Right - d, rect.Top + d, mark);
            return;
        }

        var placement = board.At(x, y);
        var selected = placement is not null && placement.InstanceId == Selected;
        using var tile = Draw.Fill(selected ? Palette.SelectedTile : placement?.IsGenerator == true ? Palette.GeneratorTile : (x + y) % 2 == 0 ? Palette.Tile : Palette.TileAlternate);
        canvas.DrawRoundRect(rect, r, r, tile);
        if (selected)
        {
            Outline(canvas, rect, Palette.Selection, 0.055f, r);
        }
        else if (placement is not null && Hints.Contains(placement.InstanceId))
        {
            Outline(canvas, rect, Palette.Hint, 0.04f, r);
        }

        if (Focus == new Cell(x, y))
        {
            using var ring = Draw.Stroke(Palette.Ink, Math.Max(2, rect.Width * 0.04f));
            using var dash = SKPathEffect.CreateDash([rect.Width * 0.12f, rect.Width * 0.08f], 0);
            ring.PathEffect = dash;
            var outer = rect;
            outer.Inflate(1, 1);
            canvas.DrawRoundRect(outer, r, r, ring);
        }
    }

    private static void Outline(SKCanvas canvas, SKRect rect, SKColor color, float width, float radius)
    {
        using var line = Draw.Stroke(color, Math.Max(2, rect.Width * width));
        rect.Inflate(-line.StrokeWidth / 2, -line.StrokeWidth / 2);
        canvas.DrawRoundRect(rect, radius, radius, line);
    }

    private void DrawPlacement(SKCanvas canvas, BoardLayout layout, Placement placement, double now)
    {
        var cell = layout.CellRect(placement.X, placement.Y);
        var rect = Art(cell);
        var opacity = 1f;
        foreach (var effect in _effects.Where(e => e.InstanceId == placement.InstanceId))
        {
            var t = (now - effect.Start) / effect.Duration;
            var from = Art(layout.CellRect(effect.From.X, effect.From.Y));
            switch (effect.Kind)
            {
                case EffectKind.Appear:
                    rect = Scale(Between(from, rect, Draw.Ease(t)), (float)(0.4 + (0.6 * Draw.Ease(t))));
                    opacity = (float)Math.Min(1, t * 4);
                    break;
                case EffectKind.Slide:
                    rect = Between(from, rect, Draw.Ease(t));
                    break;
                case EffectKind.Merge:
                    using (var glow = Draw.Stroke(Palette.Selection.WithAlpha((byte)(200 * (1 - t))), cell.Width * 0.05f))
                    {
                        canvas.DrawCircle(cell.MidX, cell.MidY, (float)(cell.Width * (0.3 + (0.35 * Draw.Ease(t)))), glow);
                    }

                    rect = Scale(rect, (float)Math.Max(0.1, Draw.Pop(t)));
                    break;
                case EffectKind.Refuse:
                    rect.Offset((float)(Math.Sin(t * Math.Tau * 3) * cell.Width * 0.06 * (1 - t)), 0);
                    break;
            }
        }

        Draw.Image(canvas, Images?.Get(AssetOf(placement)), rect, opacity);
        DrawMarks(canvas, cell, placement);
    }

    private static SKRect Between(SKRect a, SKRect b, double t) =>
        SKRect.Create((float)(a.Left + ((b.Left - a.Left) * t)), (float)(a.Top + ((b.Top - a.Top) * t)), b.Width, b.Height);

    private string AssetOf(Placement placement) => placement.IsGenerator ? zone.GeneratorsById[placement.GeneratorId!].AssetId : zone.ItemsById[placement.ItemId!].AssetId;

    private void DrawMarks(SKCanvas canvas, SKRect cell, Placement placement)
    {
        var s = cell.Width;
        if (placement.IsGenerator)
        {
            // A small four-pointed star tells generators from items without relying on the tile color.
            var c = new SKPoint(cell.Right - (s * 0.13f), cell.Top + (s * 0.14f));
            var r = s * (ShowIndicators ? 0.13f : 0.08f);
            var i = r * 0.3f;
            using var star = Draw.Polygon(new(c.X, c.Y - r), new(c.X + i, c.Y - i), new(c.X + r, c.Y), new(c.X + i, c.Y + i), new(c.X, c.Y + r), new(c.X - i, c.Y + i), new(c.X - r, c.Y), new(c.X - i, c.Y - i));
            using var ink = Draw.Fill(Palette.Ink);
            canvas.DrawPath(star, ink);
            return;
        }

        if (Hints.Contains(placement.InstanceId))
        {
            Draw.Badge(canvas, new SKPoint(cell.Left + (s * 0.17f), cell.Top + (s * 0.17f)), s * (ShowIndicators ? 0.15f : 0.12f), '+', Palette.Paper, Palette.Hint);
        }
        else if (ShowIndicators && placement.InstanceId == Selected)
        {
            Draw.Badge(canvas, new SKPoint(cell.Left + (s * 0.17f), cell.Top + (s * 0.17f)), s * 0.15f, 'v', Palette.Paper, Palette.Selection);
        }

        if (ShowTiers)
        {
            var text = zone.ItemsById[placement.ItemId!].Tier.ToString(CultureInfo.InvariantCulture);
            using var font = new SKFont(SKTypeface.Default, s * 0.24f) { Embolden = true };
            using var paper = Draw.Fill(Palette.Paper);
            using var ink = Draw.Fill(Palette.Ink);
            var width = Math.Max(s * 0.28f, font.MeasureText(text) + (s * 0.14f));
            var box = SKRect.Create(cell.Right - width - (s * 0.04f), cell.Bottom - (s * 0.32f), width, s * 0.28f);
            canvas.DrawRoundRect(box, s * 0.08f, s * 0.08f, paper);
            canvas.DrawText(text, box.MidX, box.Bottom - (s * 0.055f), SKTextAlign.Center, font, ink);
        }
    }

    private void DrawDrag(SKCanvas canvas, BoardLayout layout, BoardState board)
    {
        if (Drag is not { } drag || board.Find(drag.InstanceId) is not { } placement)
        {
            return;
        }

        if (drag.Target is { } target && (target.X != placement.X || target.Y != placement.Y))
        {
            var rect = layout.CellRect(target.X, target.Y);
            Outline(canvas, rect, drag.IsValid ? Palette.Good : Palette.Bad, 0.06f, Radius(rect));
            Draw.Badge(canvas, new SKPoint(rect.Right - (rect.Width * 0.17f), rect.Top + (rect.Width * 0.17f)), rect.Width * 0.14f, drag.IsValid ? 'v' : 'x', Palette.Paper, drag.IsValid ? Palette.Good : Palette.Bad);
        }

        // Lifted a little above the finger so that the item stays visible.
        var size = layout.Cell * 1.12f;
        var art = SKRect.Create((float)drag.X - (size / 2), (float)drag.Y - (size * 0.62f), size, size);
        using var shadow = Draw.Fill(SKColors.Black.WithAlpha(40));
        canvas.DrawOval(new SKRect(art.Left + (size * 0.2f), art.Bottom - (size * 0.12f), art.Right - (size * 0.2f), art.Bottom + (size * 0.04f)), shadow);
        Draw.Image(canvas, Images?.Get(AssetOf(placement)), art);
    }

    private sealed record Effect(EffectKind Kind, string InstanceId, Cell From, double Start, double Duration, string? ItemId);
}
