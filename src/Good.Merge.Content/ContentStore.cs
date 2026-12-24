using System.Text.Json;
using Good.Merge.Engine;

namespace Good.Merge.Content;

/// <param name="Bytes">Size on disk after unpacking.</param>
/// <param name="Bundled">Shipped with the app, so it cannot be removed.</param>
public sealed record InstalledPackage(string Id, string Name, string ContentVersion, long Bytes, bool Bundled)
{
    /// <summary>The zone a theme belongs to; null for zones and global themes.</summary>
    public string? TargetZoneId { get; init; }
}

public sealed record InstalledContent(IReadOnlyList<InstalledPackage> Zones, IReadOnlyList<InstalledPackage> Themes);

/// <summary>What an archive has to be. Comes from the catalog, never from the archive itself.</summary>
public sealed record ExpectedArchive(string Id, string ContentVersion, long SizeBytes, string Sha256);

/// <summary>
/// The content installed on this device, shared by all players. Packages are unpacked into a staging folder, fully checked
/// there and then renamed into place; the index is replaced last. Whatever fails, the previous content stays usable.
/// </summary>
public sealed class ContentStore
{
    private readonly string _root;
    private readonly string _staging;
    private readonly string _indexPath;
    private readonly Lock _gate = new();
    private InstalledContent _index;

    public ContentStore(string root)
    {
        _root = root;
        _staging = Path.Combine(root, "staging");
        _indexPath = Path.Combine(root, "installed.json");
        Directory.CreateDirectory(root);
        _index = ReadIndex();
        CleanUp();
    }

    public InstalledContent Installed
    {
        get
        {
            lock (_gate)
            {
                return _index;
            }
        }
    }

    public long UsedBytes => Installed.Zones.Concat(Installed.Themes).Sum(p => p.Bytes);

    public InstalledPackage? FindZone(string zoneId) => Installed.Zones.FirstOrDefault(z => z.Id == zoneId);

    public InstalledPackage? FindTheme(string packId) => Installed.Themes.FirstOrDefault(t => t.Id == packId);

    public FolderSource OpenZone(string zoneId) => new(Folder("zones", FindZone(zoneId) ?? throw new KeyNotFoundException(zoneId)));

    public FolderSource OpenTheme(string packId) => new(Folder("themes", FindTheme(packId) ?? throw new KeyNotFoundException(packId)));

    public ZoneContent LoadZone(string zoneId) => ZonePackage.Load(OpenZone(zoneId), verifyFiles: false);

    public ThemeContent LoadTheme(string packId) => ThemeContent.Load(OpenTheme(packId), verifyFiles: false);

    /// <summary>A file for a download that is not verified yet. It disappears at the next start if nobody finishes it.</summary>
    public string NewStagingFile()
    {
        Directory.CreateDirectory(_staging);
        return Path.Combine(_staging, Guid.NewGuid().ToString("N") + ".download");
    }

    public InstalledPackage InstallZone(Stream archive, ExpectedArchive? expected = null, bool bundled = false)
    {
        lock (_gate)
        {
            var staged = Unpack(archive, expected);
            try
            {
                var source = new FolderSource(staged);
                var zone = ZonePackage.Load(source, verifyFiles: false);
                Require(expected, zone.ZoneId, zone.Manifest.ContentVersion);
                if (FindZone(zone.ZoneId) is { } current)
                {
                    RequireNewer(current, zone.Manifest.ContentVersion);
                    var breaks = ContentCompatibility.FindBreaks(LoadZone(zone.ZoneId), zone);
                    if (breaks.Count > 0)
                    {
                        throw new PackageException(PackageError.Incompatible, "the update would damage existing progress: " + string.Join("; ", breaks));
                    }

                    bundled |= current.Bundled;
                }

                var package = new InstalledPackage(zone.ZoneId, zone.Text(zone.Zone.NameKey), zone.Manifest.ContentVersion, SizeOf(staged), bundled);
                Commit(staged, "zones", package);
                return package;
            }
            finally
            {
                DeleteFolder(staged);
            }
        }
    }

    public InstalledPackage InstallTheme(Stream archive, ExpectedArchive? expected = null)
    {
        lock (_gate)
        {
            var staged = Unpack(archive, expected);
            try
            {
                var source = new FolderSource(staged);
                var theme = ThemeContent.Load(source, verifyFiles: false);
                Require(expected, theme.Manifest.PackId, theme.Manifest.ContentVersion);
                if (FindTheme(theme.Manifest.PackId) is { } current)
                {
                    RequireNewer(current, theme.Manifest.ContentVersion);
                }

                if (theme.Manifest.IsGlobal)
                {
                    if (theme.Assets.Keys.FirstOrDefault(id => !GlobalAssets.Registry.ContainsKey(id)) is { } unknown)
                    {
                        throw new PackageException(PackageError.Incompatible, $"this app has no global asset '{unknown}'");
                    }
                }
                else if (FindZone(theme.Manifest.TargetZoneId!) is null)
                {
                    throw new PackageException(PackageError.Incompatible, "the zone of this theme is not installed");
                }
                else if (theme.FindMismatch(LoadZone(theme.Manifest.TargetZoneId!), source) is { } mismatch)
                {
                    throw new PackageException(PackageError.Incompatible, "the theme does not fit the installed zone: " + mismatch);
                }

                var package = new InstalledPackage(theme.Manifest.PackId, theme.Manifest.Name, theme.Manifest.ContentVersion, SizeOf(staged), false) { TargetZoneId = theme.Manifest.TargetZoneId };
                Commit(staged, "themes", package);
                return package;
            }
            finally
            {
                DeleteFolder(staged);
            }
        }
    }

    /// <summary>Removes package files only. Progress is stored elsewhere and is never touched here.</summary>
    public void RemoveZone(string zoneId)
    {
        lock (_gate)
        {
            var package = FindZone(zoneId) ?? throw new KeyNotFoundException(zoneId);
            if (package.Bundled)
            {
                throw new InvalidOperationException("The bundled zone cannot be removed.");
            }

            WriteIndex(_index with { Zones = [.. _index.Zones.Where(z => z.Id != zoneId)] });
            DeleteFolder(Path.Combine(_root, "zones", zoneId));
        }
    }

    /// <summary>Drops a damaged installation so that the same version can be installed again.</summary>
    public void Forget(string zoneId)
    {
        lock (_gate)
        {
            WriteIndex(_index with { Zones = [.. _index.Zones.Where(z => z.Id != zoneId)] });
        }
    }

    public void RemoveTheme(string packId)
    {
        lock (_gate)
        {
            _ = FindTheme(packId) ?? throw new KeyNotFoundException(packId);
            WriteIndex(_index with { Themes = [.. _index.Themes.Where(t => t.Id != packId)] });
            DeleteFolder(Path.Combine(_root, "themes", packId));
        }
    }

    /// <summary>Deletes unfinished downloads. Installed packages and progress stay.</summary>
    public long ClearTemporary()
    {
        lock (_gate)
        {
            var bytes = Directory.Exists(_staging) ? SizeOf(_staging) : 0;
            DeleteFolder(_staging);
            return bytes;
        }
    }

    private static void Require(ExpectedArchive? expected, string id, string version)
    {
        if (expected is not null && (expected.Id != id || expected.ContentVersion != version))
        {
            throw new PackageException(PackageError.Invalid, "the package is not the one the catalog describes");
        }
    }

    private static void RequireNewer(InstalledPackage current, string version)
    {
        if (EngineInfo.Compare(version, current.ContentVersion) <= 0)
        {
            throw new PackageException(PackageError.Incompatible, $"version {current.ContentVersion} is already installed");
        }
    }

    private static long SizeOf(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);

    private static void DeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file may still be open in the renderer. The index no longer refers to it and the next start removes it.
        }
    }

    private string Folder(string kind, InstalledPackage package) => Path.Combine(_root, kind, package.Id, package.ContentVersion);

    /// <summary>Checks the archive against the catalog and its own manifest, and writes its files to a new staging folder.</summary>
    private string Unpack(Stream archive, ExpectedArchive? expected)
    {
        ArgumentNullException.ThrowIfNull(archive);
        if (expected is not null)
        {
            archive.Position = 0;
            if (archive.Length != expected.SizeBytes || Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(archive)) != expected.Sha256)
            {
                throw new PackageException(PackageError.Invalid, "the download does not match the catalog");
            }

            archive.Position = 0;
        }

        var staged = Path.Combine(_staging, Guid.NewGuid().ToString("N"));
        try
        {
            using var package = new PackageArchive(archive);

            // Hashes, media and rules are all checked on the archive, so only verified bytes are written.
            Verify(package);
            foreach (var path in package.Files)
            {
                var target = Path.Combine(staged, path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, package.Read(path));
            }

            return staged;
        }
        catch (Exception ex)
        {
            DeleteFolder(staged);
            if (ex is IOException or UnauthorizedAccessException)
            {
                throw new PackageException(PackageError.NoSpace, "the package could not be written", ex);
            }

            throw;
        }
    }

    private static void Verify(PackageArchive package)
    {
        var root = StrictJson.Parse(package.Read("manifest.json"), "manifest.json");
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "theme")
        {
            ThemeContent.Load(package);
        }
        else
        {
            ZonePackage.Load(package);
        }
    }

    private void Commit(string staged, string kind, InstalledPackage package)
    {
        var target = Folder(kind, package);
        DeleteFolder(target);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Directory.Move(staged, target);
        var list = kind == "zones" ? _index.Zones : _index.Themes;
        IReadOnlyList<InstalledPackage> next = [.. list.Where(p => p.Id != package.Id), package];
        WriteIndex(kind == "zones" ? _index with { Zones = next } : _index with { Themes = next });
    }

    private InstalledContent ReadIndex()
    {
        try
        {
            if (File.Exists(_indexPath) && JsonSerializer.Deserialize(File.ReadAllBytes(_indexPath), PackageJson.Default.InstalledContent) is { Zones: { } zones, Themes: { } themes })
            {
                return new InstalledContent(
                    [.. zones.Where(z => Directory.Exists(Folder("zones", z)))],
                    [.. themes.Where(t => Directory.Exists(Folder("themes", t)))]);
            }
        }
        catch (JsonException)
        {
            // Content can always be installed again; progress does not depend on this file.
        }

        return new InstalledContent([], []);
    }

    private void WriteIndex(InstalledContent index)
    {
        AtomicFile.Write(_indexPath, JsonSerializer.SerializeToUtf8Bytes(index, PackageJson.Default.InstalledContent));
        _index = index;
    }

    /// <summary>Removes unfinished work and superseded versions. Runs before anything can be in use.</summary>
    private void CleanUp()
    {
        DeleteFolder(_staging);
        foreach (var (kind, packages) in new[] { ("zones", _index.Zones), ("themes", _index.Themes) })
        {
            var folder = Path.Combine(_root, kind);
            if (!Directory.Exists(folder))
            {
                continue;
            }

            var keep = packages.Select(p => Path.GetFullPath(Folder(kind, p))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var version in Directory.EnumerateDirectories(folder).SelectMany(Directory.EnumerateDirectories).Where(d => !keep.Contains(Path.GetFullPath(d))).ToList())
            {
                DeleteFolder(version);
            }
        }
    }
}
