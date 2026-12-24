using System.Diagnostics;
using Good.Merge.Content;
using Good.Merge.Engine;

return Run(args);

static int Run(string[] args)
{
    if (args is not [("validate" or "pack" or "simulate") and var command, var path, ..])
    {
        Console.Error.WriteLine("""
            goodmerge validate <package or folder>
            goodmerge pack <folder> <output file>     checks the folder, then writes a reproducible archive
            goodmerge simulate <zone> [runs]          plays the zone automatically (default: 200 runs)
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
