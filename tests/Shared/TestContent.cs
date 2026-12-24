using Good.Merge.Content;
using Good.Merge.Engine;

namespace Good.Merge.Tests;

/// <summary>Finds the repository's fixtures and the pinned published content.</summary>
public static class TestContent
{
    private static readonly Lazy<ZoneContent> GardenZone = new(() =>
    {
        using var stream = File.OpenRead(StarterPath);
        using var archive = new PackageArchive(stream);
        return ZonePackage.Load(archive, verifyFiles: false);
    });

    private static readonly Lazy<ZoneContent> MinimalZone = new(() => ZonePackage.Load(new FolderSource(Example("minimal-zone"))));

    private static readonly Lazy<ZoneContent> MinimalZone2 = new(() => ZonePackage.Load(new FolderSource(Example("v2/minimal-zone"))));

    public static string Root { get; } = FindRoot();

    public static string StarterPath => Path.Combine(Root, "src/Good.Merge.App/Resources/Raw/starter.goodmerge");

    public static string ChristmasPath => Path.Combine(Root, "tests/content/garden-christmas-1.0.0.goodmergetheme");

    public static ZoneContent Garden => GardenZone.Value;

    public static ZoneContent Minimal => MinimalZone.Value;

    /// <summary>The same zone in format 2, with a decoration that may be mirrored.</summary>
    public static ZoneContent MinimalV2 => MinimalZone2.Value;

    public static string Example(string name) => Path.Combine(Root, "examples", name);

    /// <summary>All files of a fixture folder, ready to be modified and packed again.</summary>
    public static Dictionary<string, byte[]> Files(string example)
    {
        var source = new FolderSource(Example(example));
        return source.Files.ToDictionary(f => f, source.Read);
    }

    /// <summary>Packs files after bringing the manifest hashes up to date, so only the intended defect remains.</summary>
    public static MemoryStream Pack(Dictionary<string, byte[]> files, bool rehash = true)
    {
        if (rehash)
        {
            var manifest = System.Text.Json.Nodes.JsonNode.Parse(files["manifest.json"])!;
            manifest["files"] = new System.Text.Json.Nodes.JsonObject(files.Where(f => f.Key != "manifest.json").Select(f => KeyValuePair.Create(f.Key, (System.Text.Json.Nodes.JsonNode?)PackageWriter.Hash(f.Value))));
            files["manifest.json"] = System.Text.Encoding.UTF8.GetBytes(manifest.ToJsonString());
        }

        var stream = new MemoryStream();
        PackageWriter.Write(stream, files);
        stream.Position = 0;
        return stream;
    }

    public static void Edit(this Dictionary<string, byte[]> files, string path, Action<System.Text.Json.Nodes.JsonNode> change)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(files[path])!;
        change(node);
        files[path] = System.Text.Encoding.UTF8.GetBytes(node.ToJsonString());
    }

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Good.Merge.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("Run the tests from inside the repository.");
    }
}
