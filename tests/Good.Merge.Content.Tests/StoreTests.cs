using Good.Merge.Content;

namespace Good.Merge.Tests;

public sealed class StoreTests : IDisposable
{
    private const string ZoneId = "11111111-1111-4111-8111-111111111111";
    private readonly string _root = Directory.CreateTempSubdirectory("goodmerge").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Installed_content_survives_a_restart_and_removal_is_complete()
    {
        var store = new ContentStore(_root);
        store.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone")));
        var theme = store.InstallTheme(TestContent.Pack(TestContent.Files("minimal-theme")));
        store = new ContentStore(_root);
        Assert.Equal("1.0.0", store.LoadZone(ZoneId).Manifest.ContentVersion);
        Assert.Equal(ZoneId, store.FindTheme(theme.Id)!.TargetZoneId);
        Assert.True(store.UsedBytes > 0);
        store.RemoveTheme(theme.Id);
        store.RemoveZone(ZoneId);
        Assert.Equal(0, new ContentStore(_root).UsedBytes);
        Assert.Empty(Directory.EnumerateFiles(_root, "*.png", SearchOption.AllDirectories));
    }

    [Fact]
    public void The_bundled_zone_cannot_be_removed()
    {
        var store = new ContentStore(_root);
        store.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone")), bundled: true);
        Assert.Throws<InvalidOperationException>(() => store.RemoveZone(ZoneId));
        store.InstallZone(TestContent.Pack(TestContent.Files("v2/minimal-zone")));
        Assert.True(store.FindZone(ZoneId)!.Bundled);
    }

    [Fact]
    public void A_compatible_update_replaces_and_an_older_one_does_not()
    {
        var store = new ContentStore(_root);
        store.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone")));
        store.InstallZone(TestContent.Pack(TestContent.Files("v2/minimal-zone")));
        Assert.Equal("1.1.0", store.LoadZone(ZoneId).Manifest.ContentVersion);
        Assert.Equal(PackageError.Incompatible, Assert.Throws<PackageException>(() => store.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone")))).Error);
        Assert.Single(Directory.GetDirectories(Path.Combine(new DirectoryInfo(_root).FullName, "zones", ZoneId)), d => d.EndsWith("1.1.0", StringComparison.Ordinal));
        _ = new ContentStore(_root);
        Assert.Single(Directory.GetDirectories(Path.Combine(_root, "zones", ZoneId)));
    }

    [Fact]
    public void An_update_that_would_break_saves_is_refused_and_the_old_version_stays()
    {
        var store = new ContentStore(_root);
        store.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone")));
        var files = TestContent.Files("v2/minimal-zone");
        files.Edit("decorations.json", d => d[0]!["requirements"]![0]!["quantity"] = 2);
        Assert.Equal(PackageError.Incompatible, Assert.Throws<PackageException>(() => store.InstallZone(TestContent.Pack(files))).Error);
        Assert.Equal("1.0.0", new ContentStore(_root).LoadZone(ZoneId).Manifest.ContentVersion);
    }

    [Fact]
    public void An_archive_must_be_the_one_the_catalog_announced()
    {
        var store = new ContentStore(_root);
        var archive = TestContent.Pack(TestContent.Files("minimal-zone"));
        var good = new ExpectedArchive(ZoneId, "1.0.0", archive.Length, PackageWriter.Hash(archive.ToArray()));
        Assert.Throws<PackageException>(() => store.InstallZone(archive, good with { Sha256 = new string('0', 64) }));
        Assert.Throws<PackageException>(() => store.InstallZone(archive, good with { SizeBytes = 1 }));
        Assert.Throws<PackageException>(() => store.InstallZone(archive, good with { ContentVersion = "2.0.0" }));
        Assert.Empty(store.Installed.Zones);
        store.InstallZone(archive, good);
        Assert.Single(store.Installed.Zones);
    }

    [Fact]
    public void A_theme_needs_its_zone_and_may_not_contain_gameplay()
    {
        var store = new ContentStore(_root);
        Assert.Equal(PackageError.Incompatible, Assert.Throws<PackageException>(() => store.InstallTheme(TestContent.Pack(TestContent.Files("minimal-theme")))).Error);
        store.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone")));
        var files = TestContent.Files("minimal-theme");
        files.Edit("assets.json", a => a.AsObject().Add("item.unknown", a.AsObject().First().Value!.DeepClone()));
        Assert.Equal(PackageError.Incompatible, Assert.Throws<PackageException>(() => store.InstallTheme(TestContent.Pack(files))).Error);
        Assert.Empty(store.Installed.Themes);
        Assert.Equal(0, store.ClearTemporary());
    }

    [Fact]
    public void An_unfinished_download_is_gone_after_a_restart()
    {
        File.WriteAllBytes(new ContentStore(_root).NewStagingFile(), new byte[100]);
        _ = new ContentStore(_root);
        Assert.False(Directory.Exists(Path.Combine(_root, "staging")));
    }

    [Fact]
    public void A_damaged_index_does_not_stop_the_app()
    {
        File.WriteAllText(Path.Combine(_root, "installed.json"), "{ nonsense");
        Assert.Empty(new ContentStore(_root).Installed.Zones);
    }
}
