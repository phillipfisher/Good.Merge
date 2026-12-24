using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Good.Merge.Content;

/// <summary>Where the files of one package come from: an archive being checked, or an installed folder.</summary>
public interface IPackageSource
{
    IReadOnlyCollection<string> Files { get; }

    /// <summary>Reads one whole file. The path is one of <see cref="Files"/>.</summary>
    byte[] Read(string path);
}

/// <summary>An installed, already verified package folder.</summary>
public sealed class FolderSource : IPackageSource
{
    private readonly string _root;

    public FolderSource(string root)
    {
        _root = Path.GetFullPath(root);
        Files = [.. Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(_root, f).Replace('\\', '/'))];
    }

    public IReadOnlyCollection<string> Files { get; }

    public byte[] Read(string path) => File.ReadAllBytes(PathOf(path));

    public string PathOf(string path) => Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
}

/// <summary>
/// Reads untrusted ZIP packages. Names, entry kinds, counts and sizes are checked from the directory before anything is
/// decompressed, and the actual size is enforced while decompressing, whatever the directory claims.
/// </summary>
public sealed class PackageArchive : IPackageSource, IDisposable
{
    public const int MaxFiles = 4096;
    public const long MaxCompressed = 128L * 1024 * 1024;
    public const long MaxTotal = 256L * 1024 * 1024;
    public const long MaxEntry = 32L * 1024 * 1024;

    private readonly ZipArchive _zip;
    private readonly Dictionary<string, ZipArchiveEntry> _entries = new(StringComparer.Ordinal);
    private long _total;

    public PackageArchive(Stream seekable)
    {
        ArgumentNullException.ThrowIfNull(seekable);
        if (seekable.Length > MaxCompressed)
        {
            throw Bad("the file is too large");
        }

        try
        {
            _zip = new ZipArchive(seekable, ZipArchiveMode.Read, leaveOpen: true, new UTF8Encoding(false, throwOnInvalidBytes: true));
            Index();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or NotSupportedException)
        {
            _zip?.Dispose();
            throw new PackageException(PackageError.Invalid, "the file is not a readable package", ex);
        }
        catch (PackageException)
        {
            _zip?.Dispose();
            throw;
        }
    }

    public IReadOnlyCollection<string> Files => _entries.Keys;

    public byte[] Read(string path)
    {
        var entry = _entries[path];
        try
        {
            using var source = entry.Open();
            using var buffer = new MemoryStream((int)Math.Min(entry.Length, 1024 * 1024));
            var chunk = new byte[81920];
            int read;
            while ((read = source.Read(chunk)) > 0)
            {
                if (buffer.Length + read > Math.Min(MaxEntry, entry.Length))
                {
                    throw Bad($"'{path}' is larger than declared");
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.Length == entry.Length ? buffer.ToArray() : throw Bad($"'{path}' is shorter than declared");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException)
        {
            throw new PackageException(PackageError.Invalid, $"'{path}' is damaged", ex);
        }
    }

    public void Dispose() => _zip.Dispose();

    /// <summary>A relative slash path without anything that could leave the package folder on any platform.</summary>
    public static bool IsSafePath(string path) =>
        path.Length is > 0 and <= 240
        && path.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-' or '/')
        && path.Split('/').All(s => s.Length > 0 && s is not ("." or "..") && !s.EndsWith('.') && !IsWindowsDevice(s));

    private static bool IsWindowsDevice(string segment)
    {
        var name = segment.Split('.')[0].ToUpperInvariant();
        return name is "CON" or "PRN" or "AUX" or "NUL" || (name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) || name.StartsWith("LPT", StringComparison.Ordinal)) && char.IsAsciiDigit(name[3]));
    }

    private static PackageException Bad(string message) => new(PackageError.Invalid, message);

    private void Index()
    {
        var folded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_zip.Entries.Count > MaxFiles * 2)
        {
            throw Bad("the package has too many files");
        }

        foreach (var entry in _zip.Entries)
        {
            var name = entry.FullName;
            if (name.EndsWith('/') && entry.Length == 0)
            {
                if (!IsSafePath(name[..^1]))
                {
                    throw Bad("the package has an unsafe folder name");
                }

                continue;
            }

            if (!IsSafePath(name))
            {
                throw Bad("the package has an unsafe file name");
            }

            // The upper 16 bits hold Unix file modes; only regular files, or none, are acceptable.
            var mode = (entry.ExternalAttributes >> 16) & 0xF000;
            if (mode is not (0 or 0x8000) || entry.IsEncrypted || entry.CompressionMethod is not (ZipCompressionMethod.Stored or ZipCompressionMethod.Deflate))
            {
                throw Bad($"'{name}' is stored in an unsupported way");
            }

            if (!folded.Add(name))
            {
                throw Bad($"'{name}' exists twice");
            }

            _total += entry.Length;
            if (entry.Length > MaxEntry || _total > MaxTotal)
            {
                throw Bad("the package is too large when unpacked");
            }

            _entries.Add(name, entry);
        }

        if (_entries.Count > MaxFiles + 1)
        {
            throw Bad("the package has too many files");
        }

        if (!_entries.ContainsKey("manifest.json"))
        {
            throw Bad("the package has no manifest");
        }
    }
}

/// <summary>Writes byte-for-byte reproducible packages.</summary>
public static class PackageWriter
{
    // The earliest time ZIP can express. Timestamps have no meaning in the format.
    private static readonly DateTimeOffset Epoch = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));

    public static void Write(Stream target, IEnumerable<KeyValuePair<string, byte[]>> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        using var zip = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true, new UTF8Encoding(false));
        foreach (var (path, data) in files.OrderBy(f => f.Key != "manifest.json").ThenBy(f => f.Key, StringComparer.Ordinal))
        {
            if (!PackageArchive.IsSafePath(path))
            {
                throw new ArgumentException($"'{path}' is not a valid package path.", nameof(files));
            }

            var entry = zip.CreateEntry(path, path.EndsWith(".png", StringComparison.Ordinal) ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            entry.LastWriteTime = Epoch;
            using var stream = entry.Open();
            stream.Write(data);
        }
    }
}
