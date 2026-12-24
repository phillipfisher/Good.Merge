using Good.Merge.Content;
using Good.Merge.Engine;

namespace Good.Merge.Tests;

/// <summary>The published starter zone, played through the public rules.</summary>
public sealed class GardenTests
{
    [Fact]
    public void Garden_has_no_content_issues() => Assert.Empty(ZoneValidator.Validate(TestContent.Garden));

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Every_combination_of_styles_can_be_finished(int seed)
    {
        // 40 seeds with a different mix of styles each; every committed state must be a valid, restorable save.
        var random = new Random(seed);
        var engine = new ZoneEngine(TestContent.Garden, new SeededRandomSource(seed));
        var player = new AutoPlayer(engine, (_, styles) => styles[random.Next(styles.Count)])
        {
            Committed = s => Assert.Empty(StateValidator.Validate(TestContent.Garden, s)),
        };
        var report = player.CompleteZone(engine.CreateInitialState());
        Assert.True(report.Completed);
        Assert.Equal(6, report.State.Storage.Capacity);
        Assert.Equal(3, report.State.Board.Placements.Count(p => p.IsGenerator));
        Assert.InRange(report.MaxBoard, 1, 36);
    }

    public static IEnumerable<TheoryDataRow<int>> Seeds() => Enumerable.Range(1, 40).Select(i => new TheoryDataRow<int>(i));

    [Fact]
    public void After_completion_every_style_decoration_and_order_is_attainable()
    {
        var engine = new ZoneEngine(TestContent.Garden, new SeededRandomSource(5));
        var player = new AutoPlayer(engine);
        var state = player.CompleteZone(engine.CreateInitialState()).State;
        foreach (var style in TestContent.Garden.Projects.SelectMany(p => p.Decorations).Where(d => !state.OwnedPermanentStyles.Contains(d)))
        {
            state = engine.SelectConstruction(state, style).State;
            state = player.Gather(state, TestContent.Garden.DecorationsById[style].Requirements);
            state = Ok(engine.Deliver(state, style));
        }

        foreach (var extra in TestContent.Garden.Decorations.Where(d => d.IsMovable))
        {
            state = player.Gather(state, extra.Requirements);
            state = Ok(engine.BuildDecoration(state, extra.Id));
        }

        var delivered = new HashSet<string>();
        while (delivered.Count < TestContent.Garden.Orders.Count)
        {
            var order = state.ActiveOrder!.OrderId;
            state = player.Gather(state, TestContent.Garden.OrdersById[order].Requirements);
            state = Ok(engine.DeliverOrder(state));
            delivered.Add(order);
        }

        Assert.Equal(18, state.OwnedPermanentStyles.Count);
        Assert.Equal(8, state.OwnedDecorations.Count);
        Assert.Contains("challenge.combinations", state.CompletedChallenges);
        Assert.Empty(StateValidator.Validate(TestContent.Garden, state));
    }

    [Fact]
    public void Partial_deliveries_are_kept_per_style_and_never_count_twice()
    {
        var engine = new ZoneEngine(TestContent.Garden, new SeededRandomSource(3));
        var state = Stage("project.pavilion", engine);
        state = With(state, "material.kit");
        state = Ok(engine.Deliver(state, "decor.pavilion.gazebo"));
        Assert.Equal(1, state.Delivered("decor.pavilion.gazebo", "material.kit"));
        Assert.Equal(StyleStatus.InProgress, engine.StatusOf(state, "decor.pavilion.gazebo"));
        Assert.Equal(ActionFailure.NothingToDeliver, engine.Deliver(state, "decor.pavilion.gazebo").Failure);

        state = With(state, "material.kit");
        state = Ok(engine.Deliver(state, "decor.pavilion.pergola"));
        Assert.Equal(1, state.Delivered("decor.pavilion.gazebo", "material.kit"));
        Assert.Equal(1, state.Delivered("decor.pavilion.pergola", "material.kit"));
        Assert.Empty(StateValidator.Validate(TestContent.Garden, state));

        state = With(state, "material.kit", "flower.rose-display");
        var done = engine.Deliver(state, "decor.pavilion.gazebo");
        Assert.Contains(done.Events, e => e is ZoneCompleted);
        Assert.DoesNotContain(done.State.ConstructionContributions, c => c.DecorationId == "decor.pavilion.gazebo");
        Assert.Contains(done.State.ConstructionContributions, c => c.DecorationId == "decor.pavilion.pergola");
    }

    [Fact]
    public void A_renovation_keeps_the_old_structure_until_the_last_item()
    {
        var engine = new ZoneEngine(TestContent.Garden, new SeededRandomSource(3));
        var state = Stage("project.fountain", engine);
        state = With(state, "material.kit");
        state = Ok(engine.Deliver(state, "decor.greenhouse.modern"));
        Assert.Equal("decor.greenhouse.victorian", state.World.FixedSlots["slot.greenhouse"]);
        state = With(state, "vegetable.carrot-basket");
        state = Ok(engine.Deliver(state, "decor.greenhouse.modern"));
        Assert.Equal("decor.greenhouse.modern", state.World.FixedSlots["slot.greenhouse"]);
        Assert.Equal(6, state.Storage.Capacity);
    }

    [Fact]
    public void Decorations_are_placed_moved_stored_and_restored_without_being_copied()
    {
        var engine = new ZoneEngine(TestContent.Garden, new SeededRandomSource(9));
        var state = Stage("project.pavilion", engine);
        state = With(state, "material.frame", "material.building", "crafted.flower-box");
        state = Ok(engine.BuildDecoration(state, "decor.extra.bench"));
        state = Ok(engine.BuildDecoration(state, "decor.extra.planter"));
        Assert.Equal(ActionFailure.MissingItems, engine.BuildDecoration(state, "decor.extra.table").Failure);
        var (bench, planter) = (state.OwnedDecorations[0].InstanceId, state.OwnedDecorations[1].InstanceId);

        Assert.Equal(ActionFailure.Occupied, engine.Place(state, bench, 9, 9).Failure);
        Assert.Equal(ActionFailure.OutsideArea, engine.Place(state, bench, 0, 15).Failure);
        Assert.Equal(ActionFailure.MirrorNotAllowed, engine.Place(state, bench, 1, 15, mirrorX: true).Failure);
        state = Ok(engine.Place(state, bench, 1, 15));
        Assert.Equal(ActionFailure.Occupied, engine.Place(state, planter, 2, 15).Failure);
        state = Ok(engine.Place(state, planter, 3, 15));
        state = Ok(engine.Place(state, bench, 2, 16));
        Assert.Equal(ActionFailure.None, engine.CheckPlacement(state, bench, 2, 16));
        Assert.Equal(2, state.Stat(Statistics.DecorationsPlaced));

        state = Ok(engine.SaveLayout(state, "  Morning garden "));
        Assert.Equal("Morning garden", state.SavedLayouts.Single().Name);
        state = Ok(engine.PutAway(state, bench));
        state = Ok(engine.Place(state, planter, 5, 17));
        state = Ok(engine.RestoreLayout(state, state.SavedLayouts[0].Id));
        Assert.Equal([(bench, 2, 16), (planter, 3, 15)], state.World.Placed.Select(p => (p.InstanceId, p.X, p.Y)).Order());
        Assert.Equal(2, state.OwnedDecorations.Count);

        state.SavedLayouts[0].World.Placed.Add(new PlacedDecoration(Guid.NewGuid().ToString(), 6, 15));
        var refused = engine.RestoreLayout(state, state.SavedLayouts[0].Id);
        Assert.Equal(ActionFailure.InvalidLayout, refused.Failure);
        Assert.Same(state, refused.State);
        Assert.Equal(ActionFailure.InvalidName, engine.SaveLayout(state, "  ").Failure);
    }

    [Fact]
    public void A_generator_reward_waits_for_room()
    {
        var engine = new ZoneEngine(TestContent.Garden, new SeededRandomSource(2));
        var state = engine.CreateInitialState();
        state = With(state, ["flower.tulip-bunch", "flower.seedling", .. Enumerable.Repeat("flower.rose", 33)]);

        // Delivery frees two cells and the generator takes one, so the board is filled again before the reward arrives.
        state = Ok(engine.Deliver(state, "decor.flowers.tulip"));
        Assert.Contains(state.Board.Placements, p => p.GeneratorId == "generator.materials");

        state = engine.CreateInitialState();
        state.Storage.Capacity = 2;
        state.Storage.Items.Add(new StoredItem(Guid.NewGuid().ToString(), "flower.tulip-bunch"));
        state.Storage.Items.Add(new StoredItem(Guid.NewGuid().ToString(), "flower.seedling"));
        state = With(state, [.. Enumerable.Repeat("flower.rose", 35)]);
        state = Ok(engine.Deliver(state, "decor.flowers.tulip"));
        Assert.Single(state.PendingRewards);
        Assert.DoesNotContain(state.Board.Placements, p => p.GeneratorId == "generator.materials");
        Assert.Empty(StateValidator.Validate(TestContent.Garden, state));
        state = Ok(engine.Recycle(state, state.Board.Placements.First(p => p.ItemId is not null).InstanceId));
        Assert.Empty(state.PendingRewards);
        Assert.Contains(state.Board.Placements, p => p.GeneratorId == "generator.materials");
    }

    [Fact]
    public void Saves_round_trip_and_version_1_saves_load_without_partial_deliveries()
    {
        var engine = new ZoneEngine(TestContent.Garden, new SeededRandomSource(4));
        var state = With(Stage("project.pavilion", engine), "material.kit");
        state = Ok(engine.Deliver(state, "decor.pavilion.gazebo"));
        var bytes = SavePackage.WriteProgress(state);
        Assert.Equal(bytes, SavePackage.WriteProgress(SavePackage.ReadProgress(bytes, 2)));
        var error = Assert.Throws<PackageException>(() => SavePackage.ReadProgress(bytes, 1));
        Assert.Contains("constructionContributions", error.Message, StringComparison.Ordinal);

        var old = SavePackage.Read(new FolderSource(TestContent.Example("save")));
        Assert.Empty(old.State.ConstructionContributions);
        Assert.Empty(StateValidator.Validate(TestContent.Minimal, old.State));
    }

    private static ZoneState Ok(ActionResult result)
    {
        Assert.Equal(ActionFailure.None, result.Failure);
        return result.State;
    }

    /// <summary>A real playthrough stopped as soon as the given project is unlocked.</summary>
    private static ZoneState Stage(string projectId, ZoneEngine engine)
    {
        ZoneState? found = null;
        new AutoPlayer(engine) { Committed = s => found ??= s.UnlockedProjects.Contains(projectId) ? s : null }.CompleteZone(engine.CreateInitialState());
        return found!;
    }

    private static ZoneState With(ZoneState state, params string[] items)
    {
        var copy = state.Clone();
        copy.Board.Placements.RemoveAll(p => p.ItemId is not null);
        foreach (var item in items)
        {
            var cell = copy.Board.FirstFree()!;
            copy.Board.Placements.Add(new Placement(cell.X, cell.Y, Guid.NewGuid().ToString(), item, null));
        }

        return copy;
    }
}
