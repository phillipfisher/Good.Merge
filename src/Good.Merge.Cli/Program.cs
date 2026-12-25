using System.Diagnostics;
using Good.Merge.Content;
using Good.Merge.Engine;

return Run(args);

static int Run(string[] args)
{
    if (args is not [("validate" or "pack" or "simulate" or "testsave") and var command, var path, ..])
    {
        Console.Error.WriteLine("""
            goodmerge validate <package or folder>
            goodmerge pack <folder> <output file>     checks the folder, then writes a reproducible archive
            goodmerge simulate <zone> [runs]          plays the zone automatically (default: 200 runs)
            goodmerge testsave <zone> <output file> <actions>
                                                      writes a save after that many automatic actions, with the next
                                                      project ready to deliver, for testing; once the
                                                      zone is complete it also builds and places every decoration
            """);
        return 2;
    }

    FileStream? file = null;
    try
    {
        IPackageSource source = Directory.Exists(path) ? new FolderSource(path) : new PackageArchive(file = File.OpenRead(path));
        switch (command)
        {
            case "validate":
                Console.WriteLine(Describe(source));
                return 0;
            case "pack" when args.Length == 3:
                Console.WriteLine(Describe(source));
                using (var target = new MemoryStream())
                {
                    PackageWriter.Write(target, source.Files.Select(f => KeyValuePair.Create(f, source.Read(f))));
                    AtomicFile.Write(args[2], target.ToArray());
                    Console.WriteLine($"{args[2]}: {target.Length} bytes, sha256 {PackageWriter.Hash(target.ToArray())}");
                }

                return 0;
            case "simulate":
                return Simulate(ZonePackage.Load(source, verifyFiles: false), args.Length > 2 ? int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 200);
            case "testsave" when args.Length == 4:
                return TestSave(ZonePackage.Load(source), args[2], int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
            default:
                return Run([]);
        }
    }
    catch (Exception ex) when (ex is PackageException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{path}: {ex.Message}");
        return 1;
    }
    finally
    {
        file?.Dispose();
    }
}

static string Describe(IPackageSource source)
{
    var type = StrictJson.Parse(source.Read("manifest.json"), "manifest.json").TryGetProperty("type", out var t) ? t.ToString() : string.Empty;
    switch (type)
    {
        case "theme":
            var theme = ThemeContent.Load(source);
            return $"Valid theme '{theme.Manifest.Name}' {theme.Manifest.ContentVersion}: {theme.Assets.Count} overrides.";
        case "backup":
            var backup = BackupPackage.Read(source);
            return $"Valid backup of {backup.Zones.Count} zone(s), made with Good Merge {backup.AppVersion}. Its progress still has to be checked against the installed zones.";
        case "save":
            var save = SavePackage.Read(source);
            return $"Valid save of zone {save.ZoneId}, content {save.ContentVersion}. It still has to be checked against the installed zone.";
        default:
            var zone = ZonePackage.Load(source);
            var warnings = ZoneValidator.Validate(zone);
            return string.Join(Environment.NewLine, [$"Valid zone '{zone.Text(zone.Zone.NameKey)}' {zone.Manifest.ContentVersion}: {zone.Items.Count} items, {zone.Recipes.Count} recipes, {zone.Projects.Count} projects, {zone.Decorations.Count} decorations.", .. warnings.Select(w => w.ToString())]);
    }
}

static int Simulate(ZoneContent zone, int runs)
{
    var clock = Stopwatch.StartNew();
    var reports = Enumerable.Range(0, runs).AsParallel().Select(seed =>
    {
        var random = new Random(seed);
        var engine = new ZoneEngine(zone, new SeededRandomSource(seed));
        return new AutoPlayer(engine, (_, styles) => styles[random.Next(styles.Count)]).CompleteZone(engine.CreateInitialState());
    }).ToList();
    var done = reports.Where(r => r.Completed).ToList();
    Console.WriteLine($"{done.Count} of {runs} runs completed every main project ({clock.Elapsed.TotalSeconds:0.0} s).");
    if (done.Count > 0)
    {
        Line("generator taps", r => r.Generated);
        Line("merges", r => r.Merged);
        Line("recycled items", r => r.Recycled);
        Line("fullest board", r => r.MaxBoard);
    }

    return done.Count == runs ? 0 : 1;

    void Line(string name, Func<PlaythroughReport, int> value)
    {
        var values = done.Select(value).Order().ToList();
        Console.WriteLine($"  {name}: median {values[values.Count / 2]}, range {values[0]}-{values[^1]}");
    }
}

static int TestSave(ZoneContent zone, string output, int actions)
{
    var engine = new ZoneEngine(zone, new SeededRandomSource(actions));
    var player = new AutoPlayer(engine);
    var report = player.CompleteZone(engine.CreateInitialState(), actions);
    var state = report.State;
    if (engine.NextProject(state) is { } next)
    {
        // Leave the next project ready, so that its completion can be tried by hand.
        var style = state.ActiveConstruction?.DecorationId ?? next.Decorations[0];
        state = player.Gather(state, [.. zone.DecorationsById[style].Requirements.Select(r => r with { Quantity = r.Quantity - state.Delivered(style, r.Key) }).Where(r => r.Quantity > 0)]);
    }

    foreach (var decoration in zone.Decorations.Where(d => d.IsMovable && report.Completed))
    {
        state = player.Gather(state, decoration.Requirements);
        if (engine.BuildDecoration(state, decoration.Id) is not { Success: true } built)
        {
            continue;
        }

        state = built.State;
        var id = built.Events.OfType<DecorationBuilt>().First().InstanceId;
        for (var cell = 0; cell < zone.Layout.Width * zone.Layout.Height; cell++)
        {
            // Spread over the free areas instead of filling one corner.
            var at = (cell * 7) % (zone.Layout.Width * zone.Layout.Height);
            if (engine.Place(state, id, at % zone.Layout.Width, at / zone.Layout.Width, false) is { Success: true } placed)
            {
                state = placed.State;
                break;
            }
        }
    }

    using var target = new MemoryStream();
    SavePackage.Write(target, new SaveContent(zone.ZoneId, zone.Manifest.ContentVersion, DateTimeOffset.UtcNow, state));
    AtomicFile.Write(output, target.ToArray());
    Console.WriteLine($"{output}: {engine.CompletedMainProjects(state)} of {zone.Zone.CompletionProjectIds.Count} projects, {state.World.Placed.Count} placed decorations.");
    return 0;
}
