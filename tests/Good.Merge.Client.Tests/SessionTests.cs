using Good.Merge.Client;
using Good.Merge.Content;
using Good.Merge.Engine;

namespace Good.Merge.Tests;

public sealed class SessionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("goodmerge").FullName;
    private readonly ContentStore _content;
    private readonly string _zone;

    public SessionTests()
    {
        _content = new ContentStore(Path.Combine(_root, "content"));
        _zone = _content.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone"))).Id;
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Every_action_is_on_disk_before_it_is_visible()
    {
        var session = await Player("a").OpenZoneAsync(_zone);
        var seen = 0;
        session.Changed += (_, e) =>
        {
            seen++;
            Assert.Equal(e.Result.State.Board.Placements.Count, new ProgressStore(Folder("a", "zones")).Load(_zone).State!.Board.Placements.Count);
        };
        for (var i = 0; i < 5; i++)
        {
            Assert.True((await Generate(session))!.Success);
        }

        Assert.Equal(5, seen);
        Assert.Equal(8, (await Player("a").OpenZoneAsync(_zone)).State.Board.Placements.Count);
    }

    [Fact]
    public async Task Players_do_not_share_progress_or_preferences()
    {
        var a = Player("a");
        await Generate(await a.OpenZoneAsync(_zone));
        a.Settings.Update(s => s with { TapToMerge = true });
        var b = Player("b");
        Assert.Empty(b.Progress());
        Assert.False(b.Settings.Current.TapToMerge);
        Assert.Equal(3, (await b.OpenZoneAsync(_zone)).State.Board.Placements.Count);
        Assert.True(Player("a").Settings.Current.TapToMerge);
        Assert.Null(PlayerSession.Peek(Folder("nobody")));
        Assert.False(Directory.Exists(Folder("nobody")));
    }

    [Fact]
    public async Task A_failed_save_holds_everything_until_a_retry_works()
    {
        var player = Player("a");
        var session = await player.OpenZoneAsync(_zone);
        var problems = 0;
        session.SaveProblemChanged += (_, _) => problems++;
        var before = session.State;
        using (new FileStream(Folder("a", "zones", _zone + ".save.tmp"), FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.Null(await Generate(session));
            Assert.Same(before, session.State);
            Assert.True(session.HasSaveProblem);
            Assert.Null(await Generate(session));
            await Assert.ThrowsAsync<IOException>(player.FlushAsync);
        }

        Assert.True(await session.RetryAsync());
        Assert.Equal(2, problems);
        Assert.Equal(4, session.State.Board.Placements.Count);
        Assert.Equal(4, (await Player("a").OpenZoneAsync(_zone)).State.Board.Placements.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(-20)]
    public async Task A_damaged_save_falls_back_to_the_one_before(int position)
    {
        var session = await Player("a").OpenZoneAsync(_zone);
        await Generate(session);
        await Generate(session);
        var path = Folder("a", "zones", _zone + ".save");
        var bytes = File.ReadAllBytes(path);
        bytes[position < 0 ? bytes.Length + position : position] ^= 0x5;
        File.WriteAllBytes(path, bytes);

        var again = await Player("a").OpenZoneAsync(_zone);
        Assert.Equal(SaveCondition.RecoveredFromBackup, again.Condition);
        Assert.Equal(4, again.State.Board.Placements.Count);

        // The next save must not replace the good backup with the damaged file.
        await Generate(again);
        Assert.Equal(5, (await Player("a").OpenZoneAsync(_zone)).State.Board.Placements.Count);
    }

    [Fact]
    public async Task Unreadable_progress_is_reported_and_kept()
    {
        await Player("a").OpenZoneAsync(_zone);
        File.WriteAllText(Folder("a", "zones", _zone + ".save"), "nonsense");
        await Assert.ThrowsAsync<DamagedSaveException>(() => Player("a").OpenZoneAsync(_zone));
        var player = Player("a");
        player.SetAsideDamaged(_zone);
        await player.OpenZoneAsync(_zone);
        Assert.Single(Directory.GetFiles(Folder("a", "zones", "damaged")));
    }

    [Fact]
    public async Task Interrupted_writes_leave_a_usable_save()
    {
        await Generate(await Player("a").OpenZoneAsync(_zone));
        var path = Folder("a", "zones", _zone + ".save");
        File.WriteAllText(path + ".tmp", "half a fi");
        Assert.Equal(4, (await Player("a").OpenZoneAsync(_zone)).State.Board.Placements.Count);
        File.Delete(path);
        var recovered = await Player("a").OpenZoneAsync(_zone);
        Assert.Equal(3, recovered.State.Board.Placements.Count);
    }

    [Fact]
    public async Task Progress_moves_between_players_only_as_an_explicit_file()
    {
        var a = Player("a");
        await Generate(await a.OpenZoneAsync(_zone));
        using var file = new MemoryStream();
        await a.ExportAsync(_zone, file, DateTimeOffset.UnixEpoch);

        var b = Player("b");
        var open = await b.OpenZoneAsync(_zone);
        var candidate = b.CheckImport(file);
        Assert.Equal(ImportProblem.None, candidate.Problem);
        Assert.Equal(3, open.State.Board.Placements.Count);
        await b.ReplaceAsync(candidate);
        Assert.Equal(4, open.State.Board.Placements.Count);
        Assert.Equal(4, (await Player("b").OpenZoneAsync(_zone)).State.Board.Placements.Count);
    }

    [Fact]
    public async Task Bad_imports_are_explained_and_change_nothing()
    {
        var player = Player("a");
        await player.OpenZoneAsync(_zone);
        Assert.Equal(ImportProblem.Invalid, player.CheckImport(new MemoryStream([1, 2, 3])).Problem);

        var files = TestContent.Files("save");
        files["progress.json"][^3] ^= 1;
        Assert.Equal(ImportProblem.Invalid, player.CheckImport(TestContent.Pack(files, rehash: false)).Problem);

        files = TestContent.Files("save");
        files.Edit("progress.json", p => p["board"]!["placements"]![1]!["x"] = 0);
        Assert.Equal(ImportProblem.Invalid, player.CheckImport(TestContent.Pack(files)).Problem);

        files = TestContent.Files("save");
        files.Edit("manifest.json", m => m["zoneId"] = "33333333-3333-4333-8333-333333333333");
        Assert.Equal(ImportProblem.ZoneNotInstalled, player.CheckImport(TestContent.Pack(files)).Problem);
        Assert.Equal(ImportProblem.NeedsNewerZone, player.CheckImport(TestContent.Pack(TestContent.Files("v2/save"))).Problem);
        files.Edit("manifest.json", m => m["formatVersion"] = 9);
        Assert.Equal(ImportProblem.NeedsNewerApp, player.CheckImport(TestContent.Pack(files)).Problem);
        Assert.Equal(3, player.Zone!.State.Board.Placements.Count);
    }

    [Fact]
    public async Task Progress_survives_removing_updating_and_reinstalling_a_zone()
    {
        var player = Player("a");
        await Generate(await player.OpenZoneAsync(_zone));
        _content.RemoveZone(_zone);
        Assert.Single(player.Progress());
        await Assert.ThrowsAnyAsync<KeyNotFoundException>(() => Player("a").OpenZoneAsync(_zone));
        _content.InstallZone(TestContent.Pack(TestContent.Files("v2/minimal-zone")));
        var updated = await Player("a").OpenZoneAsync(_zone);
        Assert.Equal(4, updated.State.Board.Placements.Count);
        await Generate(updated);

        // Now the save is newer than the old zone, which must refuse it instead of dropping data.
        _content.RemoveZone(_zone);
        _content.InstallZone(TestContent.Pack(TestContent.Files("minimal-zone")));
        await Assert.ThrowsAsync<PackageException>(() => Player("a").OpenZoneAsync(_zone));
    }

    [Fact]
    public async Task Reset_affects_only_this_players_progress()
    {
        var a = Player("a");
        await Generate(await a.OpenZoneAsync(_zone));
        a.Settings.Update(s => s with { Music = false });
        await Generate(await Player("b").OpenZoneAsync(_zone));
        a.ResetAll();
        Assert.Null(a.Zone);
        Assert.Empty(a.Progress());
        Assert.Null(a.View.Current.LastZoneId);
        Assert.False(Player("a").Settings.Current.Music);
        Assert.Single(Player("b").Progress());
        Assert.Equal(3, (await a.OpenZoneAsync(_zone)).State.Board.Placements.Count);
    }

    [Fact]
    public void Preferences_survive_and_damage_only_resets_them()
    {
        var player = Player("a");
        player.Settings.Update(s => s.WithTheme("z1", "p1").WithTheme("z2", "p2") with { MusicVolume = 0.25, TextSize = TextSize.ExtraLarge });
        player.View.Update(v => v.With(new ZoneView("z1") { View = PlayView.World, CameraZoom = 1.5 }));
        player = Player("a");
        Assert.Equal((0.25, TextSize.ExtraLarge, "p1", "p2"), (player.Settings.Current.MusicVolume, player.Settings.Current.TextSize, player.Settings.Current.ThemeOf("z1"), player.Settings.Current.ThemeOf("z2")));
        Assert.Null(player.Settings.Current.WithTheme("z1", null).ThemeOf("z1"));
        Assert.Equal(1.5, player.View.Current.Zone("z1").CameraZoom);
        File.WriteAllText(Folder("a", "settings.json"), "{");
        Assert.Equal(new PlayerSettings(), Player("a").Settings.Current);
        Assert.True(File.Exists(Folder("a", "settings.json.damaged")));
    }

    [Fact]
    public void The_starter_is_repaired_when_its_files_are_damaged()
    {
        using var archive = TestContent.Pack(TestContent.Files("minimal-zone"));
        var store = new ContentStore(Path.Combine(_root, "starter"));
        var id = StarterContent.Ensure(store, archive);
        File.Delete(Directory.GetFiles(Path.Combine(_root, "starter"), "items.json", SearchOption.AllDirectories).Single());
        StarterContent.Ensure(store, archive);
        Assert.Equal(id, store.LoadZone(id).ZoneId);
        Assert.True(store.FindZone(id)!.Bundled);
    }

    [Fact]
    public void Tutorial_tips_follow_what_the_player_does()
    {
        var item = new Placement(0, 0, "i", "x", null);
        Assert.Equal(TutorialStep.Generate, Tutorial.Advance(TutorialStep.Generate, [new ItemMoved("i", new Cell(0, 0), new Cell(1, 0))]));
        Assert.Equal(TutorialStep.Merge, Tutorial.Advance(TutorialStep.Generate, [new ItemGenerated("g", item)]));
        Assert.Equal(TutorialStep.Deliver, Tutorial.Advance(TutorialStep.Merge, [new ItemsMerged("r", "a", "b", item, false)]));
        Assert.Equal(TutorialStep.Done, Tutorial.Advance(TutorialStep.Deliver, [new ItemRemoved("i", "x", RemovalReason.Delivered)]));
        Assert.Equal(TutorialStep.Done, Tutorial.Next(TutorialStep.Done));
    }

    [Fact]
    public void Sounds_are_audible_reproducible_and_never_clip()
    {
        foreach (var wav in Enum.GetValues<SoundKind>().Select(SoundSynth.Effect).Append(SoundSynth.Music()))
        {
            MediaInspector.CheckAudio(wav, "sound");
            var peak = Enumerable.Range(22, (wav.Length / 2) - 22).Max(i => Math.Abs((int)BitConverter.ToInt16(wav, i * 2)));
            Assert.InRange(peak, 2000, 30000);
        }

        Assert.Equal(SoundSynth.Music(), SoundSynth.Music());
    }

    private PlayerSession Player(string name) => new(Folder(name), _content, new SeededRandomSource(1));

    private string Folder(params string[] parts) => Path.Combine([_root, "players", .. parts]);

    private static Task<ActionResult?> Generate(ZoneSession session) =>
        session.RunAsync((e, s) => e.Generate(s, s.Board.Placements.First(p => p.IsGenerator).InstanceId));
}
