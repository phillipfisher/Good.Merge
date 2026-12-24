using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Good.Merge.Content;
using Good.Merge.Engine;

namespace Good.Merge.Tests;

public sealed class PackageTests
{
    [Fact]
    public void Published_packages_pass_every_check()
    {
        using var zoneFile = File.OpenRead(TestContent.StarterPath);
        using var zoneArchive = new PackageArchive(zoneFile);
        var zone = ZonePackage.Load(zoneArchive);
        Assert.Equal((30, 23, 26, 61), (zone.Items.Count, zone.Recipes.Count, zone.Decorations.Count, zone.Assets.Count));

        using var themeFile = File.OpenRead(TestContent.ChristmasPath);
        using var themeArchive = new PackageArchive(themeFile);
        var theme = ThemeContent.Load(themeArchive);
        Assert.Equal(28, theme.Assets.Count);
        Assert.Null(theme.FindMismatch(zone, themeArchive));
        Assert.NotNull(theme.FindMismatch(TestContent.Minimal));
    }

    [Theory]
    [InlineData("minimal-zone")]
    [InlineData("v2/minimal-zone")]
    public void Zone_fixtures_load(string name) => Assert.Equal(name[0] == 'v', ZonePackage.Load(new FolderSource(TestContent.Example(name))).DecorationsById["decor.move"].AllowMirror);

    [Fact]
    public void Other_fixtures_load()
    {
        var theme = ThemeContent.Load(new FolderSource(TestContent.Example("minimal-theme")));
        Assert.Null(theme.FindMismatch(TestContent.Minimal));
        Assert.Single(CatalogDocument.Read(File.ReadAllBytes(TestContent.Example("catalog/catalog.json"))).Themes);
        var catalog = CatalogDocument.Read(File.ReadAllBytes(TestContent.Example("v2/catalog/catalog.json")));
        Assert.NotNull(catalog.Zones[0].Preview);
        var save = SavePackage.Read(new FolderSource(TestContent.Example("v2/save")));
        Assert.NotEmpty(save.State.ConstructionContributions);
        Assert.True(save.State.World.Placed.Single().MirrorX);
        Assert.Empty(StateValidator.Validate(TestContent.MinimalV2, save.State));
    }

    [Fact]
    public void Version_1_does_not_accept_version_2_fields()
    {
        var files = TestContent.Files("v2/minimal-zone");
        files.Edit("manifest.json", m => m["formatVersion"] = 1);
        Rejects(files, PackageError.Invalid, "decorations.json");
    }

    [Fact]
    public void Newer_formats_and_engines_ask_for_an_update()
    {
        var files = TestContent.Files("minimal-zone");
        files.Edit("manifest.json", m => m["formatVersion"] = 3);
        Rejects(files, PackageError.NeedsNewerApp);
        files = TestContent.Files("minimal-zone");
        files.Edit("manifest.json", m => m["minimumEngineVersion"] = "1.0.1");
        Rejects(files, PackageError.NeedsNewerApp);
    }

    [Fact]
    public void Tampered_missing_and_extra_files_are_rejected()
    {
        var files = TestContent.Files("minimal-zone");
        files["items.json"] = [.. files["items.json"], (byte)' '];
        Rejects(files, PackageError.Invalid, "checksum", rehash: false);
        files = TestContent.Files("minimal-zone");
        files["notes.txt"] = [1];
        Rejects(files, PackageError.Invalid, "manifest", rehash: false);
        files = TestContent.Files("minimal-zone");
        files.Remove("orders.json");
        Rejects(files, PackageError.Invalid, "manifest", rehash: false);
        Rejects(files, PackageError.Invalid, "orders.json");
    }

    public static TheoryData<string, string, string> BadRules => new()
    {
        { "generators.json", """[0].outputs[0].itemId=item.none""", "unknown output" },
        { "generators.json", """[0].cooldown=5""", "cooldown" },
        { "recipes.json", """[2].inputs[0].itemId=item.none""", "unknown item" },
        { "projects.json", """[0].slotId=slot.none""", "unknown slot" },
        { "projects.json", """[0].prerequisites[0]=project.one""", "cycle" },
        { "decorations.json", """[0].requirements[0].itemId=item.none""", "unknown item" },
        { "layout.json", """slots[0].x=4""", "outside the world" },
        { "layout.json", """freeDecorationAreas[0].x=3""", "outside the world" },
        { "board.json", """initialPlacements[1].x=0""", "used twice" },
        { "orders.json", """[0].rewardIds[0]=reward.none""", "unknown reward" },
        { "challenges.json", """[0].condition.target=3""", "larger than the set" },
        { "zone.json", """thumbnailAssetId=none""", "image asset" },
        { "items.json", """[0].nameKey=missing.text""", "has no text" },
    };

    [Theory]
    [MemberData(nameof(BadRules))]
    public void Broken_rules_are_found(string file, string edit, string expected)
    {
        var files = TestContent.Files("minimal-zone");
        files.Edit(file, root => Set(root, edit));
        Rejects(files, PackageError.Invalid, expected);
    }

    [Fact]
    public void Two_recipes_for_one_pair_are_ambiguous()
    {
        var files = TestContent.Files("minimal-zone");
        files.Edit("recipes.json", r => r.AsArray().Add(JsonNode.Parse("""{"id":"recipe.again","inputs":[{"tag":"fixture","quantity":2}],"outputs":[{"itemId":"item.box","weight":1}]}""")));
        Rejects(files, PackageError.Invalid, "more than one recipe");
    }

    [Fact]
    public void Unreachable_progress_is_found()
    {
        var files = TestContent.Files("minimal-zone");
        files.Edit("recipes.json", r => r.AsArray().RemoveAt(1));
        Rejects(files, PackageError.Invalid, "cannot be completed");
    }

    [Theory]
    [InlineData("{\"a\":1,\"a\":2}")]
    [InlineData("\uFEFF{}")]
    [InlineData("{\"a\":NaN}")]
    [InlineData("{} {}")]
    [InlineData("{/*c*/}")]
    public void Lenient_json_is_rejected(string json) => Assert.Throws<PackageException>(() => StrictJson.Parse(Encoding.UTF8.GetBytes(json), "x"));

    [Theory]
    [InlineData("../evil.json")]
    [InlineData("/evil.json")]
    [InlineData("a//b.json")]
    [InlineData("a/./b.json")]
    [InlineData("c:evil.json")]
    [InlineData("a\\b.json")]
    [InlineData("nul.json")]
    [InlineData("ITEMS.json")]
    public void Unsafe_or_colliding_names_are_rejected(string name)
    {
        var stream = Zip(("manifest.json", 0), ("items.json", 0), (name, 0));
        Assert.Equal(PackageError.Invalid, Assert.Throws<PackageException>(() => new PackageArchive(stream)).Error);
    }

    [Fact]
    public void Links_and_random_bytes_are_rejected()
    {
        Assert.Throws<PackageException>(() => new PackageArchive(Zip(("manifest.json", 0), ("link.json", unchecked((int)0xA1FF0000)))));
        Assert.Throws<PackageException>(() => new PackageArchive(new MemoryStream([1, 2, 3, 4])));
        Assert.Throws<PackageException>(() => new PackageArchive(new MemoryStream(File.ReadAllBytes(TestContent.StarterPath)[..100_000])));
    }

    [Fact]
    public void An_entry_larger_than_it_claims_is_stopped()
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = zip.CreateEntry("manifest.json").Open();
            entry.Write(new byte[1_000_000]);
        }

        // Rewrite the size in the central directory.
        var bytes = stream.ToArray();
        var directory = bytes.AsSpan().LastIndexOf((ReadOnlySpan<byte>)[0x50, 0x4B, 0x01, 0x02]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(directory + 24), 10);
        Assert.Throws<PackageException>(() =>
        {
            using var archive = new PackageArchive(new MemoryStream(bytes));
            archive.Read("manifest.json");
        });
    }

    [Fact]
    public void Damaged_images_are_rejected()
    {
        using var file = File.OpenRead(TestContent.StarterPath);
        using var archive = new PackageArchive(file);
        var png = archive.Read("assets/items/flower.seed.png");
        Assert.Equal((192, 192), MediaInspector.CheckPng(png, "x"));
        Assert.Throws<PackageException>(() => MediaInspector.CheckPng(png.AsSpan(0, png.Length / 2), "x"));
        for (var i = 0; i < png.Length; i += 997)
        {
            var broken = (byte[])png.Clone();
            broken[i] ^= 0x40;
            Assert.Throws<PackageException>(() => MediaInspector.CheckPng(broken, "x"));
        }
    }

    [Fact]
    public void Packing_is_reproducible()
    {
        var files = TestContent.Files("minimal-zone");
        Assert.Equal(TestContent.Pack(files).ToArray(), TestContent.Pack(files).ToArray());
    }

    [Theory]
    [InlineData("zones[0].prerequisites[0]=33333333-3333-4333-8333-333333333333")]
    [InlineData("zones[0].prerequisites[0]=11111111-1111-4111-8111-111111111111")]
    [InlineData("zones[0].url=http://example.invalid/x")]
    [InlineData("themes[0].targetZoneId=33333333-3333-4333-8333-333333333333")]
    public void Inconsistent_catalogs_are_rejected(string edit)
    {
        var node = JsonNode.Parse(File.ReadAllBytes(TestContent.Example("catalog/catalog.json")))!;
        Set(node, edit);
        Assert.Throws<PackageException>(() => CatalogDocument.Read(Encoding.UTF8.GetBytes(node.ToJsonString())));
    }

    private static void Rejects(Dictionary<string, byte[]> files, PackageError error, string message = "", bool rehash = true)
    {
        using var archive = new PackageArchive(TestContent.Pack(files, rehash));
        var ex = Assert.Throws<PackageException>(() => ZonePackage.Load(archive));
        Assert.Equal(error, ex.Error);
        Assert.Contains(message.Split('|'), m => ex.Message.Contains(m, StringComparison.Ordinal));
    }

    /// <summary>Applies "a[0].b=value".</summary>
    private static void Set(JsonNode root, string edit)
    {
        var (path, text) = (edit[..edit.IndexOf('=', StringComparison.Ordinal)], edit[(edit.IndexOf('=', StringComparison.Ordinal) + 1)..]);
        JsonNode value = int.TryParse(text, out var number) ? JsonValue.Create(number) : JsonValue.Create(text);
        var steps = path.Replace("[", ".[", StringComparison.Ordinal).Split('.', StringSplitOptions.RemoveEmptyEntries);
        var node = root;
        foreach (var step in steps[..^1])
        {
            node = step[0] == '[' ? node[int.Parse(step[1..^1])]! : node[step]!;
        }

        if (steps[^1][0] != '[')
        {
            node[steps[^1]] = value;
        }
        else if (int.Parse(steps[^1][1..^1]) is var i && i < node.AsArray().Count)
        {
            node[i] = value;
        }
        else
        {
            node.AsArray().Add(value);
        }
    }

    private static MemoryStream Zip(params (string Name, int Attributes)[] entries)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, attributes) in entries)
            {
                var entry = zip.CreateEntry(name);
                entry.ExternalAttributes = attributes;
                using var s = entry.Open();
                s.Write("{}"u8);
            }
        }

        stream.Position = 0;
        return stream;
    }
}
