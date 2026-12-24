namespace Good.Merge.Engine;

public sealed partial class ZoneEngine
{
    /// <summary>Selects the permanent style the player is working on, or clears the selection with null.</summary>
    public ActionResult SelectConstruction(ZoneState state, string? decorationId) => Run(state, tx =>
    {
        if (decorationId is null)
        {
            tx.State.ActiveConstruction = null;
            return ActionFailure.None;
        }

        var failure = CheckBuildable(tx.State, decorationId);
        if (failure == ActionFailure.None)
        {
            if (tx.State.ActiveConstruction?.DecorationId != decorationId)
            {
                // A focus chosen for the previous style would otherwise survive as long as any order could use it.
                tx.State.FocusTargetItemId = null;
            }

            tx.State.ActiveConstruction = new ActiveConstruction(decorationId, Zone.ProjectByStyle[decorationId].Id);
        }

        return failure;
    });

    /// <summary>
    /// Delivers whatever fits to one permanent style. Items and credits change together. The last item completes the
    /// style and, the first time, the project with its rewards. Until then an existing structure stays in place.
    /// </summary>
    public ActionResult Deliver(ZoneState state, string decorationId) => Run(state, tx =>
    {
        var failure = CheckBuildable(tx.State, decorationId);
        if (failure != ActionFailure.None)
        {
            return failure;
        }

        var style = Zone.DecorationsById[decorationId];
        var project = Zone.ProjectByStyle[decorationId];
        var match = MatchStyle(tx.State, style);
        if (match.Count == 0 && style.Requirements.Any(r => tx.State.Delivered(style.Id, r.Key) < r.Quantity))
        {
            return ActionFailure.NothingToDeliver;
        }

        tx.State.ActiveConstruction = new ActiveConstruction(style.Id, project.Id);
        foreach (var (supply, demand) in match)
        {
            tx.Take(supply.InstanceId, supply.Item.Id, RemovalReason.Delivered);
            var requirement = style.Requirements[demand];
            var index = tx.State.ConstructionContributions.FindIndex(c => c.DecorationId == style.Id && c.Key == requirement.Key);
            if (index < 0)
            {
                tx.State.ConstructionContributions.Add(new Contribution(style.Id, requirement.ItemId, requirement.Tag, 1));
            }
            else
            {
                var credit = tx.State.ConstructionContributions[index];
                tx.State.ConstructionContributions[index] = credit with { Delivered = credit.Delivered + 1 };
            }
        }

        if (style.Requirements.All(r => tx.State.Delivered(style.Id, r.Key) >= r.Quantity))
        {
            tx.State.ConstructionContributions.RemoveAll(c => c.DecorationId == style.Id);
            tx.State.OwnedPermanentStyles.Add(style.Id);
            tx.State.ActiveConstruction = null;
            tx.Count(Statistics.DecorationsConstructed, style.Id);
            Show(tx, project, style);
        }

        return ActionFailure.None;
    });

    /// <summary>Shows a style the player already owns. Free, immediate and repeatable.</summary>
    public ActionResult ApplyStyle(ZoneState state, string decorationId) => Run(state, tx =>
    {
        if (!Zone.ProjectByStyle.TryGetValue(decorationId, out var project))
        {
            return ActionFailure.NotFound;
        }

        if (!tx.State.OwnedPermanentStyles.Contains(decorationId))
        {
            return ActionFailure.NotOwned;
        }

        if (tx.State.World.FixedSlots.GetValueOrDefault(project.SlotId) == decorationId)
        {
            return ActionFailure.Unchanged;
        }

        Show(tx, project, Zone.DecorationsById[decorationId]);
        return ActionFailure.None;
    });

    /// <summary>Builds one movable decoration. All materials are consumed at once, or none.</summary>
    public ActionResult BuildDecoration(ZoneState state, string decorationId) => Run(state, tx =>
    {
        if (!Zone.DecorationsById.TryGetValue(decorationId, out var decoration) || !decoration.IsMovable)
        {
            return ActionFailure.NotFound;
        }

        if (!IsDecorationAvailable(tx.State, decoration))
        {
            return ActionFailure.Locked;
        }

        if (!TryConsume(tx, decoration.Requirements))
        {
            return ActionFailure.MissingItems;
        }

        var owned = new OwnedDecoration(random.NewId(), decoration.Id);
        tx.State.OwnedDecorations.Add(owned);
        tx.Count(Statistics.DecorationsConstructed, decoration.Id);
        tx.Emit(new DecorationBuilt(owned.InstanceId, decoration.Id));
        return ActionFailure.None;
    });

    /// <summary>Places an owned decoration, or moves it when it is already placed.</summary>
    public ActionResult Place(ZoneState state, string instanceId, int x, int y, bool mirrorX = false) => Run(state, tx =>
    {
        var failure = CheckPlacement(tx.State, instanceId, x, y, mirrorX);
        if (failure != ActionFailure.None)
        {
            return failure;
        }

        var placed = new PlacedDecoration(instanceId, x, y) { MirrorX = mirrorX };
        var index = tx.State.World.Placed.FindIndex(p => p.InstanceId == instanceId);
        if (index < 0)
        {
            tx.State.World.Placed.Add(placed);
            tx.Count(Statistics.DecorationsPlaced, tx.State.OwnedDecorations.Find(d => d.InstanceId == instanceId)!.DecorationId);
        }
        else
        {
            tx.State.World.Placed[index] = placed;
        }

        return ActionFailure.None;
    });

    /// <summary>Validates a pose without changing anything. The decoration itself never blocks its own move.</summary>
    public ActionFailure CheckPlacement(ZoneState state, string instanceId, int x, int y, bool mirrorX = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.OwnedDecorations.Find(d => d.InstanceId == instanceId) is not { } owned
            ? ActionFailure.NotOwned
            : CheckPose(state.World, state.OwnedDecorations, owned, new PlacedDecoration(instanceId, x, y) { MirrorX = mirrorX });
    }

    /// <summary>Returns a placed decoration to the inventory. The same instance stays owned.</summary>
    public ActionResult PutAway(ZoneState state, string instanceId) => Run(state, tx =>
        tx.State.World.Placed.RemoveAll(p => p.InstanceId == instanceId) == 0 ? ActionFailure.NotFound : ActionFailure.None);

    public ActionResult SaveLayout(ZoneState state, string name) => Run(state, tx =>
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxLayoutNameLength || trimmed.Any(char.IsControl))
        {
            return ActionFailure.InvalidName;
        }

        if (tx.State.SavedLayouts.Count >= MaxSavedLayouts)
        {
            return ActionFailure.TooMany;
        }

        tx.State.SavedLayouts.Add(new SavedLayout(random.NewId(), trimmed, tx.State.World.Clone()));
        return ActionFailure.None;
    });

    /// <summary>Applies a snapshot completely or not at all. Decorations it does not mention return to the inventory.</summary>
    public ActionResult RestoreLayout(ZoneState state, string layoutId) => Run(state, tx =>
    {
        if (tx.State.SavedLayouts.Find(l => l.Id == layoutId) is not { } layout)
        {
            return ActionFailure.NotFound;
        }

        if (!IsLayoutValid(tx.State, layout.World))
        {
            return ActionFailure.InvalidLayout;
        }

        tx.State.World = layout.World.Clone();
        return ActionFailure.None;
    });

    public ActionResult DeleteLayout(ZoneState state, string layoutId) => Run(state, tx =>
        tx.State.SavedLayouts.RemoveAll(l => l.Id == layoutId) == 0 ? ActionFailure.NotFound : ActionFailure.None);

    /// <summary>Checks ownership, slots and every footprint of a world or snapshot.</summary>
    public bool IsLayoutValid(ZoneState state, WorldState world)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(world);
        foreach (var (slot, style) in world.FixedSlots)
        {
            if (!state.OwnedPermanentStyles.Contains(style) || !Zone.ProjectByStyle.TryGetValue(style, out var project) || project.SlotId != slot)
            {
                return false;
            }
        }

        var seen = new HashSet<string>();
        return world.Placed.All(p => seen.Add(p.InstanceId)
            && state.OwnedDecorations.Find(d => d.InstanceId == p.InstanceId) is { } owned
            && CheckPose(world, state.OwnedDecorations, owned, p) == ActionFailure.None);
    }

    public ActionResult DeliverOrder(ZoneState state) => Run(state, tx =>
    {
        if (tx.State.ActiveOrder is not { } active)
        {
            return ActionFailure.NotFound;
        }

        var order = Zone.OrdersById[active.OrderId];
        if (!TryConsume(tx, order.Requirements))
        {
            return ActionFailure.MissingItems;
        }

        tx.State.ActiveOrder = null;
        tx.State.CompletedOrders.Add(active);
        tx.Count(Statistics.OrdersCompleted, order.Id);
        var rewards = tx.Claim("order:" + active.InstanceId, order.RewardIds);
        tx.Emit(new OrderCompleted(order.Id, rewards.Where(r => r.Type == "awardPoints").Sum(r => r.Quantity)));
        return ActionFailure.None;
    });

    /// <summary>Replaces the optional order. There is no cost, and a different one is offered whenever possible.</summary>
    public ActionResult SkipOrder(ZoneState state) => Run(state, tx =>
    {
        if (tx.State.ActiveOrder is not { } active)
        {
            return ActionFailure.NotFound;
        }

        tx.State.ActiveOrder = null;
        tx.EnsureOrder(active.OrderId);
        return ActionFailure.None;
    });

    private void Show(Transaction tx, ProjectDef project, DecorationDef style)
    {
        var first = tx.State.CompletedProjects.Add(project.Id);
        tx.State.World.FixedSlots[project.SlotId] = style.Id;
        tx.Emit(new StyleCompleted(style.Id, project.Id, !first));
        if (!first)
        {
            return;
        }

        tx.Count(Statistics.ProjectsCompleted, project.Id);
        var rewards = tx.Claim("project:" + project.Id, project.FirstCompletionRewards);
        tx.Emit(new ProjectCompleted(project.Id, style.Id, rewards));
        if (Zone.Zone.CompletionProjectIds.Contains(project.Id) && Zone.Zone.CompletionProjectIds.All(tx.State.CompletedProjects.Contains))
        {
            tx.Emit(new ZoneCompleted());
        }
    }

    private bool TryConsume(Transaction tx, IReadOnlyList<Requirement> requirements)
    {
        var match = RequirementMatcher.Match([.. requirements.Select(r => new Demand(r, r.Quantity))], Supplies(tx.State));
        if (match.Count != requirements.Sum(r => (long)r.Quantity))
        {
            return false;
        }

        foreach (var (supply, _) in match)
        {
            tx.Take(supply.InstanceId, supply.Item.Id, RemovalReason.Delivered);
        }

        return true;
    }

    /// <summary>Everything deliverable: the board first, then storage; lower tiers first so valuable items are kept.</summary>
    private List<Supply> Supplies(ZoneState state) =>
    [
        .. state.Board.Placements.Where(p => p.ItemId is not null).OrderBy(p => p.Y).ThenBy(p => p.X)
            .Select(p => new Supply(p.InstanceId, Zone.ItemsById[p.ItemId!], false))
            .Concat(state.Storage.Items.Select(i => new Supply(i.InstanceId, Zone.ItemsById[i.ItemId], true)))
            .OrderBy(s => s.Item.Tier),
    ];

    private IReadOnlyList<(Supply Supply, int Demand)> MatchStyle(ZoneState state, DecorationDef style) =>
        RequirementMatcher.Match([.. style.Requirements.Select(r => new Demand(r, r.Quantity - state.Delivered(style.Id, r.Key)))], Supplies(state));

    private ActionFailure CheckBuildable(ZoneState state, string decorationId)
    {
        if (!Zone.ProjectByStyle.TryGetValue(decorationId, out var project))
        {
            return ActionFailure.NotFound;
        }

        if (state.OwnedPermanentStyles.Contains(decorationId))
        {
            return ActionFailure.AlreadyOwned;
        }

        if (state.CompletedProjects.Contains(project.Id) && !project.RenovationAllowed)
        {
            return ActionFailure.RenovationNotAllowed;
        }

        return PrerequisitesMet(state, Zone.DecorationsById[decorationId]) ? ActionFailure.None : ActionFailure.Locked;
    }

    private bool PrerequisitesMet(ZoneState state, DecorationDef decoration) =>
        decoration.Prerequisites.All(state.CompletedProjects.Contains)
        && (decoration.IsMovable || (Zone.ProjectByStyle.TryGetValue(decoration.Id, out var project) && state.UnlockedProjects.Contains(project.Id)));

    private ActionFailure CheckPose(WorldState world, List<OwnedDecoration> ownedDecorations, OwnedDecoration owned, PlacedDecoration pose)
    {
        var decoration = Zone.DecorationsById[owned.DecorationId];
        if (pose.MirrorX && !decoration.AllowMirror)
        {
            return ActionFailure.MirrorNotAllowed;
        }

        var rect = new CellRect(pose.X, pose.Y, decoration.Footprint!.Width, decoration.Footprint.Height);
        if (Zone.Layout.Slots.Any(s => s.Rect.Overlaps(rect)))
        {
            return ActionFailure.Occupied;
        }

        foreach (var other in world.Placed)
        {
            if (other.InstanceId != pose.InstanceId && ownedDecorations.Find(d => d.InstanceId == other.InstanceId) is { } o)
            {
                var size = Zone.DecorationsById[o.DecorationId].Footprint!;
                if (new CellRect(other.X, other.Y, size.Width, size.Height).Overlaps(rect))
                {
                    return ActionFailure.Occupied;
                }
            }
        }

        return Zone.Layout.FreeDecorationAreas.Any(a => a.Contains(rect)) ? ActionFailure.None : ActionFailure.OutsideArea;
    }
}
