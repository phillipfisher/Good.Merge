using Good.Merge.Content;
using Good.Merge.Engine;
using Good.Merge.Rendering;
using SkiaSharp;

namespace Good.Merge.Tests;

public sealed class SceneTests
{
    private static readonly ZoneContent Garden = TestContent.Garden;
    private static readonly AssetImages Images = Load(null);

    /// <summary>A finished Garden with two decorations.</summary>
    private static readonly ZoneState Finished = Finish();

    [Theory]
    [InlineData(296, 330, 6, 6)]
    [InlineData(358, 500, 6, 6)]
    [InlineData(1200, 300, 6, 6)]
    [InlineData(320, 320, 9, 5)]
    [InlineData(320, 320, 3, 12)]
    public void Every_cell_of_any_board_fits_and_can_be_hit(double width, double height, int columns, int rows)
    {
        var layout = BoardLayout.Fit(width, height, columns, rows);
        Assert.True(layout.Bounds.Left >= 0 && layout.Bounds.Top >= 0 && layout.Bounds.Right <= width && layout.Bounds.Bottom <= height);
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < columns; x++)
            {
                var rect = layout.CellRect(x, y);
                Assert.Equal(rect.Width, rect.Height, 0.001);
                Assert.Equal(new Cell(x, y), layout.CellAt(rect.MidX, rect.MidY));
                Assert.Equal(new Cell(x, y), layout.CellAt(rect.Left + 0.5, rect.Bottom - 0.5));
            }
        }

        Assert.Null(layout.CellAt(-1, 5));
    }

    [Fact]
    public void A_compact_phone_keeps_touchable_cells()
    {
        // The gap belongs to the cells, so the target is the whole step.
        var layout = BoardLayout.Fit(296, 330, 6, 6);
        Assert.True(layout.Cell + layout.Gap >= 44);
    }

    [Fact]
    public void Grid_and_world_coordinates_agree()
    {
        var iso = new IsoProjection(128, 64);
        Assert.Equal(new SKPoint(0, 1280), iso.ToWorld(20, 20));
        Assert.Equal(new SKPoint(1280, 640), iso.ToWorld(20, 0));
        var p = iso.ToWorld(3.25, 11.5);
        var (x, y) = iso.ToGrid(p.X, p.Y);
        Assert.Equal((3.25, 11.5), (Math.Round(x, 4), Math.Round(y, 4)));
    }

    [Fact]
    public void Revealing_a_place_before_the_first_layout_still_shows_the_whole_world()
    {
        var camera = new WorldCamera();
        camera.Reveal(new SKPoint(900, 400));
        camera.SetView(new SKRect(0, 0, 2000, 1000), 400, 400);

        Assert.True(camera.IsFitted);
        Assert.Equal(0.2, camera.Zoom, 3);
        Assert.Equal(1000, camera.X, 3);
    }

    [Fact]
    public void The_camera_stays_inside_the_world_and_zooms_around_the_finger()
    {
        var world = new SKRect(-1280, -200, 1280, 1360);
        var camera = new WorldCamera();
        camera.SetView(world, 390, 500);
        Assert.Equal(camera.FitZoom, camera.Zoom);
        var before = camera.ToWorld(250, 300);
        camera.ZoomBy(3, 250, 300);
        var after = camera.ToWorld(250, 300);
        Assert.Equal((before.X, before.Y), (after.X, after.Y), Near);
        camera.Pan(1e6, 1e6);
        var corner = camera.ToWorld(0, 0);
        Assert.Equal((-1280d, -200d), (corner.X, corner.Y), Near);
        camera.ZoomBy(1e-6, 0, 0);
        Assert.Equal(camera.FitZoom, camera.Zoom);
        camera.Restore(double.NaN, 0, 1);
        camera.Restore(9999, 9999, 1);
        Assert.True(camera.ToWorld(390, 500).X <= 1280.01);
        camera.Reset();
        camera.SetView(world, 800, 300);
        Assert.Equal(camera.FitZoom, camera.Zoom);
    }

    private static bool Near((double, double) a, (double, double) b) => Math.Abs(a.Item1 - b.Item1) < 0.01 && Math.Abs(a.Item2 - b.Item2) < 0.01;

    [Fact]
    public void Structures_decorations_and_sites_can_be_picked()
    {
        var scene = Scene(Finished, 1120, 760);
        foreach (var project in Garden.Projects)
        {
            var center = Middle(scene, Garden.SlotsById[project.SlotId].Rect);
            Assert.Equal(new WorldHit(WorldHitKind.Structure, project.Id), scene.Pick(center.X, center.Y));
            Assert.Equal(WorldHitKind.None, scene.Pick(center.X, center.Y, decorationsOnly: true).Kind);
        }

        foreach (var placed in Finished.World.Placed)
        {
            var center = Middle(scene, new CellRect(placed.X, placed.Y, 1, 1));
            Assert.Equal(new WorldHit(WorldHitKind.Decoration, placed.InstanceId), scene.Pick(center.X, center.Y, decorationsOnly: true));
        }

        Assert.Equal(WorldHitKind.None, scene.Pick(2, 2).Kind);
        var fresh = new ZoneEngine(Garden, new SeededRandomSource(1)).CreateInitialState();
        scene = Scene(fresh, 390, 600);
        var site = Middle(scene, Garden.SlotsById[Garden.ProjectsById["project.flowers"].SlotId].Rect);
        Assert.Equal(new WorldHit(WorldHitKind.Site, "project.flowers"), scene.Pick(site.X + 10, site.Y - 10));
        Assert.Single(scene.Targets());
    }

    [Fact]
    public void Snapping_centers_the_footprint_and_never_leaves_the_grid()
    {
        var scene = Scene(Finished, 800, 600);
        var point = Middle(scene, new CellRect(4, 16, 2, 1));
        Assert.Equal(new Cell(4, 16), scene.Snap(point.X, point.Y, new Footprint(2, 1)));
        Assert.Equal(new Cell(18, 19), scene.Snap(400, 5000, new Footprint(2, 1)));
    }

    [Fact]
    public void The_placement_preview_is_never_hidden_behind_a_building()
    {
        // Cell 1,1 is at the back of a finished building.
        var free = Preview(new ZoneEngine(Garden, new SeededRandomSource(1)).CreateInitialState());
        var behind = Preview(Finished);
        Assert.Equal(free, behind);

        SKRectI Preview(ZoneState state)
        {
            var scene = Scene(state, 1000, 700);
            scene.ShowSites = false;
            scene.AmbientMotion = false;
            var before = Paint(scene, 1000, 700);
            scene.Ghost = new PlacementGhost("g", "decor.extra.lamp", 1, 1, false, false);
            return Changed(before, Paint(scene, 1000, 700));
        }
    }

    [Fact]
    public void Mirroring_keeps_the_front_corner_in_place()
    {
        // Pixels differ, but the covered columns are the reflection around the anchor.
        var scene = Scene(new ZoneEngine(Garden, new SeededRandomSource(1)).CreateInitialState(), 1000, 700);
        scene.ShowSites = false;
        var bare = Paint(scene, 1000, 700);
        scene.Ghost = new PlacementGhost("g", "decor.extra.bench", 5, 16, false, true);
        var plain = Changed(bare, Paint(scene, 1000, 700));
        scene.Ghost = scene.Ghost with { MirrorX = true };
        var mirrored = Changed(bare, Paint(scene, 1000, 700));
        var front = scene.Camera.ToScreen(scene.Projection.ToWorld(7, 17).X, scene.Projection.ToWorld(7, 17).Y).X;
        Assert.InRange(Math.Abs((plain.Left + mirrored.Right) - (2 * front)), 0, 30);
        Assert.Equal(plain.Bottom, mirrored.Bottom);
    }

    [Fact]
    public void A_theme_replaces_art_and_falls_back_when_its_file_is_broken()
    {
        using var themed = Load("theme");
        Assert.NotEqual(Pixels(Images.Get("world.terrain")!), Pixels(themed.Get("world.terrain")!));
        Assert.Equal(Pixels(Images.Get("flower.seed")!), Pixels(themed.Get("flower.seed")!));
        using var broken = new AssetImages(_ => [1, 2, 3], Original);
        Assert.Equal(Pixels(Images.Get("flower.seed")!), Pixels(broken.Get("flower.seed")!));
        using var missing = new AssetImages(_ => null, _ => throw new IOException());
        Assert.Null(missing.Get("flower.seed"));
    }

    [Fact]
    public void Animations_end_and_reduced_motion_has_none()
    {
        var engine = new ZoneEngine(Garden, new SeededRandomSource(1));
        var start = engine.CreateInitialState();
        var result = engine.Generate(start, start.Board.Placements.First(p => p.IsGenerator).InstanceId);
        var board = new BoardScene(Garden) { Images = Images, State = result.State };
        using var surface = SKSurface.Create(new SKImageInfo(400, 400));
        board.Play(result.Events, 10);
        Assert.True(board.Render(surface.Canvas, 400, 400, 10.05));
        Assert.False(board.Render(surface.Canvas, 400, 400, 11));
        board.ReduceMotion = true;
        board.Play(result.Events, 20);
        Assert.False(board.Render(surface.Canvas, 400, 400, 20.01));
    }

    [Fact]
    public void Selection_hints_and_drags_are_visible()
    {
        var engine = new ZoneEngine(Garden, new SeededRandomSource(1));
        var state = engine.CreateInitialState();
        var items = state.Board.Placements.Where(p => p.ItemId == "flower.seed").ToList();
        var board = new BoardScene(Garden) { Images = Images, State = state };
        var plain = Paint(board);
        board.Selected = items[0].InstanceId;
        var selected = Paint(board);
        Assert.NotEqual(plain, selected);
        board.Hints = engine.MergeTargets(state, items[0].InstanceId).ToHashSet();
        Assert.Equal([items[1].InstanceId], board.Hints);
        var hinted = Paint(board);
        Assert.NotEqual(selected, hinted);
        board.Drag = new BoardDrag(items[0].InstanceId, 200, 200, new Cell(items[1].X, items[1].Y), true);
        var valid = Paint(board);
        board.Drag = board.Drag with { IsValid = false };
        Assert.NotEqual(valid, Paint(board));
    }

    /// <summary>Writes the pictures used for reviewing changes by eye; set GOODMERGE_RENDER_DIR to keep them.</summary>
    [Fact]
    public void Review_pictures_render()
    {
        var folder = Environment.GetEnvironmentVariable("GOODMERGE_RENDER_DIR") is { Length: > 0 } wanted ? Directory.CreateDirectory(wanted).FullName : null;
        using var christmas = Load("theme");
        foreach (var (name, images, palette) in new[] { ("light", Images, ScenePalette.Light), ("dark", Images, ScenePalette.Dark), ("christmas", christmas, ScenePalette.Light) })
        {
            var world = Scene(Finished, 780, 700);
            world.Images = images;
            world.Palette = palette;
            world.ShowAreas = true;
            world.Ghost = new PlacementGhost("g", "decor.extra.bench", 6, 17, false, true);
            Save(name + "-world", Paint(world, 780, 700));
            var board = new BoardScene(Garden) { Images = images, State = Finished, Palette = palette, ShowTiers = true, Selected = Finished.Board.Placements[^1].InstanceId };
            Save(name + "-board", Paint(board));
        }

        void Save(string name, byte[] png)
        {
            Assert.True(png.Length > 1000);
            if (folder is not null)
            {
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), png);
            }
        }
    }

    private static WorldScene Scene(ZoneState state, double width, double height)
    {
        var scene = new WorldScene(Garden) { Images = Images, State = state };
        Paint(scene, (int)width, (int)height);
        return scene;
    }

    private static SKPoint Middle(WorldScene scene, CellRect rect)
    {
        var c = scene.Center(rect);
        var (x, y) = scene.Camera.ToScreen(c.X, c.Y);
        return new SKPoint((float)x, (float)y);
    }

    private static byte[] Paint(WorldScene scene, int width, int height)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        scene.Render(surface.Canvas, width, height, 0);
        using var image = surface.Snapshot();
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private static byte[] Paint(BoardScene scene)
    {
        using var surface = SKSurface.Create(new SKImageInfo(400, 400));
        scene.Render(surface.Canvas, 400, 400, 0);
        using var image = surface.Snapshot();
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private static byte[] Pixels(SKImage image) => image.Encode(SKEncodedImageFormat.Png, 100).ToArray();

    private static SKRectI Changed(byte[] before, byte[] after)
    {
        using var a = SKBitmap.Decode(before);
        using var b = SKBitmap.Decode(after);
        var box = SKRectI.Empty;
        for (var y = 0; y < a.Height; y++)
        {
            for (var x = 0; x < a.Width; x++)
            {
                if (a.GetPixel(x, y) != b.GetPixel(x, y))
                {
                    var p = new SKRectI(x, y, x + 1, y + 1);
                    box = box.IsEmpty ? p : SKRectI.Union(box, p);
                }
            }
        }

        return box;
    }

    private static AssetImages Load(string? theme)
    {
        if (theme is null)
        {
            return new AssetImages(_ => null, Original);
        }

        var archive = new PackageArchive(File.OpenRead(TestContent.ChristmasPath));
        var assets = ThemeContent.Load(archive, verifyFiles: false).Assets;
        return new AssetImages(id => assets.TryGetValue(id, out var asset) ? archive.Read(asset.Path) : null, Original);
    }

    private static readonly Lazy<PackageArchive> Archive = new(() => new PackageArchive(File.OpenRead(TestContent.StarterPath)));

    private static byte[] Original(string id)
    {
        lock (Archive)
        {
            return Archive.Value.Read(Garden.Assets[id].Path);
        }
    }

    private static ZoneState Finish()
    {
        var engine = new ZoneEngine(Garden, new SeededRandomSource(11));
        var player = new AutoPlayer(engine);
        var state = player.CompleteZone(engine.CreateInitialState()).State;
        foreach (var (id, x, y) in new[] { ("decor.extra.lamp", 2, 16), ("decor.extra.birdbath", 9, 17) })
        {
            state = player.Gather(state, Garden.DecorationsById[id].Requirements);
            state = engine.BuildDecoration(state, id).State;
            state = engine.Place(state, state.OwnedDecorations[^1].InstanceId, x, y).State;
        }

        return state;
    }
}
