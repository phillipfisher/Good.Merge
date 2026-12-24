namespace Good.Merge.Engine;

public enum StyleStatus
{
    Locked,
    NotBuilt,
    InProgress,
    Owned,
    Current,
}

/// <summary>One line of a requirement list as the player sees it.</summary>
/// <param name="Available">Items on hand that a delivery would assign to this line now.</param>
/// <param name="OnHand">All matching items on hand, including ones another line would use.</param>
public sealed record RequirementStatus(Requirement Requirement, int Delivered, int Available, int OnHand)
{
    public bool IsComplete => Delivered >= Requirement.Quantity;

    public bool IsCovered => Delivered + Available >= Requirement.Quantity;
}

public sealed partial class ZoneEngine
{
    public StyleStatus StatusOf(ZoneState state, string decorationId)
    {
        ArgumentNullException.ThrowIfNull(state);
        var project = Zone.ProjectByStyle[decorationId];
        if (state.OwnedPermanentStyles.Contains(decorationId))
        {
            return state.World.FixedSlots.GetValueOrDefault(project.SlotId) == decorationId ? StyleStatus.Current : StyleStatus.Owned;
        }

        return CheckBuildable(state, decorationId) != ActionFailure.None ? StyleStatus.Locked
            : state.ConstructionContributions.Exists(c => c.DecorationId == decorationId) ? StyleStatus.InProgress
            : StyleStatus.NotBuilt;
    }

    public IReadOnlyList<RequirementStatus> StyleRequirements(ZoneState state, string decorationId)
    {
        ArgumentNullException.ThrowIfNull(state);
        var style = Zone.DecorationsById[decorationId];
        return Describe(state, style.Requirements, r => state.Delivered(style.Id, r.Key));
    }

    public IReadOnlyList<RequirementStatus> Requirements(ZoneState state, IReadOnlyList<Requirement> requirements) => Describe(state, requirements, _ => 0);

    /// <summary>True when a movable decoration may be built once the materials are there.</summary>
    public bool IsDecorationAvailable(ZoneState state, DecorationDef decoration)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(decoration);
        return PrerequisitesMet(state, decoration) && (!Zone.IsRewardGated(decoration.Id) || state.UnlockedDecorations.Contains(decoration.Id));
    }

    public bool IsZoneComplete(ZoneState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Zone.Zone.CompletionProjectIds.All(state.CompletedProjects.Contains);
    }

    public int CompletedMainProjects(ZoneState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Zone.Zone.CompletionProjectIds.Count(state.CompletedProjects.Contains);
    }

    /// <summary>The main project to suggest next, in authored order.</summary>
    public ProjectDef? NextProject(ZoneState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Zone.Projects.FirstOrDefault(p => state.UnlockedProjects.Contains(p.Id) && !state.CompletedProjects.Contains(p.Id));
    }

    /// <summary>True when the player can act on a project or the order right now; drives the small dot on Projects.</summary>
    public bool HasDeliverable(ZoneState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.ActiveOrder is { } order && Requirements(state, Zone.OrdersById[order.OrderId].Requirements).All(r => r.IsCovered))
        {
            return true;
        }

        IEnumerable<string> styles = state.ActiveConstruction is { } active
            ? [active.DecorationId]
            : Zone.Projects.Where(p => state.UnlockedProjects.Contains(p.Id) && !state.CompletedProjects.Contains(p.Id)).SelectMany(p => p.Decorations);
        return styles.Any(s => CheckBuildable(state, s) == ActionFailure.None && StyleRequirements(state, s).Any(r => r.Available > 0 && !r.IsComplete));
    }

    public static int ChallengeProgress(ZoneState state, ChallengeDef challenge)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(challenge);
        var c = challenge.Condition;
        return c.Type switch
        {
            "itemsDiscovered" => c.ItemIds!.Count(state.DiscoveredItems.Contains),
            "recipesDiscovered" => c.RecipeIds!.Count(state.DiscoveredRecipes.Contains),
            // Discovery totals come from the sets, so the starting items count as well.
            _ when c.Statistic == Statistics.ItemsDiscovered => Discovered(state.DiscoveredItems, c.FilterId),
            _ when c.Statistic == Statistics.RecipesDiscovered => Discovered(state.DiscoveredRecipes, c.FilterId),
            _ => state.Stat(c.Statistic!, c.FilterId),
        };

        static int Discovered(HashSet<string> set, string? filter) => filter is null ? set.Count : set.Contains(filter) ? 1 : 0;
    }

    /// <summary>Board instances that the given item could merge with.</summary>
    public IReadOnlyList<string> MergeTargets(ZoneState state, string instanceId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Board.Find(instanceId) is { ItemId: { } itemId }
            ? [.. state.Board.Placements.Where(p => p.InstanceId != instanceId && RecipeFor(state, itemId, p.ItemId) is not null).Select(p => p.InstanceId)]
            : [];
    }

    /// <summary>True when any two items on the board can merge.</summary>
    public bool HasMerge(ZoneState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var counts = state.Board.Placements.Where(p => p.ItemId is not null).GroupBy(p => p.ItemId!).ToDictionary(g => g.Key, g => g.Count());
        return counts.Keys.Any(a => counts.Keys.Any(b => (a != b || counts[a] > 1) && RecipeFor(state, a, b) is not null));
    }

    /// <summary>Recipes that produce an item, for "How to make it".</summary>
    public IReadOnlyList<RecipeDef> RecipesProducing(ZoneState state, string itemId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return [.. Zone.Recipes.Where(r => state.UnlockedRecipes.Contains(r.Id) && r.Outputs.Any(o => o.ItemId == itemId))];
    }

    /// <summary>Recipes that use an item, for its immediate outcomes.</summary>
    public IReadOnlyList<RecipeDef> RecipesUsing(ZoneState state, string itemId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Zone.ItemsById.TryGetValue(itemId, out var item)
            ? [.. Zone.Recipes.Where(r => state.UnlockedRecipes.Contains(r.Id) && r.Inputs.Any(i => i.Matches(item)))]
            : [];
    }

    /// <summary>Undiscovered items one merge away from something discovered; the collection may name these but nothing further.</summary>
    public IReadOnlySet<string> NextOutcomes(ZoneState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Zone.Recipes
            .Where(r => state.UnlockedRecipes.Contains(r.Id) && r.Inputs.All(i => Zone.Matching(i).Any(m => state.DiscoveredItems.Contains(m.Id))))
            .SelectMany(r => r.Outputs).Select(o => o.ItemId)
            .Where(id => !state.DiscoveredItems.Contains(id))
            .ToHashSet();
    }

    /// <summary>Branching outcomes that lead towards something the player is currently asked for.</summary>
    public IReadOnlyList<string> FocusCandidates(ZoneState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return FocusCandidates(state, ConstructionDemand(state).Concat(OrderDemand(state)));
    }

    /// <summary>Every item the unlocked generators and recipes can eventually produce.</summary>
    public IReadOnlySet<string> Obtainable(IReadOnlySet<string> generators, IReadOnlySet<string> recipes)
    {
        var items = Zone.Generators.Where(g => generators.Contains(g.Id)).SelectMany(g => g.Outputs).Select(o => o.ItemId).ToHashSet();
        bool changed;
        do
        {
            changed = false;
            foreach (var recipe in Zone.Recipes.Where(r => recipes.Contains(r.Id)))
            {
                if (recipe.Inputs.All(i => Zone.Matching(i).Any(m => items.Contains(m.Id))))
                {
                    foreach (var output in recipe.Outputs)
                    {
                        changed |= items.Add(output.ItemId);
                    }
                }
            }
        }
        while (changed);
        return items;
    }

    private IReadOnlyList<OrderDef> EligibleOrders(ZoneState state)
    {
        var candidates = Zone.Orders.Where(o => o.Prerequisites.All(state.CompletedProjects.Contains)
            && (o.Repeatable || !state.CompletedOrders.Exists(c => c.OrderId == o.Id))).ToList();
        if (candidates.Count == 0)
        {
            return candidates;
        }

        var obtainable = Obtainable(state.UnlockedGenerators, state.UnlockedRecipes);
        return [.. candidates.Where(o => o.Requirements.All(r => Zone.Matching(r).Any(i => obtainable.Contains(i.Id))))];
    }

    private IReadOnlyList<string> FocusCandidates(ZoneState state, IEnumerable<Requirement> demand)
    {
        var wanted = new Queue<string>(demand.SelectMany(Zone.Matching).Select(i => i.Id));
        var needed = new HashSet<string>(wanted);
        while (wanted.TryDequeue(out var id))
        {
            foreach (var input in RecipesProducing(state, id).SelectMany(r => r.Inputs).SelectMany(Zone.Matching))
            {
                if (needed.Add(input.Id))
                {
                    wanted.Enqueue(input.Id);
                }
            }
        }

        return [.. Zone.Recipes
            .Where(r => r.RandomProtection is not null && state.UnlockedRecipes.Contains(r.Id))
            .SelectMany(r => r.Outputs).Select(o => o.ItemId).Where(needed.Contains).Distinct()];
    }

    private IEnumerable<Requirement> ConstructionDemand(ZoneState state) =>
        state.ActiveConstruction is { } active && Zone.DecorationsById.TryGetValue(active.DecorationId, out var style)
            ? style.Requirements.Where(r => state.Delivered(style.Id, r.Key) < r.Quantity)
            : [];

    private IReadOnlyList<Requirement> OrderDemand(ZoneState state) => state.ActiveOrder is { } order ? Zone.OrdersById[order.OrderId].Requirements : [];

    /// <summary>
    /// Drops a focus that no longer helps, and picks one when the selected construction (or else the order) needs exactly
    /// one of a recipe's outcomes. A requirement that accepts any of them gets no automatic focus; the player may still choose.
    /// </summary>
    private void RefreshFocus(ZoneState state)
    {
        if (state.FocusTargetItemId is { } current && FocusCandidates(state).Contains(current))
        {
            return;
        }

        state.FocusTargetItemId = Only(ConstructionDemand(state)) ?? Only(OrderDemand(state));

        string? Only(IEnumerable<Requirement> demand)
        {
            var candidates = FocusCandidates(state, demand);
            return Zone.Recipes
                .Where(r => r.RandomProtection is not null)
                .Select(r => r.Outputs.Select(o => o.ItemId).Where(candidates.Contains).ToList())
                .FirstOrDefault(outputs => outputs.Count == 1)?[0];
        }
    }

    private RequirementStatus[] Describe(ZoneState state, IReadOnlyList<Requirement> requirements, Func<Requirement, int> delivered)
    {
        var supplies = Supplies(state);
        var match = RequirementMatcher.Match([.. requirements.Select(r => new Demand(r, r.Quantity - delivered(r)))], supplies);
        return [.. requirements.Select((r, i) => new RequirementStatus(r, delivered(r), match.Count(m => m.Demand == i), supplies.Count(s => r.Matches(s.Item))))];
    }
}
