using Good.Merge.Client;
using Good.Merge.Content;
using Good.Merge.Engine;

namespace Good.Merge.Tests;

public sealed class BackupTests : IDisposable
{
    private const string Other = "33333333-3333-4333-8333-333333333333";
    private readonly string _root = Directory.CreateTempSubdirectory("goodmerge").FullName;
    private readonly ContentStore _content;
    private readonly string _zone;
    private readonly string _garden;

    public BackupTests()
    {
        _content = new ContentStore(Path.Combine(_root, "content"));
        _zone = _content.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone"))).Id;
        using var garden = File.OpenRead(TestContent.StarterPath);
        _garden = _content.InstallZone(garden).Id;
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task A_backup_brings_everything_of_a_player_to_another_device()
    {
        var a = Player("a");
        await Generate(await a.OpenZoneAsync(_garden), 2);
        await Generate(await a.OpenZoneAsync(_zone), 1);
        a.Settings.Update(s => s.WithTheme(_garden, Other) with { Music = false, MusicVolume = 0.25, TextSize = TextSize.Large });
        a.View.Update(v => v with { Tutorial = TutorialStep.Done });
        var file = await Backup(a);

        var b = Player("b");
        b.Settings.Update(s => s with { Language = "en-US" });
        var plan = b.CheckBackup(file);
        Assert.Equal(ImportProblem.None, plan.Problem);
        Assert.Equal(2, plan.Zones.Count);
        Assert.All(plan.Zones, z => Assert.True(z.Suggested && z.Installed && z.Current is null));
        Assert.Empty(b.Progress());
        await b.RestoreAsync(plan, All(plan), settings: true);

        b = Player("b");
        Assert.Equal(a.Settings.Current, b.Settings.Current);
        Assert.Equal((_zone, TutorialStep.Done), (b.View.Current.LastZoneId, b.View.Current.Tutorial));
        foreach (var id in new[] { _garden, _zone })
        {
            Assert.Equal(Bytes((await a.OpenZoneAsync(id)).State), Bytes((await b.OpenZoneAsync(id)).State));
        }

        Assert.All(b.CheckBackup(file).Zones, z => Assert.Equal(RestoreStatus.Same, z.Status));
    }

    [Fact]
    public async Task Only_chosen_zones_and_settings_change()
    {
        var a = Player("a");
        await Generate(await a.OpenZoneAsync(_garden), 1);
        await Generate(await a.OpenZoneAsync(_zone), 1);
        var file = await Backup(a);
        await Generate(a.Zone!, 2);
        await Generate(await a.OpenZoneAsync(_garden), 2);
        var garden = Bytes(a.Zone!.State);
        a.Settings.Update(s => s with { Sound = false });

        await a.RestoreAsync(a.CheckBackup(file), [_zone], settings: false);
        Assert.Null(a.Zone);
        Assert.False(a.Settings.Current.Sound);
        Assert.Equal(garden, Bytes((await a.OpenZoneAsync(_garden)).State));
        Assert.Equal(4, (await a.OpenZoneAsync(_zone)).State.Board.Placements.Count);
    }

    [Fact]
    public async Task Further_progress_on_the_device_is_not_replaced_by_default()
    {
        var a = Player("a");
        await a.OpenZoneAsync(_garden);
        var plan = a.CheckBackup(await Backup(a));
        var zone = Assert.Single(plan.Zones);
        var different = zone with { Status = RestoreStatus.Available };
        Assert.True(different.Suggested);
        Assert.False((different with { Current = zone.Current! with { Completed = 1 } }).Suggested);
        Assert.True((different with { Completed = 2, Current = zone.Current! with { Completed = 1 } }).Suggested);
    }

    [Fact]
    public async Task Progress_of_zones_that_are_not_installed_is_kept_for_later()
    {
        var a = Player("a");
        await Generate(await a.OpenZoneAsync(_zone), 1);
        var file = await Backup(a);
        _content.RemoveZone(_zone);
        Assert.Single(a.CheckBackup(await Backup(a)).Zones);

        var b = Player("b");
        var plan = b.CheckBackup(file);
        Assert.False(Assert.Single(plan.Zones).Installed);
        await b.RestoreAsync(plan, All(plan), settings: true);
        Assert.Null(b.View.Current.LastZoneId);
        _content.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone")));
        Assert.Equal(4, (await b.OpenZoneAsync(_zone)).State.Board.Placements.Count);
    }

    [Fact]
    public async Task Bad_backups_are_explained()
    {
        var player = Player("a");
        await player.OpenZoneAsync(_zone);
        var good = Files(await Backup(player));
        Assert.Equal(ImportProblem.None, Check(_ => { }).Problem);
        Assert.Equal(ImportProblem.Invalid, player.CheckBackup(new MemoryStream([1, 2, 3])).Problem);
        Assert.Equal(ImportProblem.Invalid, player.CheckBackup(TestContent.Pack(TestContent.Files("save"))).Problem);
        Assert.Equal(ImportProblem.Invalid, Check(f => f[$"zones/{_zone}.json"][^3] ^= 1, rehash: false).Problem);
        Assert.Equal(ImportProblem.Invalid, Check(f => f.Remove($"zones/{_zone}.json")).Problem);
        Assert.Equal(ImportProblem.Invalid, Check(f => f[$"zones/{Other}.json"] = f[$"zones/{_zone}.json"]).Problem);
        Assert.Equal(ImportProblem.Invalid, Check(f => f["readme.txt"] = [1]).Problem);
        Assert.Equal(ImportProblem.Invalid, Check(f => f.Edit("settings.json", s => s["musicVolume"] = 7)).Problem);
        Assert.Equal(ImportProblem.Invalid, Check(f => f.Edit("manifest.json", m => m["name"] = "Somebody")).Problem);
        Assert.Equal(ImportProblem.NeedsNewerApp, Check(f => f.Edit("manifest.json", m => m["formatVersion"] = 2)).Problem);
        Assert.Equal(ImportProblem.NeedsNewerApp, Check(f => f.Edit("manifest.json", m => m["zones"]![0]!["progressVersion"] = 9)).Problem);
        Assert.Equal(RestoreStatus.NeedsNewerZone, Check(f => f.Edit("manifest.json", m => m["zones"]![0]!["contentVersion"] = "9.0.0")).Zones[0].Status);
        var invalid = Check(f => f.Edit($"zones/{_zone}.json", p => p["board"]!["placements"]![1]!["x"] = 0));
        Assert.Equal(RestoreStatus.Invalid, invalid.Zones[0].Status);

        // Choosing it anyway must not get it in.
        var before = Bytes(player.Zone!.State);
        await player.RestoreAsync(invalid, All(invalid), settings: false);
        Assert.Equal(before, Bytes((await Player("a").OpenZoneAsync(_zone)).State));

        RestorePlan Check(Action<Dictionary<string, byte[]>> change, bool rehash = true)
        {
            var files = good.ToDictionary(f => f.Key, f => f.Value.ToArray());
            change(files);
            return player.CheckBackup(TestContent.Pack(files, rehash));
        }
    }

    [Fact]
    public async Task Preferences_from_other_app_versions_are_tolerated()
    {
        var player = Player("a");
        player.Settings.Update(s => s with { Haptics = false, Language = "en-US" });
        var files = Files(await Backup(player));
        files["settings.json"] = """{"sound":false,"somethingNew":[1]}"""u8.ToArray();
        await player.RestoreAsync(player.CheckBackup(TestContent.Pack(files)), [], settings: true);
        Assert.Equal(new PlayerSettings { Haptics = false, Sound = false }, player.Settings.Current);
    }

    [Fact]
    public async Task A_failed_restore_changes_nothing()
    {
        var a = Player("a");
        await Generate(await a.OpenZoneAsync(_garden), 1);
        await Generate(await a.OpenZoneAsync(_zone), 1);
        var file = await Backup(a);
        await Generate(a.Zone!, 1);
        a.Settings.Update(s => s with { Sound = false });
        var plan = a.CheckBackup(file);

        // The second zone cannot be written, after the first one already was.
        var broken = plan with { Zones = [.. plan.Zones.Where(z => z.Backup.ZoneId == _zone), plan.Zones[0] with { Status = RestoreStatus.Available, Backup = plan.Zones[0].Backup with { ZoneId = "no/such/../folder?*\0" } }] };
        await Assert.ThrowsAnyAsync<Exception>(() => a.RestoreAsync(broken, All(broken), settings: true));
        Assert.False(a.Settings.Current.Sound);
        Assert.Equal(5, (await Player("a").OpenZoneAsync(_zone)).State.Board.Placements.Count);
        Assert.Equal(["zones"], Directory.GetDirectories(Folder("a")).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_restore_that_was_cut_off_is_undone_at_the_next_start(bool newFolderIsReady)
    {
        await Generate(await Player("a").OpenZoneAsync(_zone), 1);
        Directory.Move(Folder("a", "zones"), Folder("a", "zones.old"));
        if (newFolderIsReady)
        {
            Directory.CreateDirectory(Folder("a", "zones.new"));
        }

        var player = Player("a");
        Assert.Equal(4, (await player.OpenZoneAsync(_zone)).State.Board.Placements.Count);
        Assert.Equal(["zones"], Directory.GetDirectories(Folder("a")).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Damaged_progress_is_reported_and_the_rest_is_backed_up()
    {
        var player = Player("a");
        await player.OpenZoneAsync(_garden);
        await player.OpenZoneAsync(_zone);
        File.WriteAllText(Folder("a", "zones", _garden + ".save"), "nonsense");
        var file = new MemoryStream();
        Assert.Equal([_garden], await player.BackupAsync(file, "1.0.0", DateTimeOffset.UnixEpoch));
        Assert.Equal(_zone, Assert.Single(player.CheckBackup(file).Zones).Backup.ZoneId);
    }

    [Fact]
    public async Task Backups_are_told_apart_from_saves_and_contain_no_names()
    {
        var player = Player("somebody");
        await player.OpenZoneAsync(_zone);
        var file = await Backup(player);
        using (var archive = new PackageArchive(file))
        {
            Assert.True(BackupPackage.IsBackup(archive));
        }

        using var save = new PackageArchive(TestContent.Pack(TestContent.Files("save")));
        Assert.False(BackupPackage.IsBackup(save));
        Assert.All(Files(file).Values, f => Assert.DoesNotContain("somebody", System.Text.Encoding.UTF8.GetString(f), StringComparison.Ordinal));
    }

    [Fact]
    public void The_example_is_valid()
    {
        using var archive = new PackageArchive(TestContent.Pack(TestContent.Files("backup"), rehash: false));
        Assert.Single(BackupPackage.Read(archive).Zones);
    }

    private static async Task<MemoryStream> Backup(PlayerSession player)
    {
        var file = new MemoryStream();
        Assert.Empty(await player.BackupAsync(file, "1.0.0", DateTimeOffset.UnixEpoch));
        return file;
    }

    private static Dictionary<string, byte[]> Files(MemoryStream file)
    {
        using var archive = new PackageArchive(file);
        return archive.Files.ToDictionary(f => f, archive.Read);
    }

    private static List<string> All(RestorePlan plan) => [.. plan.Zones.Select(z => z.Backup.ZoneId)];

    private static string Bytes(ZoneState state) => System.Text.Encoding.UTF8.GetString(SavePackage.WriteProgress(state));

    private static async Task Generate(ZoneSession session, int times)
    {
        for (var i = 0; i < times; i++)
        {
            Assert.True((await session.RunAsync((e, s) => e.Generate(s, s.Board.Placements.First(p => p.IsGenerator).InstanceId)))!.Success);
        }
    }

    private PlayerSession Player(string name) => new(Folder(name), _content, new SeededRandomSource(1));

    private string Folder(params string[] parts) => Path.Combine([_root, "players", .. parts]);
}
