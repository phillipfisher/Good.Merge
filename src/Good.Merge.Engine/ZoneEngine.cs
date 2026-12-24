namespace Good.Merge.Engine;

/// <summary>
/// The rules of the game. Every action takes a state and returns a new one; the given state is never changed,
/// so the caller can persist the result before showing it and keep the old state if that fails.
/// </summary>
public sealed partial class ZoneEngine(ZoneContent zone, IRandomSource random)
{
    public const int MaxSavedLayouts = 50;
    public const int MaxLayoutNameLength = 60;

    public ZoneContent Zone { get; } = zone;

    public ZoneState CreateInitialState()
    {
        var state = new ZoneState
        {
            Board = new BoardState { Width = Zone.Board.Width, Height = Zone.Board.Height, BlockedCells = [.. Zone.Board.BlockedCells] },
            Storage = new StorageState { Capacity = Zone.Board.InitialStorageSlots },
        };
        foreach (var p in Zone.Board.InitialPlacements)
        {
            state.Board.Placements.Add(new Placement(p.X, p.Y, random.NewId(), p.ItemId, p.GeneratorId));
            if (p.GeneratorId is { } generator)
            {
                state.UnlockedGenerators.Add(generator);
            }
            else if (Zone.ItemsById[p.ItemId!].Discoverable)
            {
                state.DiscoveredItems.Add(p.ItemId!);
            }
        }

        return Refresh(state);
    }

    /// <summary>
    /// Brings a restored state up to date with the installed content: newly added recipes, projects and rewards of
    /// already completed projects become available. Nothing the player has is removed.
    /// </summary>
    public ZoneState Refresh(ZoneState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var tx = new Transaction(this, state.Clone());
        tx.State.UnlockedRecipes.UnionWith(Zone.Recipes.Where(r => !Zone.IsRewardGated(r.Id)).Select(r => r.Id));
        foreach (var project in Zone.Projects.Where(p => tx.State.CompletedProjects.Contains(p.Id)))
        {
            tx.Claim("project:" + project.Id, project.FirstCompletionRewards);
        }

        foreach (var challenge in Zone.Challenges.Where(c => tx.State.CompletedChallenges.Contains(c.Id)))
        {
            tx.Claim("challenge:" + challenge.Id, challenge.RewardIds);
        }

        tx.Settle();
        return tx.State;
    }

    public ActionResult Generate(ZoneState state, string generatorInstanceId) => Run(state, tx =>
    {
        if (tx.State.Board.Find(generatorInstanceId) is not { GeneratorId: { } id })
        {
            return ActionFailure.NotFound;
        }

        // Checked before any draw: a full board costs nothing, not even a random number.
        if (tx.State.Board.FirstFree() is not { } cell)
        {
            return ActionFailure.BoardFull;
        }

        var item = Draw(Zone.GeneratorsById[id].Outputs);
        tx.Count(Statistics.ItemsGenerated, item);
        tx.Emit(new ItemGenerated(generatorInstanceId, tx.PutItem(item, cell)));
        return ActionFailure.None;
    });

    /// <summary>What dropping one board occupant on a cell would do. Used for highlights as well as for the action itself.</summary>
    public ActionFailure CheckDrop(ZoneState state, string instanceId, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Board.Find(instanceId) is not { } source)
        {
            return ActionFailure.NotFound;
        }

        if (!state.Board.IsOpen(x, y))
        {
            return ActionFailure.InvalidCell;
        }

        if (source.X == x && source.Y == y)
        {
            return ActionFailure.Unchanged;
        }

        if (source.GeneratorId is { } g && !Zone.GeneratorsById[g].Movable)
        {
            return ActionFailure.NotMovable;
        }

        if (state.Board.At(x, y) is not { } target)
        {
            return ActionFailure.None;
        }

        return RecipeFor(state, source.ItemId, target.ItemId) is null ? ActionFailure.NoRecipe : ActionFailure.None;
    }

    /// <summary>The unlocked recipe for two items, or null.</summary>
    public RecipeDef? RecipeFor(ZoneState state, string? itemA, string? itemB)
    {
        ArgumentNullException.ThrowIfNull(state);
        return itemA is not null && itemB is not null && Zone.FindRecipe(itemA, itemB) is { } recipe && state.UnlockedRecipes.Contains(recipe.Id) ? recipe : null;
    }

    /// <summary>Moves to a free cell, or merges with a compatible item there. The merged item appears on the target cell.</summary>
    public ActionResult Drop(ZoneState state, string instanceId, int x, int y) => Run(state, tx =>
    {
        var failure = CheckDrop(tx.State, instanceId, x, y);
        if (failure != ActionFailure.None)
        {
            return failure;
        }

        var board = tx.State.Board;
        var source = board.Find(instanceId)!;
        if (board.At(x, y) is not { } target)
        {
            board.Placements[board.Placements.IndexOf(source)] = source with { X = x, Y = y };
            tx.Emit(new ItemMoved(instanceId, new Cell(source.X, source.Y), new Cell(x, y)));
            return ActionFailure.None;
        }

        var recipe = RecipeFor(tx.State, source.ItemId, target.ItemId)!;
        var (output, guaranteed) = tx.ResolveOutput(recipe);
        board.Placements.Remove(source);
        board.Placements.Remove(target);
        tx.Count(Statistics.MergesCompleted, recipe.Id);
        if (tx.State.DiscoveredRecipes.Add(recipe.Id))
        {
            tx.Emit(new RecipeDiscovered(recipe.Id));
        }

        var result = tx.PutItem(output, new Cell(x, y));
        tx.Emit(new ItemsMerged(recipe.Id, source.InstanceId, target.InstanceId, result, guaranteed));
        return ActionFailure.None;
    });

    public ActionResult Recycle(ZoneState state, string instanceId) => Run(state, tx =>
    {
        var placement = tx.State.Board.Find(instanceId);
        var stored = tx.State.Storage.Items.Find(i => i.InstanceId == instanceId);
        if ((placement?.ItemId ?? stored?.ItemId) is not { } itemId)
        {
            return placement is null ? ActionFailure.NotFound : ActionFailure.NotRecyclable;
        }

        if (!Zone.ItemsById[itemId].Recyclable)
        {
            return ActionFailure.NotRecyclable;
        }

        tx.Take(instanceId, itemId, RemovalReason.Recycled);
        tx.Count(Statistics.ItemsRecycled, itemId);
        return ActionFailure.None;
    });

    public ActionResult Store(ZoneState state, string instanceId) => Run(state, tx =>
    {
        if (tx.State.Board.Find(instanceId) is not { } placement)
        {
            return ActionFailure.NotFound;
        }

        if (placement.ItemId is not { } itemId)
        {
            return ActionFailure.NotMovable;
        }

        if (tx.State.Storage.Capacity == 0)
        {
            return ActionFailure.StorageLocked;
        }

        if (tx.State.Storage.Free == 0)
        {
            return ActionFailure.StorageFull;
        }

        tx.Take(instanceId, itemId, RemovalReason.Stored);
        tx.State.Storage.Items.Add(new StoredItem(instanceId, itemId));
        return ActionFailure.None;
    });

    /// <summary>Returns a stored item to the first free cell.</summary>
    public ActionResult Retrieve(ZoneState state, string instanceId) => Run(state, tx =>
    {
        if (tx.State.Storage.Items.Find(i => i.InstanceId == instanceId) is not { } stored)
        {
            return ActionFailure.NotFound;
        }

        if (tx.State.Board.FirstFree() is not { } cell)
        {
            return ActionFailure.BoardFull;
        }

        tx.State.Storage.Items.Remove(stored);
        tx.State.Board.Placements.Add(new Placement(cell.X, cell.Y, stored.InstanceId, stored.ItemId, null));
        return ActionFailure.None;
    });

    /// <summary>Chooses the branching outcome that repeated misses eventually guarantee, or clears it with null.</summary>
    public ActionResult SetFocusTarget(ZoneState state, string? itemId) => Run(state, tx =>
    {
        if (itemId is not null && !FocusCandidates(tx.State).Contains(itemId))
        {
            return ActionFailure.NotRelevant;
        }

        tx.State.FocusTargetItemId = itemId;
        return ActionFailure.None;
    });

    private string Draw(IReadOnlyList<WeightedOutput> outputs)
    {
        var total = 0;
        foreach (var o in outputs)
        {
            total = checked(total + o.Weight);
        }

        var roll = random.Next(total);
        foreach (var o in outputs)
        {
            roll -= o.Weight;
            if (roll < 0)
            {
                return o.ItemId;
            }
        }

        throw new InvalidOperationException("The random source returned a value outside its range.");
    }

    private ActionResult Run(ZoneState state, Func<Transaction, ActionFailure> body)
    {
        ArgumentNullException.ThrowIfNull(state);
        var tx = new Transaction(this, state.Clone());
        var failure = body(tx);
        if (failure != ActionFailure.None)
        {
            return new ActionResult(failure, state, []);
        }

        tx.Settle();
        return new ActionResult(ActionFailure.None, tx.State, tx.Events);
    }
}
