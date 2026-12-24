using Good.Merge.Engine;

namespace Good.Merge.Tests;

/// <summary>Uses the synthetic fixture zone, so nothing here can depend on Garden.</summary>
public sealed class RulesTests
{
    private readonly SeededRandomSource _random = new(7);
    private readonly ZoneEngine _engine;
    private ZoneState _state;

    public RulesTests()
    {
        _engine = new ZoneEngine(TestContent.MinimalV2, _random);
        _state = _engine.CreateInitialState();
    }

    [Fact]
    public void The_initial_state_matches_the_published_example()
    {
        var example = Good.Merge.Content.SavePackage.Read(new Good.Merge.Content.FolderSource(TestContent.Example("save"))).State;
        Assert.Equal(example.Board.Placements.Select(p => (p.X, p.Y, p.ItemId, p.GeneratorId)), _state.Board.Placements.Select(p => (p.X, p.Y, p.ItemId, p.GeneratorId)));
        Assert.Equal(example.UnlockedRecipes, _state.UnlockedRecipes);
        Assert.Equal(example.UnlockedProjects, _state.UnlockedProjects);
        Assert.Equal(example.DiscoveredItems, _state.DiscoveredItems);
        Assert.Null(_state.ActiveOrder);
    }

    [Fact]
    public void Generating_fills_the_first_free_cell_in_row_order()
    {
        var result = Do(_engine.Generate(_state, Generator));
        var item = Assert.Single(result.Events.OfType<ItemGenerated>()).Item;
        Assert.Equal((0, 1), (item.X, item.Y));
        Assert.Equal(1, _state.Stat(Statistics.ItemsGenerated));
        Assert.Equal(1, _state.Stat(Statistics.ItemsGenerated, item.ItemId));
    }

    [Fact]
    public void A_full_board_refuses_generation_without_drawing_a_random_number()
    {
        while (_state.Board.FirstFree() is not null)
        {
            Do(_engine.Generate(_state, Generator));
        }

        var draws = _random.Draws;
        var result = _engine.Generate(_state, Generator);
        Assert.Equal(ActionFailure.BoardFull, result.Failure);
        Assert.Same(_state, result.State);
        Assert.Equal(draws, _random.Draws);
    }

    [Fact]
    public void Merging_places_one_new_item_on_the_target()
    {
        Put("item.seed", "item.seed");
        var (a, b) = (Item(0), Item(1));
        var before = _state;
        var result = Do(_engine.Drop(_state, a.InstanceId, b.X, b.Y));
        var merged = Assert.Single(_state.Board.Placements, p => p.ItemId is not null);
        Assert.Equal(("item.sprout", b.X, b.Y), (merged.ItemId, merged.X, merged.Y));
        Assert.DoesNotContain(merged.InstanceId, new[] { a.InstanceId, b.InstanceId });
        Assert.Contains(result.Events, e => e is ItemDiscovered { ItemId: "item.sprout" });
        Assert.Contains("recipe.sprout", _state.DiscoveredRecipes);
        Assert.Equal(2, before.Board.Placements.Count(p => p.ItemId is not null));
    }

    [Fact]
    public void Invalid_drops_change_nothing_and_draw_nothing()
    {
        Put("item.seed", "item.sprout");
        var draws = _random.Draws;
        Assert.Equal(ActionFailure.NoRecipe, _engine.Drop(_state, Item(0).InstanceId, Item(1).X, Item(1).Y).Failure);
        Assert.Equal(ActionFailure.NoRecipe, _engine.Drop(_state, Item(0).InstanceId, 0, 0).Failure);
        Assert.Equal(ActionFailure.InvalidCell, _engine.Drop(_state, Item(0).InstanceId, 3, 0).Failure);
        Assert.Equal(ActionFailure.InvalidCell, _engine.Drop(_state, Item(0).InstanceId, -1, 0).Failure);
        Assert.Equal(ActionFailure.Unchanged, _engine.Drop(_state, Item(0).InstanceId, Item(0).X, Item(0).Y).Failure);
        Assert.Equal(draws, _random.Draws);
    }

    [Fact]
    public void Items_and_generators_move_but_generators_cannot_be_recycled_or_stored()
    {
        Do(_engine.Drop(_state, Generator, 2, 2));
        Assert.Equal((2, 2), (_state.Board.Find(Generator)!.X, _state.Board.Find(Generator)!.Y));
        Assert.Equal(ActionFailure.NotRecyclable, _engine.Recycle(_state, Generator).Failure);
        Assert.Equal(ActionFailure.NotMovable, _engine.Store(_state, Generator).Failure);
    }

    [Fact]
    public void Storage_keeps_the_instance_and_respects_its_capacity()
    {
        Put("item.seed", "item.sprout");
        Assert.Equal(ActionFailure.StorageLocked, _engine.Store(_state, Item(0).InstanceId).Failure);
        _state.Storage.Capacity = 1;
        var id = Item(0).InstanceId;
        Do(_engine.Store(_state, id));
        Assert.Equal(ActionFailure.StorageFull, _engine.Store(_state, Item(0).InstanceId).Failure);
        Do(_engine.Retrieve(_state, id));
        Assert.Empty(_state.Storage.Items);
        Assert.Equal("item.seed", _state.Board.Find(id)!.ItemId);
    }

    [Fact]
    public void Repeated_misses_guarantee_the_focused_outcome_and_then_reset()
    {
        Do(_engine.SelectConstruction(_state, "decor.two"));
        Assert.Equal("item.blue", _state.FocusTargetItemId);
        _state.RandomProtectionCounters.Add(new ProtectionCounter("recipe.branch", "item.blue", 5));
        Put("item.sprout", "item.sprout");
        var draws = _random.Draws;
        var result = Do(_engine.Drop(_state, Item(0).InstanceId, Item(1).X, Item(1).Y));
        Assert.True(result.Events.OfType<ItemsMerged>().Single().Guaranteed);
        Assert.Equal("item.blue", Item(0).ItemId);
        Assert.Equal(draws, _random.Draws);
        Assert.Equal(0, _state.RandomProtectionCounters.Single().Misses);
    }

    [Fact]
    public void Misses_are_counted_per_target_and_survive_changing_the_target()
    {
        Do(_engine.SelectConstruction(_state, "decor.two"));
        var misses = 0;
        for (var i = 0; i < 40; i++)
        {
            Put("item.sprout", "item.sprout");
            Do(_engine.Drop(_state, Item(0).InstanceId, Item(1).X, Item(1).Y));
            misses = Item(0).ItemId == "item.blue" ? 0 : misses + 1;
            Assert.InRange(misses, 0, 5);
            Assert.Equal(misses, _state.RandomProtectionCounters.Single(c => c.TargetItemId == "item.blue").Misses);
        }

        var blue = _state.RandomProtectionCounters.Single(c => c.TargetItemId == "item.blue");
        Do(_engine.SelectConstruction(_state, "decor.one"));
        Assert.Equal("item.red", _state.FocusTargetItemId);
        Put("item.sprout", "item.sprout");
        Do(_engine.Drop(_state, Item(0).InstanceId, Item(1).X, Item(1).Y));
        Assert.Contains(blue, _state.RandomProtectionCounters);
    }

    [Fact]
    public void A_focus_has_to_be_useful()
    {
        Assert.Equal(ActionFailure.NotRelevant, _engine.SetFocusTarget(_state, "item.red").Failure);
        Do(_engine.SelectConstruction(_state, "decor.one"));
        Assert.Equal(ActionFailure.NotRelevant, _engine.SetFocusTarget(_state, "item.blue").Failure);
        Do(_engine.SetFocusTarget(_state, "item.red"));
    }

    [Fact]
    public void The_first_completion_grants_rewards_exactly_once()
    {
        Build("decor.one", "item.red");
        Assert.Equal(1, _state.Storage.Capacity);
        Assert.Equal("decor.one", _state.World.FixedSlots["slot.one"]);
        Assert.True(_engine.IsZoneComplete(_state));

        var renovation = Build("decor.two", "item.blue");
        Assert.True(renovation.Events.OfType<StyleCompleted>().Single().Renovation);
        Assert.DoesNotContain(renovation.Events, e => e is ProjectCompleted or ZoneCompleted);
        Assert.Equal(1, _state.Storage.Capacity);
        Assert.Equal(1, _state.Stat(Statistics.ProjectsCompleted));
        Assert.Equal(2, _state.Stat(Statistics.DecorationsConstructed));

        Do(_engine.ApplyStyle(_state, "decor.one"));
        Assert.Equal("decor.one", _state.World.FixedSlots["slot.one"]);
        Assert.Equal(ActionFailure.Unchanged, _engine.ApplyStyle(_state, "decor.one").Failure);
        Assert.Equal(2, _state.Stat(Statistics.DecorationsConstructed));
        Assert.Equal(ActionFailure.AlreadyOwned, _engine.Deliver(_state, "decor.two").Failure);
    }

    [Fact]
    public void Orders_are_atomic_free_to_skip_and_rewarded_per_instance()
    {
        Assert.Equal(ActionFailure.NotFound, _engine.DeliverOrder(_state).Failure);
        Build("decor.one", "item.red");
        var first = _state.ActiveOrder!;
        Put();
        Assert.Equal(ActionFailure.MissingItems, _engine.DeliverOrder(_state).Failure);
        Do(_engine.SkipOrder(_state));
        Assert.NotEqual(first.InstanceId, _state.ActiveOrder!.InstanceId);
        for (var i = 1; i <= 2; i++)
        {
            Put("item.seed");
            var done = Do(_engine.DeliverOrder(_state));
            Assert.Equal(1, done.Events.OfType<OrderCompleted>().Single().Points);
            Assert.Equal(i, _state.Stat(Statistics.PointsEarned));
            Assert.Equal(i, _state.CompletedOrders.Count);
            Assert.NotNull(_state.ActiveOrder);
        }
    }

    [Fact]
    public void Challenges_complete_once_and_stay_complete()
    {
        Put("item.sprout", "item.sprout");
        for (var i = 0; i < 60 && _state.CompletedChallenges.Count == 0; i++)
        {
            Do(_engine.Drop(_state, Item(0).InstanceId, Item(1).X, Item(1).Y));
            Put("item.sprout", "item.sprout");
        }

        Assert.Contains("challenge.one", _state.CompletedChallenges);
        Assert.DoesNotContain(Do(_engine.Generate(_state, Generator)).Events, e => e is ChallengeCompleted);
    }

    [Fact]
    public void Only_items_near_a_discovery_are_revealed()
    {
        Assert.Equal(["item.sprout"], _engine.NextOutcomes(_state));
        Assert.Equal([60, 40], _engine.RecipesUsing(_state, "item.sprout").Single().Outputs.Select(o => o.Weight));
    }

    private string Generator => _state.Board.Placements.Single(p => p.IsGenerator).InstanceId;

    private Placement Item(int index) => _state.Board.Placements.Where(p => p.ItemId is not null).ElementAt(index);

    /// <summary>Replaces all board items.</summary>
    private void Put(params string[] items)
    {
        _state.Board.Placements.RemoveAll(p => p.ItemId is not null);
        foreach (var item in items)
        {
            var cell = _state.Board.FirstFree()!;
            _state.Board.Placements.Add(new Placement(cell.X, cell.Y, _random.NewId(), item, null));
        }
    }

    private ActionResult Build(string style, string item)
    {
        Put(item);
        return Do(_engine.Deliver(_state, style));
    }

    private ActionResult Do(ActionResult result)
    {
        Assert.Equal(ActionFailure.None, result.Failure);
        _state = result.State;
        Assert.Empty(StateValidator.Validate(_engine.Zone, _state));
        return result;
    }
}
