namespace Good.Merge.Engine;

public sealed record PlaythroughReport(bool Completed, int Generated, int Merged, int Recycled, int MaxBoard, ZoneState State);

/// <summary>
/// Plays a zone through the public rules only, to prove that content can be finished and that the board never gets stuck.
/// It is a tester for authors and automated tests, not a hint system or a model of a good player.
/// </summary>
public sealed class AutoPlayer(ZoneEngine engine, Func<ProjectDef, IReadOnlyList<string>, string>? chooseStyle = null)
{
    private readonly ZoneContent _zone = engine.Zone;

    /// <summary>Called with every committed state, for invariant checks.</summary>
    public Action<ZoneState>? Committed { get; init; }

    public PlaythroughReport CompleteZone(ZoneState state, int maxActions = 20_000)
    {
        var maxBoard = 0;
        var actions = 0;
        while (!engine.IsZoneComplete(state) && actions < maxActions)
        {
            var project = engine.NextProject(state);
            if (project is null)
            {
                break;
            }

            var style = chooseStyle?.Invoke(project, project.Decorations) ?? project.Decorations[0];
            state = Commit(engine.SelectConstruction(state, style));
            while (!state.CompletedProjects.Contains(project.Id) && actions++ < maxActions)
            {
                state = Step(state, _zone.DecorationsById[style].Requirements.Where(r => state.Delivered(style, r.Key) < r.Quantity).ToList(), style);
                maxBoard = Math.Max(maxBoard, state.Board.Placements.Count);
            }
        }

        return new PlaythroughReport(engine.IsZoneComplete(state), state.Stat(Statistics.ItemsGenerated), state.Stat(Statistics.MergesCompleted), state.Stat(Statistics.ItemsRecycled), maxBoard, state);
    }

    /// <summary>Works towards a list of requirements until every one is on hand.</summary>
    public ZoneState Gather(ZoneState state, IReadOnlyList<Requirement> requirements, int maxActions = 5_000)
    {
        for (var i = 0; i < maxActions && !engine.Requirements(state, requirements).All(r => r.IsCovered); i++)
        {
            state = Step(state, requirements, null);
        }

        return state;
    }

    private ZoneState Step(ZoneState state, IReadOnlyList<Requirement> outstanding, string? style)
    {
        if (style is not null && engine.Deliver(state, style) is { Success: true } delivered)
        {
            return Commit(delivered);
        }

        // Whatever already satisfies a requirement is set aside; the rest may be merged towards the first missing one.
        var supplies = state.Board.Placements.Where(p => p.ItemId is not null).Select(p => new Supply(p.InstanceId, _zone.ItemsById[p.ItemId!], false)).ToList();
        var reserved = RequirementMatcher.Match([.. outstanding.Select(r => new Demand(r, r.Quantity))], supplies).Select(m => m.Supply.InstanceId).ToHashSet();
        var pool = state.Board.Placements.Where(p => p.ItemId is not null && !reserved.Contains(p.InstanceId)).OrderBy(p => _zone.ItemsById[p.ItemId!].Tier).ToList();
        var costs = Costs(state);
        var missing = engine.Requirements(state, outstanding).First(r => !r.IsCovered).Requirement;
        if (Plan(state, Cheapest(costs, missing), pool, costs) is { } action)
        {
            return Commit(action);
        }

        // The board is full and the plan needs a new item, so something the plan does not use has to go.
        var recyclable = pool.Concat(state.Board.Placements.Where(p => p.ItemId is not null)).First(p => _zone.ItemsById[p.ItemId!].Recyclable);
        return Commit(state.Storage.Free > 0 ? engine.Store(state, recyclable.InstanceId) : engine.Recycle(state, recyclable.InstanceId));
    }

    /// <summary>The next action towards one item, or null when a full board prevents it. Items it relies on leave the pool.</summary>
    private ActionResult? Plan(ZoneState state, string itemId, List<Placement> pool, Dictionary<string, (double Cost, RecipeDef? Recipe)> costs)
    {
        if (costs[itemId].Recipe is not { } recipe)
        {
            var generator = state.Board.Placements.First(p => p.IsGenerator && _zone.GeneratorsById[p.GeneratorId!].Outputs.Any(o => o.ItemId == itemId));
            return state.Board.FirstFree() is null ? null : engine.Generate(state, generator.InstanceId);
        }

        var inputs = recipe.Inputs.SelectMany(i => Enumerable.Repeat(i, i.Quantity)).ToList();
        var found = new List<Placement>();
        var missing = new List<Requirement>();
        foreach (var input in inputs)
        {
            if (pool.Find(p => input.Matches(_zone.ItemsById[p.ItemId!])) is { } item)
            {
                pool.Remove(item);
                found.Add(item);
            }
            else
            {
                missing.Add(input);
            }
        }

        return missing.Count == 0
            ? engine.Drop(state, found[0].InstanceId, found[1].X, found[1].Y)
            : Plan(state, Cheapest(costs, missing[0]), pool, costs);
    }

    private string Cheapest(Dictionary<string, (double Cost, RecipeDef? Recipe)> costs, Requirement requirement) =>
        _zone.Matching(requirement).Where(i => costs.ContainsKey(i.Id)).MinBy(i => costs[i.Id].Cost)!.Id;

    /// <summary>The expected number of generator taps per item with everything unlocked so far, and how to get it.</summary>
    private Dictionary<string, (double Cost, RecipeDef? Recipe)> Costs(ZoneState state)
    {
        var costs = new Dictionary<string, (double Cost, RecipeDef? Recipe)>();
        foreach (var generator in state.Board.Placements.Where(p => p.IsGenerator).Select(p => _zone.GeneratorsById[p.GeneratorId!]))
        {
            Offer(generator.Outputs, 1, null);
        }

        var recipes = _zone.Recipes.Where(r => state.UnlockedRecipes.Contains(r.Id)).ToList();
        bool changed;
        do
        {
            changed = false;
            foreach (var recipe in recipes)
            {
                var inputs = recipe.Inputs.Select(i => (i.Quantity, Items: _zone.Matching(i).Where(m => costs.ContainsKey(m.Id)).ToList())).ToList();
                if (inputs.All(i => i.Items.Count > 0))
                {
                    changed |= Offer(recipe.Outputs, inputs.Sum(i => i.Quantity * i.Items.Min(m => costs[m.Id].Cost)), recipe);
                }
            }
        }
        while (changed);
        return costs;

        bool Offer(IReadOnlyList<WeightedOutput> outputs, double cost, RecipeDef? recipe)
        {
            var improved = false;
            foreach (var output in outputs)
            {
                var expected = cost * outputs.Sum(o => o.Weight) / output.Weight;
                if (!costs.TryGetValue(output.ItemId, out var known) || expected < known.Cost - 1e-9)
                {
                    costs[output.ItemId] = (expected, recipe);
                    improved = true;
                }
            }

            return improved;
        }
    }

    private ZoneState Commit(ActionResult result)
    {
        if (!result.Success)
        {
            throw new InvalidOperationException($"The rules refused an action they offered: {result.Failure}");
        }

        Committed?.Invoke(result.State);
        return result.State;
    }
}
