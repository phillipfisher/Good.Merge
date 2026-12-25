using System.Globalization;
using System.Text.Json;
using Good.Merge.Engine;

namespace Good.Merge.Content;

/// <param name="ProgressVersion">Version of the save format that <c>zones/&lt;id&gt;.json</c> uses.</param>
/// <param name="Completed">Shown while the zone is not installed; otherwise it is counted again from the progress.</param>
/// <param name="Total">See <paramref name="Completed"/>.</param>
public sealed record BackupZoneEntry(string ZoneId, string ContentVersion, int ProgressVersion, int Completed, int Total, string SavedAt);

public sealed record BackupManifest(
    string Type, int FormatVersion, string CreatedAt, string AppVersion, string Tutorial, string? LastZoneId, IReadOnlyList<BackupZoneEntry> Zones, IReadOnlyDictionary<string, string> Files);

public sealed record BackupZone(string ZoneId, string ContentVersion, int Completed, int Total, DateTimeOffset SavedAt, ZoneState State);

/// <param name="Settings">The player's preferences as JSON, already checked against the schema, or null.</param>
public sealed record BackupContent(DateTimeOffset CreatedAt, string AppVersion, string Tutorial, string? LastZoneId, IReadOnlyList<BackupZone> Zones, byte[]? Settings);

/// <summary>Reads and writes .goodmergebackup files: everything Good Merge knows about one player except who they are.</summary>
public static class BackupPackage
{
    public const int FormatVersion = 1;
    private const string SettingsFile = "settings.json";

    public static void Write(Stream target, BackupContent backup)
    {
        ArgumentNullException.ThrowIfNull(backup);
        var files = backup.Zones.ToDictionary(z => PathOf(z.ZoneId), z => SavePackage.WriteProgress(z.State));
        if (backup.Settings is not null)
        {
            files[SettingsFile] = backup.Settings;
        }

        var manifest = new BackupManifest(
            "backup", FormatVersion, Time(backup.CreatedAt), backup.AppVersion, backup.Tutorial, backup.LastZoneId,
            [.. backup.Zones.Select(z => new BackupZoneEntry(z.ZoneId, z.ContentVersion, SavePackage.FormatVersion, z.Completed, z.Total, Time(z.SavedAt)))],
            files.ToDictionary(f => f.Key, f => PackageWriter.Hash(f.Value)));
        files["manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(manifest, PackageJson.Default.BackupManifest);
        PackageWriter.Write(target, files);
    }

    /// <summary>True when the package says it is a backup, whatever its file name is. Nothing else is checked.</summary>
    public static bool IsBackup(IPackageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            var root = StrictJson.Parse(source.Read("manifest.json"), "manifest.json");
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "backup";
        }
        catch (PackageException)
        {
            return false;
        }
    }

    /// <summary>Reads a complete backup. The caller still has to check each zone against the installed content.</summary>
    public static BackupContent Read(IPackageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var root = StrictJson.Parse(ZonePackage.ReadRequired(source, "manifest.json"), "manifest.json");
        if (StrictJson.FormatVersion(root, "backup") is var version && version > FormatVersion)
        {
            throw new PackageException(PackageError.NeedsNewerApp, $"backup version {version} is newer than this app");
        }

        SchemaSet.Validate("backup/manifest", version, root);
        var manifest = StrictJson.Bind(root, "backup/manifest", PackageJson.Default.BackupManifest);
        PackageFiles.RequireExactFiles(source, manifest.Files);
        var expected = manifest.Zones.Select(z => PathOf(z.ZoneId)).ToList();
        if (expected.Distinct().Count() != expected.Count || !manifest.Files.Keys.Where(f => f != SettingsFile).ToHashSet().SetEquals(expected))
        {
            throw new PackageException(PackageError.Invalid, "the zones do not match the files");
        }

        PackageFiles.VerifyHashes(source, manifest.Files);
        byte[]? settings = null;
        if (manifest.Files.ContainsKey(SettingsFile))
        {
            settings = source.Read(SettingsFile);
            SchemaSet.Validate("backup/settings", version, StrictJson.Parse(settings, SettingsFile));
        }

        return new BackupContent(Time(manifest.CreatedAt), manifest.AppVersion, manifest.Tutorial, manifest.LastZoneId, [.. manifest.Zones.Select(ReadZone)], settings);

        BackupZone ReadZone(BackupZoneEntry entry) => entry.ProgressVersion > SavePackage.FormatVersion
            ? throw new PackageException(PackageError.NeedsNewerApp, $"progress version {entry.ProgressVersion} is newer than this app")
            : new BackupZone(entry.ZoneId, entry.ContentVersion, entry.Completed, entry.Total, Time(entry.SavedAt), SavePackage.ReadProgress(source.Read(PathOf(entry.ZoneId)), entry.ProgressVersion));
    }

    private static string PathOf(string zoneId) => $"zones/{zoneId}.json";

    private static string Time(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static DateTimeOffset Time(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time)
            ? time
            : throw new PackageException(PackageError.Invalid, "a date is invalid");
}
