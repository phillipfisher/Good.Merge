using Good.Merge.Engine;
using SkiaSharp;

namespace Good.Merge.Rendering;

/// <summary>Converts between grid cells and the isometric picture. World units are the authored logical pixels.</summary>
public readonly record struct IsoProjection(int TileWidth, int TileHeight)
{
    public SKPoint ToWorld(double gridX, double gridY) => new((float)((gridX - gridY) * TileWidth / 2), (float)((gridX + gridY) * TileHeight / 2));

    public (double X, double Y) ToGrid(double worldX, double worldY)
    {
        var a = worldX / (TileWidth / 2.0);
        var b = worldY / (TileHeight / 2.0);
        return ((a + b) / 2, (b - a) / 2);
    }
}

/// <summary>The visible part of the world. Center is in world units; Zoom is screen units per world unit.</summary>
public sealed class WorldCamera
{
    private const double MaxZoom = 1.6;
    private SKRect _world;
    private double _width;
    private double _height;

    public double X { get; private set; }

    public double Y { get; private set; }

    public double Zoom { get; private set; } = 1;

    public double FitZoom { get; private set; } = 1;

    public bool IsFitted { get; private set; } = true;

    /// <summary>Call when the view or world changes. A camera that shows everything keeps showing everything.</summary>
    public void SetView(SKRect world, double width, double height)
    {
        if (world == _world && width == _width && height == _height)
        {
            return;
        }

        _world = world;
        _width = width;
        _height = height;
        FitZoom = Math.Max(0.01, Math.Min(width / world.Width, height / world.Height));
        if (IsFitted)
        {
            Reset();
        }
        else
        {
            Clamp();
        }
    }

    public void Reset()
    {
        IsFitted = true;
        Zoom = FitZoom;
        X = _world.MidX;
        Y = _world.MidY;
    }

    public void Restore(double x, double y, double zoom)
    {
        if (double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(zoom) && zoom > 0)
        {
            (X, Y, Zoom, IsFitted) = (x, y, zoom, false);
            Clamp();
        }
    }

    public void Pan(double dx, double dy)
    {
        X -= dx / Zoom;
        Y -= dy / Zoom;
        IsFitted = false;
        Clamp();
    }

    /// <summary>Zooms while keeping the world point under the given screen point in place.</summary>
    public void ZoomBy(double factor, double screenX, double screenY)
    {
        var (wx, wy) = ToWorld(screenX, screenY);
        IsFitted = false;
        Zoom = Math.Clamp(Zoom * factor, FitZoom, Math.Max(FitZoom, MaxZoom));
        X = wx - ((screenX - (_width / 2)) / Zoom);
        Y = wy - ((screenY - (_height / 2)) / Zoom);
        Clamp();
    }

    /// <summary>Moves just far enough that a world point is comfortably visible.</summary>
    public void Reveal(SKPoint world, double margin = 60)
    {
        if (_width <= 0)
        {
            // Not shown yet. The first view shows the whole world, so the point will be visible.
            return;
        }

        var (sx, sy) = ToScreen(world.X, world.Y);
        var dx = Math.Clamp(sx, Math.Min(margin, _width / 2), Math.Max(_width - margin, _width / 2)) - sx;
        var dy = Math.Clamp(sy, Math.Min(margin, _height / 2), Math.Max(_height - margin, _height / 2)) - sy;
        if (dx != 0 || dy != 0)
        {
            Pan(dx, dy);
        }
    }

    public (double X, double Y) ToWorld(double screenX, double screenY) => (X + ((screenX - (_width / 2)) / Zoom), Y + ((screenY - (_height / 2)) / Zoom));

    public (double X, double Y) ToScreen(double worldX, double worldY) => (((worldX - X) * Zoom) + (_width / 2), ((worldY - Y) * Zoom) + (_height / 2));

    private void Clamp()
    {
        if (_width <= 0)
        {
            return;
        }

        Zoom = Math.Clamp(Zoom, FitZoom, Math.Max(FitZoom, MaxZoom));
        X = Axis(X, _world.Left, _world.Right, _width / Zoom);
        Y = Axis(Y, _world.Top, _world.Bottom, _height / Zoom);

        static double Axis(double value, double from, double to, double visible) =>
            visible >= to - from ? (from + to) / 2 : Math.Clamp(value, from + (visible / 2), to - (visible / 2));
    }
}

public enum WorldHitKind
{
    None,

    /// <summary>An unlocked project that has nothing built yet.</summary>
    Site,

    /// <summary>The current style of a completed project.</summary>
    Structure,

    /// <summary>A movable decoration.</summary>
    Decoration,
}

/// <param name="Id">A project ID, or the instance ID of a decoration.</param>
public sealed record WorldHit(WorldHitKind Kind, string Id);

/// <summary>A decoration that is being placed. Nothing about it is saved until the player confirms.</summary>
public sealed record PlacementGhost(string InstanceId, string DecorationId, int X, int Y, bool MirrorX, bool IsValid);

/// <summary>Draws the isometric world and finds what a point hits.</summary>
public sealed class WorldScene(ZoneContent zone)
{
    private const double AppearTime = 0.5;
    private readonly Dictionary<string, double> _appearing = [];
    private SKImage? _sky;
    private (int Width, int Height, ScenePalette Palette) _skyKey;
    private readonly IsoProjection _projection = new(zone.Layout.TileWidth, zone.Layout.TileHeight);

    public AssetImages? Images { get; set; }

    public ZoneState? State { get; set; }

    public ScenePalette Palette { get; set; } = ScenePalette.Light;

    public WorldCamera Camera { get; } = new();

    public IsoProjection Projection => _projection;

    /// <summary>The selected project or decoration instance.</summary>
    public string? Selected { get; set; }

    public PlacementGhost? Ghost { get; set; }

    /// <summary>Shows where decorations may go.</summary>
    public bool ShowAreas { get; set; }

    /// <summary>Marks projects that can be started. Off for previews.</summary>
    public bool ShowSites { get; set; } = true;

    public bool AmbientMotion { get; set; }

    public bool ReduceMotion { get; set; }

    /// <summary>Lets a new structure or decoration grow into place.</summary>
    public void Appear(string id, double now)
    {
        if (!ReduceMotion)
        {
            _appearing[id] = now;
        }
    }

    /// <summary>The world plus room above it for tall structures at the back.</summary>
    public SKRect WorldBounds()
    {
        var bounds = AssetRect(zone.Layout.BackgroundAssetId, new SKPoint(0, 0), false);
        var corner = _projection.ToWorld(zone.Layout.Width, 0).X;
        bounds = SKRect.Union(bounds, new SKRect(-corner, 0, corner, _projection.ToWorld(zone.Layout.Width, zone.Layout.Height).Y));
        return new SKRect(bounds.Left, bounds.Top - (zone.Layout.TileHeight * 3), bounds.Right, bounds.Bottom);
    }

    /// <summary>Draws one frame in logical units. True when another frame is needed soon.</summary>
    public bool Render(SKCanvas canvas, double width, double height, double now)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        Camera.SetView(WorldBounds(), width, height);
        DrawSky(canvas, (float)width, (float)height);
        if (State is not { } state)
        {
            return false;
        }

        foreach (var done in _appearing.Where(a => now - a.Value >= AppearTime).Select(a => a.Key).ToList())
        {
            _appearing.Remove(done);
        }

        canvas.Save();
        canvas.Translate((float)(width / 2), (float)(height / 2));
        canvas.Scale((float)Camera.Zoom);
        canvas.Translate((float)-Camera.X, (float)-Camera.Y);
        DrawSprite(canvas, new Sprite(string.Empty, zone.Layout.BackgroundAssetId, new CellRect(0, 0, 0, 0), new SKPoint(0, 0), false, WorldHitKind.None), 1, 1);
        if (AmbientMotion && !ReduceMotion)
        {
            DrawClouds(canvas, now);
        }

        if (ShowAreas)
        {
            DrawAreas(canvas);
        }

        // The preview comes last, so that a building in front never hides what the player is placing.
        foreach (var sprite in Sprites(state).OrderBy(s => s.IsGhost))
        {
            if (sprite.IsGhost)
            {
                DrawFootprint(canvas, sprite.Footprint, Ghost!.IsValid ? Palette.Good : Palette.Bad, filled: true);
            }

            if (sprite.Id == Selected)
            {
                DrawFootprint(canvas, sprite.Footprint, Palette.Selection, filled: false);
            }

            var t = _appearing.TryGetValue(sprite.Id, out var start) ? (now - start) / AppearTime : 1;
            var opacity = sprite.IsGhost ? 0.72f : sprite.Id == Ghost?.InstanceId ? 0.3f : 1f;
            DrawSprite(canvas, sprite, (float)Math.Max(0.05, Draw.Pop(t)), opacity * (float)Math.Min(1, t * 3));
        }

        canvas.Restore();
        if (ShowSites)
        {
            foreach (var project in Sites(state))
            {
                var c = Center(zone.SlotsById[project.SlotId].Rect);
                var (x, y) = Camera.ToScreen(c.X, c.Y);
                Draw.Badge(canvas, new SKPoint((float)x, (float)y), project.Id == Selected ? 18 : 15, '+', Palette.Paper, Palette.Selection);
            }
        }

        if (Ghost is { } g)
        {
            var c = Center(RectOf(g));
            var (x, y) = Camera.ToScreen(c.X, c.Y);
            Draw.Badge(canvas, new SKPoint((float)x, (float)y + 22), 12, g.IsValid ? 'v' : 'x', Palette.Paper, g.IsValid ? Palette.Good : Palette.Bad);
        }

        return _appearing.Count > 0;
    }

    /// <summary>
    /// What is under a screen point. Sprites count where they are opaque, front to back; site markers and then footprints
    /// are the fallback, so thin or small art can still be tapped.
    /// </summary>
    public WorldHit Pick(double screenX, double screenY, bool decorationsOnly = false)
    {
        if (State is not { } state)
        {
            return new WorldHit(WorldHitKind.None, string.Empty);
        }

        if (!decorationsOnly && ShowSites)
        {
            foreach (var project in Sites(state))
            {
                var c = Center(zone.SlotsById[project.SlotId].Rect);
                var (x, y) = Camera.ToScreen(c.X, c.Y);
                if (Math.Pow(x - screenX, 2) + Math.Pow(y - screenY, 2) <= 24 * 24)
                {
                    return new WorldHit(WorldHitKind.Site, project.Id);
                }
            }
        }

        var (wx, wy) = Camera.ToWorld(screenX, screenY);
        var sprites = Sprites(state).Where(s => !s.IsGhost && (!decorationsOnly || s.Kind == WorldHitKind.Decoration)).Reverse().ToList();
        foreach (var sprite in sprites)
        {
            var rect = AssetRect(sprite.AssetId, sprite.Front, sprite.Mirror);
            var u = (wx - rect.Left) / rect.Width;
            if (Images?.AlphaAt(sprite.AssetId, sprite.Mirror ? 1 - u : u, (wy - rect.Top) / rect.Height) > 40)
            {
                return new WorldHit(sprite.Kind, sprite.Id);
            }
        }

        var (gx, gy) = _projection.ToGrid(wx, wy);
        bool Covers(CellRect r) => gx >= r.X && gy >= r.Y && gx < r.X + r.Width && gy < r.Y + r.Height;
        return sprites.Find(s => Covers(s.Footprint)) is { } hit
            ? new WorldHit(hit.Kind, hit.Id)
            : !decorationsOnly && Sites(state).FirstOrDefault(p => Covers(zone.SlotsById[p.SlotId].Rect)) is { } site
                ? new WorldHit(WorldHitKind.Site, site.Id)
                : new WorldHit(WorldHitKind.None, string.Empty);
    }

    /// <summary>The cell where a footprint of this size is centered under a screen point.</summary>
    public Cell Snap(double screenX, double screenY, Footprint footprint)
    {
        ArgumentNullException.ThrowIfNull(footprint);
        var (wx, wy) = Camera.ToWorld(screenX, screenY);
        var (gx, gy) = _projection.ToGrid(wx, wy);
        return new Cell(
            Math.Clamp((int)Math.Round(gx - (footprint.Width / 2.0)), 0, zone.Layout.Width - footprint.Width),
            Math.Clamp((int)Math.Round(gy - (footprint.Height / 2.0)), 0, zone.Layout.Height - footprint.Height));
    }

    /// <summary>Everything a player can reach in the world with its position on screen, back to front.</summary>
    public IReadOnlyList<(WorldHit Hit, SKPoint Center)> Targets()
    {
        if (State is not { } state)
        {
            return [];
        }

        return [.. Sprites(state).Where(s => !s.IsGhost).Select(s => (new WorldHit(s.Kind, s.Id), OnScreen(Center(s.Footprint)))),
            .. Sites(state).Select(p => (new WorldHit(WorldHitKind.Site, p.Id), OnScreen(Center(zone.SlotsById[p.SlotId].Rect))))];
    }

    public Footprint FootprintOf(string decorationId) => zone.DecorationsById[decorationId].Footprint!;

    public SKPoint Center(CellRect rect)
    {
        ArgumentNullException.ThrowIfNull(rect);
        return _projection.ToWorld(rect.X + (rect.Width / 2.0), rect.Y + (rect.Height / 2.0));
    }

    private SKPoint OnScreen(SKPoint world)
    {
        var (x, y) = Camera.ToScreen(world.X, world.Y);
        return new SKPoint((float)x, (float)y);
    }

    private CellRect RectOf(PlacementGhost ghost) => FootprintAt(ghost.DecorationId, ghost.X, ghost.Y);

    private CellRect FootprintAt(string decorationId, int x, int y)
    {
        var f = FootprintOf(decorationId);
        return new CellRect(x, y, f.Width, f.Height);
    }

    private IEnumerable<ProjectDef> Sites(ZoneState state) => zone.Projects.Where(p => state.UnlockedProjects.Contains(p.Id) && !state.World.FixedSlots.ContainsKey(p.SlotId));

    /// <summary>Back to front: by the front corner's distance, then by a stable ID.</summary>
    private List<Sprite> Sprites(ZoneState state)
    {
        var list = new List<Sprite>();
        foreach (var project in zone.Projects)
        {
            if (state.World.FixedSlots.TryGetValue(project.SlotId, out var style))
            {
                Add(project.Id, style, zone.SlotsById[project.SlotId].Rect, false, WorldHitKind.Structure, false);
            }
        }

        var owned = state.OwnedDecorations.ToDictionary(o => o.InstanceId, o => o.DecorationId);
        foreach (var placed in state.World.Placed)
        {
            Add(placed.InstanceId, owned[placed.InstanceId], FootprintAt(owned[placed.InstanceId], placed.X, placed.Y), placed.MirrorX, WorldHitKind.Decoration, false);
        }

        if (Ghost is { } ghost)
        {
            Add(ghost.InstanceId, ghost.DecorationId, RectOf(ghost), ghost.MirrorX, WorldHitKind.Decoration, true);
        }

        list.Sort((a, b) => (a.Footprint.X + a.Footprint.Width + a.Footprint.Y + a.Footprint.Height).CompareTo(b.Footprint.X + b.Footprint.Width + b.Footprint.Y + b.Footprint.Height) is var depth and not 0
            ? depth : string.CompareOrdinal(a.Id, b.Id));
        return list;

        void Add(string id, string decorationId, CellRect rect, bool mirror, WorldHitKind kind, bool isGhost) =>
            list.Add(new Sprite(id, zone.DecorationsById[decorationId].AssetId, rect, _projection.ToWorld(rect.X + rect.Width, rect.Y + rect.Height), mirror, kind) { IsGhost = isGhost });
    }

    /// <summary>The authored logical size, placed so that the anchor lies on the front ground corner.</summary>
    private SKRect AssetRect(string assetId, SKPoint front, bool mirror)
    {
        var asset = zone.Assets[assetId];
        var anchorX = asset.Anchor?.X ?? 0.5;
        return SKRect.Create((float)(front.X - (asset.LogicalWidth * (mirror ? 1 - anchorX : anchorX))), (float)(front.Y - (asset.LogicalHeight * (asset.Anchor?.Y ?? 1))), asset.LogicalWidth, asset.LogicalHeight);
    }

    private void DrawSprite(SKCanvas canvas, Sprite sprite, float scale, float opacity)
    {
        if (Images?.Get(sprite.AssetId) is not { } image)
        {
            return;
        }

        var rect = AssetRect(sprite.AssetId, sprite.Front, sprite.Mirror);
        canvas.Save();
        if (scale != 1)
        {
            canvas.Scale(scale, scale, rect.MidX, rect.Bottom);
        }

        if (sprite.Mirror)
        {
            canvas.Scale(-1, 1, rect.MidX, 0);
        }

        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha((byte)(opacity * 255)) };
        canvas.DrawImage(image, rect, Draw.Sampling(canvas, image, rect), paint);
        canvas.Restore();
    }

    /// <summary>The sky never moves, so its gradient is computed once per size and colors.</summary>
    private void DrawSky(SKCanvas canvas, float width, float height)
    {
        var scale = canvas.TotalMatrix.ScaleX;
        var key = ((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), Palette);
        if (key.Item1 <= 0 || key.Item2 <= 0)
        {
            return;
        }

        if (_sky is null || _skyKey != key)
        {
            using var surface = SKSurface.Create(new SKImageInfo(key.Item1, key.Item2, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
            surface.Canvas.Scale(scale);
            PaintSky(surface.Canvas, width, height);
            _sky?.Dispose();
            _sky = surface.Snapshot();
            _skyKey = key;
        }

        canvas.Save();
        canvas.Scale(1 / scale);
        canvas.DrawImage(_sky, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        canvas.Restore();
    }

    private void PaintSky(SKCanvas canvas, float width, float height)
    {
        using var glow = SKShader.CreateRadialGradient(new SKPoint(width / 2, height * 0.45f), Math.Max(width, height) * 0.6f, [Palette.WorldGlow, Palette.World], [0, 1], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = glow };
        canvas.DrawRect(0, 0, width, height, paint);
    }

    /// <summary>Soft cloud shadows drifting over the ground; works for any world.</summary>
    private void DrawClouds(SKCanvas canvas, double now)
    {
        var (w, h) = (zone.Layout.Width, zone.Layout.Height);
        canvas.Save();
        using var ground = Diamond(new CellRect(0, 0, w, h));
        canvas.ClipPath(ground, SKClipOperation.Intersect, true);
        for (var i = 0; i < 3; i++)
        {
            var span = w + 12.0;
            var p = _projection.ToWorld((((now * 0.22) + (i * span / 3)) % span) - 6, h * (0.2 + (0.3 * i)));
            var radius = (float)(zone.Layout.TileWidth * (2.2 + (0.5 * i)));
            using var soft = SKShader.CreateRadialGradient(new SKPoint(0, 0), radius, [SKColors.Black.WithAlpha(26), SKColors.Black.WithAlpha(0)], [0, 1], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = soft };
            canvas.Save();
            canvas.Translate(p.X, p.Y);
            canvas.Scale(1.5f, 0.6f);
            canvas.DrawCircle(0, 0, radius, paint);
            canvas.Restore();
        }

        canvas.Restore();
    }

    private void DrawAreas(SKCanvas canvas)
    {
        using var line = Draw.Stroke(SKColors.White.WithAlpha(110), 1.5f);
        using var edge = Draw.Stroke(SKColors.White.WithAlpha(220), 3);
        foreach (var area in zone.Layout.FreeDecorationAreas)
        {
            for (var x = area.X + 1; x < area.X + area.Width; x++)
            {
                canvas.DrawLine(_projection.ToWorld(x, area.Y), _projection.ToWorld(x, area.Y + area.Height), line);
            }

            for (var y = area.Y + 1; y < area.Y + area.Height; y++)
            {
                canvas.DrawLine(_projection.ToWorld(area.X, y), _projection.ToWorld(area.X + area.Width, y), line);
            }

            using var outline = Diamond(area);
            canvas.DrawPath(outline, edge);
        }
    }

    private void DrawFootprint(SKCanvas canvas, CellRect rect, SKColor color, bool filled)
    {
        using var path = Diamond(rect);
        if (filled)
        {
            using var fill = Draw.Fill(color.WithAlpha(90));
            canvas.DrawPath(path, fill);
        }

        using var line = Draw.Stroke(color, 6);
        canvas.DrawPath(path, line);
    }

    private SKPath Diamond(CellRect r) => Draw.Polygon(
        _projection.ToWorld(r.X, r.Y), _projection.ToWorld(r.X + r.Width, r.Y), _projection.ToWorld(r.X + r.Width, r.Y + r.Height), _projection.ToWorld(r.X, r.Y + r.Height));

    private sealed record Sprite(string Id, string AssetId, CellRect Footprint, SKPoint Front, bool Mirror, WorldHitKind Kind)
    {
        public bool IsGhost { get; init; }
    }
}
