using System.Globalization;
using System.Text.Json;
using Good.Merge.Engine;

namespace Good.Merge.Content;

public sealed record SaveManifest(string Type, int FormatVersion, string ZoneId, string ContentVersion, string ExportedAt, IReadOnlyDictionary<string, string> Files);

public sealed record SaveContent(string ZoneId, string ContentVersion, DateTimeOffset ExportedAt, ZoneState State);

/// <summary>Reads and writes portable .goodmergesave files: one zone's progress and nothing about the player's identity.</summary>
public static class SavePackage
{
    public const int FormatVersion = 2;

    public static void Write(Stream target, SaveContent save)
    {
        ArgumentNullException.ThrowIfNull(save);
        var progress = WriteProgress(save.State);
        var manifest = new SaveManifest(
            "save", FormatVersion, save.ZoneId, save.ContentVersion,
            save.ExportedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            new Dictionary<string, string> { ["progress.json"] = PackageWriter.Hash(progress) });
        PackageWriter.Write(target, new Dictionary<string, byte[]>
        {
            ["manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(manifest, PackageJson.Default.SaveManifest),
            ["progress.json"] = progress,
        });
    }

    /// <summary>Reads any supported version. The caller still has to check the result against the installed zone.</summary>
    public static SaveContent Read(IPackageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var root = StrictJson.Parse(ZonePackage.ReadRequired(source, "manifest.json"), "manifest.json");
        var version = StrictJson.FormatVersion(root, "save");
        SchemaSet.Validate("save/manifest", version, root);
        var manifest = StrictJson.Bind(root, "save/manifest", PackageJson.Default.SaveManifest);
        PackageFiles.RequireExactFiles(source, manifest.Files);
        if (manifest.Files.Count != 1 || !manifest.Files.ContainsKey("progress.json"))
        {
            throw new PackageException(PackageError.Invalid, "a save contains only progress.json");
        }

        PackageFiles.VerifyHashes(source, manifest.Files);
        if (!DateTimeOffset.TryParse(manifest.ExportedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var exportedAt))
        {
            throw new PackageException(PackageError.Invalid, "the export date is invalid");
        }

        return new SaveContent(manifest.ZoneId, manifest.ContentVersion, exportedAt, ReadProgress(source.Read("progress.json"), version));
    }

    public static byte[] WriteProgress(ZoneState state) => JsonSerializer.SerializeToUtf8Bytes(state, PackageJson.Default.ZoneState);

    public static ZoneState ReadProgress(ReadOnlyMemory<byte> utf8, int version)
    {
        var element = StrictJson.Parse(utf8, "progress.json");
        SchemaSet.Validate("save/progress", version, element);

        // Version 1 had neither partial deliveries nor mirroring. Their absence means "none", which is also the default.
        return StrictJson.Bind(element, "save/progress", PackageJson.Default.ZoneState);
    }
}
