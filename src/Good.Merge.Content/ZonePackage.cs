using System.Text.Json.Serialization.Metadata;
using Good.Merge.Engine;

namespace Good.Merge.Content;

/// <summary>Loads .goodmerge zones.</summary>
public static class ZonePackage
{
    /// <summary>
    /// Loads and validates a zone. <paramref name="verifyFiles"/> also checks every hash and decodes every asset; an
    /// installed folder was already verified that way and only needs its rules checked again.
    /// </summary>
    public static ZoneContent Load(IPackageSource source, bool verifyFiles = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        var root = StrictJson.Parse(ReadRequired(source, "manifest.json"), "manifest.json");
        var version = StrictJson.FormatVersion(root, "zone");
        SchemaSet.Validate("zone/manifest", version, root);
        var manifest = StrictJson.Bind(root, "zone/manifest", PackageJson.Default.ZoneManifest);
        PackageFiles.RequireEngine(manifest.MinimumEngineVersion);
        PackageFiles.RequireExactFiles(source, manifest.Files);
        if (verifyFiles)
        {
            PackageFiles.VerifyHashes(source, manifest.Files);
        }

        var localization = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var locale in manifest.SupportedLocales)
        {
            var texts = ReadFile("localization", $"localization/{locale}.json", PackageJson.Default.DictionaryStringString);
            localization.Add(locale, texts);
        }

        var assets = Read("assets", PackageJson.Default.DictionaryStringAssetDef);
        var zone = new ZoneContent(
            manifest,
            Read("zone", PackageJson.Default.ZoneDef),
            Read("board", PackageJson.Default.BoardDef),
            Read("items", PackageJson.Default.ListItemDef),
            Read("generators", PackageJson.Default.ListGeneratorDef),
            Read("recipes", PackageJson.Default.ListRecipeDef),
            Read("projects", PackageJson.Default.ListProjectDef),
            Read("decorations", PackageJson.Default.ListDecorationDef),
            Read("orders", PackageJson.Default.ListOrderDef),
            Read("challenges", PackageJson.Default.ListChallengeDef),
            Read("rewards", PackageJson.Default.ListRewardDef),
            Read("layout", PackageJson.Default.LayoutDef),
            assets,
            localization);

        var errors = ZoneValidator.Validate(zone).Where(i => i.Severity == IssueSeverity.Error).Take(20).ToList();
        if (errors.Count > 0)
        {
            throw new PackageException(PackageError.Invalid, string.Join(Environment.NewLine, errors));
        }

        foreach (var (id, asset) in assets)
        {
            if (!manifest.Files.ContainsKey(asset.Path))
            {
                throw new PackageException(PackageError.Invalid, $"the file of asset '{id}' is missing");
            }

            if (verifyFiles)
            {
                PackageFiles.CheckAsset(source, id, asset.Kind, asset.Path, asset);
            }
        }

        return zone;

        T Read<T>(string document, JsonTypeInfo<T> type)
            where T : class => ReadFile(document, document + ".json", type);

        T ReadFile<T>(string document, string path, JsonTypeInfo<T> type)
            where T : class => StrictJson.Read(ReadRequired(source, path), "zone/" + document, version, type);
    }

    internal static byte[] ReadRequired(IPackageSource source, string path) =>
        source.Files.Contains(path) ? source.Read(path) : throw new PackageException(PackageError.Invalid, $"'{path}' is missing");
}

/// <summary>Checks shared by zones, themes and saves.</summary>
internal static class PackageFiles
{
    public static void RequireEngine(string minimumEngineVersion)
    {
        if (EngineInfo.Compare(minimumEngineVersion, EngineInfo.Version) > 0)
        {
            throw new PackageException(PackageError.NeedsNewerApp, $"engine {minimumEngineVersion} is required");
        }
    }

    public static void RequireExactFiles(IPackageSource source, IReadOnlyDictionary<string, string> listed)
    {
        if (listed.ContainsKey("manifest.json") || listed.Keys.FirstOrDefault(p => !PackageArchive.IsSafePath(p)) is not null)
        {
            throw new PackageException(PackageError.Invalid, "the manifest lists an invalid path");
        }

        var actual = source.Files.Where(f => f != "manifest.json").ToHashSet(StringComparer.Ordinal);
        if (!actual.SetEquals(listed.Keys))
        {
            throw new PackageException(PackageError.Invalid, "the files do not match the manifest");
        }
    }

    public static void VerifyHashes(IPackageSource source, IReadOnlyDictionary<string, string> listed)
    {
        foreach (var (path, hash) in listed)
        {
            if (PackageWriter.Hash(source.Read(path)) != hash)
            {
                throw new PackageException(PackageError.Invalid, $"'{path}' does not match its checksum");
            }
        }
    }

    /// <summary>Decodes an asset and compares its shape with the base contract.</summary>
    public static void CheckAsset(IPackageSource source, string id, string kind, string path, AssetDef? contract)
    {
        var data = source.Read(path);
        if (kind != "image")
        {
            MediaInspector.CheckAudio(data, path);
            return;
        }

        var (width, height) = MediaInspector.CheckPng(data, path);
        if (contract is not null && !SameShape(width, height, contract.LogicalWidth, contract.LogicalHeight))
        {
            throw new PackageException(PackageError.Invalid, $"the image of '{id}' has a different aspect ratio than its logical size");
        }
    }

    /// <summary>Equal aspect ratios, allowing for both sizes having been rounded to whole units.</summary>
    public static bool SameShape(int width, int height, int logicalWidth, int logicalHeight)
    {
        var difference = Math.Abs(((double)width * logicalHeight) - ((double)height * logicalWidth));
        return difference <= Math.Max(width + logicalWidth, height + logicalHeight);
    }
}
