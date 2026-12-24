namespace Good.Merge.Content;

public sealed record CatalogPreview(string Url, long SizeBytes, string Sha256, int Width, int Height);

/// <summary>What the catalog says about one archive. Zones and themes share everything that installation needs.</summary>
public abstract record CatalogEntry(string Name, string ContentVersion, string MinimumEngineVersion, string Url, long SizeBytes, string Sha256)
{
    public string? Description { get; init; }

    /// <summary>Catalog format 2: a small image to show before anything is downloaded.</summary>
    public CatalogPreview? Preview { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public abstract string Id { get; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsSupported => EngineInfo.Compare(MinimumEngineVersion, EngineInfo.Version) <= 0;
}

public sealed record CatalogZone(string ZoneId, IReadOnlyList<string> Prerequisites, string Name, string ContentVersion, string MinimumEngineVersion, string Url, long SizeBytes, string Sha256)
    : CatalogEntry(Name, ContentVersion, MinimumEngineVersion, Url, SizeBytes, Sha256)
{
    public override string Id => ZoneId;
}

public sealed record CatalogTheme(string PackId, string ThemeId, string Name, string ContentVersion, string MinimumEngineVersion, string Url, long SizeBytes, string Sha256, string Scope)
    : CatalogEntry(Name, ContentVersion, MinimumEngineVersion, Url, SizeBytes, Sha256)
{
    public string? TargetZoneId { get; init; }

    public string? MinimumZoneVersion { get; init; }

    public override string Id => PackId;
}

public sealed record CatalogDocument(int FormatVersion, IReadOnlyList<CatalogZone> Zones, IReadOnlyList<CatalogTheme> Themes)
{
    public static CatalogDocument Empty { get; } = new(1, [], []);

    public static CatalogDocument Read(ReadOnlyMemory<byte> utf8)
    {
        var root = StrictJson.Parse(utf8, "catalog.json");
        var version = StrictJson.FormatVersion(root, string.Empty);
        SchemaSet.Validate("catalog/catalog", version, root);
        var catalog = StrictJson.Bind(root, "catalog/catalog", PackageJson.Default.CatalogDocument);
        catalog.Check();
        return catalog;
    }

    private void Check()
    {
        var zones = Zones.Select(z => z.ZoneId).ToHashSet();
        if (zones.Count != Zones.Count || Themes.Select(t => t.PackId).Distinct().Count() != Themes.Count)
        {
            throw Bad("an ID is listed twice");
        }

        if (Zones.SelectMany(z => z.Prerequisites).Concat(Themes.Select(t => t.TargetZoneId).OfType<string>()).Any(id => !zones.Contains(id)))
        {
            throw Bad("it refers to a zone it does not list");
        }

        var done = new HashSet<string>();
        while (Zones.FirstOrDefault(z => !done.Contains(z.ZoneId) && z.Prerequisites.All(done.Contains)) is { } next)
        {
            done.Add(next.ZoneId);
        }

        if (done.Count != Zones.Count)
        {
            throw Bad("the zone requirements form a cycle");
        }
    }

    private static PackageException Bad(string message) => new(PackageError.Invalid, "the catalog is invalid: " + message);
}
