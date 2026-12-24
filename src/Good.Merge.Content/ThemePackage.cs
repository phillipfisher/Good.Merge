using Good.Merge.Engine;

namespace Good.Merge.Content;

public sealed record ThemeManifest(string Type, int FormatVersion, string PackId, string ContentVersion, string Name, string MinimumEngineVersion, string ThemeId, string Publisher, string Preview, string Scope, IReadOnlyDictionary<string, string> Files)
{
    public string? TargetZoneId { get; init; }

    public string? MinimumZoneVersion { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsGlobal => Scope == "global";
}

/// <summary>Presentation overrides. A theme has no way to express gameplay, and nothing here is ever saved with progress.</summary>
public sealed record ThemeContent(ThemeManifest Manifest, IReadOnlyDictionary<string, AssetDef> Assets)
{
    public static ThemeContent Load(IPackageSource source, bool verifyFiles = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        var root = StrictJson.Parse(ZonePackage.ReadRequired(source, "manifest.json"), "manifest.json");
        var version = StrictJson.FormatVersion(root, "theme");
        if (version != 1)
        {
            throw new PackageException(PackageError.NeedsNewerApp, "this theme format is newer than this app");
        }

        SchemaSet.Validate("theme/manifest", version, root);
        var manifest = StrictJson.Bind(root, "theme/manifest", PackageJson.Default.ThemeManifest);
        PackageFiles.RequireEngine(manifest.MinimumEngineVersion);
        PackageFiles.RequireExactFiles(source, manifest.Files);
        var assets = StrictJson.Read(ZonePackage.ReadRequired(source, "assets.json"), "theme/assets", version, PackageJson.Default.DictionaryStringAssetDef);
        if (!manifest.Files.ContainsKey(manifest.Preview) || assets.Values.Any(a => !manifest.Files.ContainsKey(a.Path)))
        {
            throw new PackageException(PackageError.Invalid, "a listed asset file is missing");
        }

        if (verifyFiles)
        {
            PackageFiles.VerifyHashes(source, manifest.Files);
            MediaInspector.CheckPng(source.Read(manifest.Preview), manifest.Preview);
            foreach (var (id, asset) in assets)
            {
                PackageFiles.CheckAsset(source, id, asset.Kind, asset.Path, null);
            }
        }

        return new ThemeContent(manifest, assets);
    }

    /// <summary>
    /// Why this theme cannot be used with a zone, or null. An installed theme that stops matching after a zone update is
    /// kept but not applied.
    /// </summary>
    public string? FindMismatch(ZoneContent zone, IPackageSource? files = null)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (Manifest.IsGlobal || Manifest.TargetZoneId != zone.ZoneId)
        {
            return "it belongs to something else";
        }

        if (EngineInfo.Compare(Manifest.MinimumZoneVersion!, zone.Manifest.ContentVersion) > 0)
        {
            return $"it needs version {Manifest.MinimumZoneVersion} of the zone";
        }

        foreach (var (id, asset) in Assets)
        {
            if (!zone.Assets.TryGetValue(id, out var contract) || contract.Kind != asset.Kind)
            {
                return $"the zone has no matching asset '{id}'";
            }

            if (files is not null && asset.IsImage)
            {
                var (width, height) = MediaInspector.CheckPng(files.Read(asset.Path), asset.Path);
                if (!PackageFiles.SameShape(width, height, contract.LogicalWidth, contract.LogicalHeight))
                {
                    return $"the image of '{id}' has a different aspect ratio";
                }
            }
        }

        return null;
    }
}

/// <summary>Global themes may only override assets registered here. The interface has none yet, so none can be installed.</summary>
public static class GlobalAssets
{
    public static IReadOnlyDictionary<string, AssetDef> Registry { get; } = new Dictionary<string, AssetDef>();
}
