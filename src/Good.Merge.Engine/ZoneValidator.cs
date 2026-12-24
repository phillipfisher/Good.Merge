namespace Good.Merge.Engine;

public enum IssueSeverity
{
    Warning,
    Error,
}

public sealed record ContentIssue(IssueSeverity Severity, string Where, string Message)
{
    public override string ToString() => $"{Severity}: {Where}: {Message}";
}

/// <summary>
/// The cross-file rules of docs/formats/GOODMERGE.md that JSON Schema cannot express: references, graphs, geometry,
/// ambiguity and stage-by-stage reachability. Run it only on documents that already match their schema.
/// </summary>
public static class ZoneValidator
{
    private static readonly HashSet<string> KnownRewards =
        ["unlockGenerator", "unlockRecipe", "unlockDecoration", "unlockProject", "addStorageSlots", "awardPoints", "expandBoard", "unblockCells", "grantItems"];

    public static IReadOnlyList<ContentIssue> Validate(ZoneContent zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var issues = new List<ContentIssue>();
        Identity(zone, issues);
        Board(zone, issues);
        Items(zone, issues);
        Projects(zone, issues);
        Rewards(zone, issues);
        Layout(zone, issues);
        Texts(zone, issues);
        if (!issues.Exists(i => i.Severity == IssueSeverity.Error))
        {
            // Only meaningful, and only safe to compute, when every reference resolves.
            Reachability(zone, issues);
        }

        return issues;
    }

    private static void Error(List<ContentIssue> issues, string where, string message) => issues.Add(new(IssueSeverity.Error, where, message));

    private static void Identity(ZoneContent zone, List<ContentIssue> issues)
    {
        Unique("items", zone.Items.Select(x => x.Id));
        Unique("generators", zone.Generators.Select(x => x.Id));
        Unique("recipes", zone.Recipes.Select(x => x.Id));
        Unique("projects", zone.Projects.Select(x => x.Id));
        Unique("decorations", zone.Decorations.Select(x => x.Id));
        Unique("orders", zone.Orders.Select(x => x.Id));
        Unique("challenges", zone.Challenges.Select(x => x.Id));
        Unique("rewards", zone.Rewards.Select(x => x.Id));
        Unique("layout slots", zone.Layout.Slots.Select(x => x.Id));
        if (!zone.Manifest.SupportedLocales.Contains(zone.Manifest.DefaultLocale))
        {
            Error(issues, "manifest", "supportedLocales must contain defaultLocale");
        }

        foreach (var id in zone.Zone.CompletionProjectIds.Where(id => !zone.ProjectsById.ContainsKey(id)))
        {
            Error(issues, "zone", $"unknown completion project '{id}'");
        }

        void Unique(string kind, IEnumerable<string> ids)
        {
            foreach (var group in ids.GroupBy(x => x).Where(g => g.Count() > 1))
            {
                Error(issues, kind, $"duplicate ID '{group.Key}'");
            }
        }
    }

    private static void Board(ZoneContent zone, List<ContentIssue> issues)
    {
        var board = zone.Board;
        var used = new HashSet<Cell>();
        foreach (var cell in board.BlockedCells)
        {
            if (cell.X >= board.Width || cell.Y >= board.Height)
            {
                Error(issues, "board", $"blocked cell {cell.X},{cell.Y} is outside the board");
            }

            used.Add(cell);
        }

        foreach (var p in board.InitialPlacements)
        {
            if (p.X >= board.Width || p.Y >= board.Height)
            {
                Error(issues, "board", $"placement {p.X},{p.Y} is outside the board");
            }

            if (!used.Add(new Cell(p.X, p.Y)))
            {
                Error(issues, "board", $"cell {p.X},{p.Y} is used twice");
            }

            if (p.ItemId is { } item && !zone.ItemsById.ContainsKey(item))
            {
                Error(issues, "board", $"unknown item '{item}'");
            }

            if (p.GeneratorId is { } generator && !zone.GeneratorsById.ContainsKey(generator))
            {
                Error(issues, "board", $"unknown generator '{generator}'");
            }
        }

        var starting = board.InitialPlacements.Select(p => p.GeneratorId).OfType<string>().ToList();
        if (starting.Count == 0)
        {
            Error(issues, "board", "the initial board needs a generator");
        }

        if (starting.Distinct().Count() != starting.Count)
        {
            Error(issues, "board", "a generator may be placed only once");
        }

        if (used.Count >= board.Width * board.Height)
        {
            Error(issues, "board", "the initial board needs a free cell");
        }
    }

    private static void Items(ZoneContent zone, List<ContentIssue> issues)
    {
        foreach (var item in zone.Items)
        {
            Image(zone, issues, item.Id, item.AssetId);
        }

        foreach (var generator in zone.Generators)
        {
            Image(zone, issues, generator.Id, generator.AssetId);
            Outputs(generator.Id, generator.Outputs);
            if (zone.Items.Count > 0 && generator.Outputs.All(o => zone.ItemsById.TryGetValue(o.ItemId, out var i) && !i.Recyclable))
            {
                Error(issues, generator.Id, "at least one output must be recyclable, or a full board could become permanent");
            }
        }

        foreach (var recipe in zone.Recipes)
        {
            Outputs(recipe.Id, recipe.Outputs);
            foreach (var input in recipe.Inputs)
            {
                Selector(zone, issues, recipe.Id, input);
            }
        }

        foreach (var (a, b) in zone.AmbiguousPairs)
        {
            Error(issues, "recipes", $"more than one recipe accepts '{a}' with '{b}'");
        }

        void Outputs(string where, IReadOnlyList<WeightedOutput> outputs)
        {
            if (outputs.Sum(o => (long)o.Weight) > int.MaxValue)
            {
                Error(issues, where, "the output weights add up to more than 2147483647");
            }

            if (outputs.Select(o => o.ItemId).Distinct().Count() != outputs.Count)
            {
                Error(issues, where, "an output item is listed twice");
            }

            foreach (var o in outputs.Where(o => !zone.ItemsById.ContainsKey(o.ItemId)))
            {
                Error(issues, where, $"unknown output item '{o.ItemId}'");
            }
        }
    }

    private static void Projects(ZoneContent zone, List<ContentIssue> issues)
    {
        var slots = new HashSet<string>();
        var styles = new HashSet<string>();
        foreach (var project in zone.Projects)
        {
            if (!zone.SlotsById.ContainsKey(project.SlotId))
            {
                Error(issues, project.Id, $"unknown slot '{project.SlotId}'");
            }

            if (!slots.Add(project.SlotId))
            {
                Error(issues, project.Id, $"slot '{project.SlotId}' already belongs to another project");
            }

            Prerequisites(project.Id, project.Prerequisites);
            RewardIds(project.Id, project.FirstCompletionRewards);
            foreach (var id in project.Decorations)
            {
                if (!zone.DecorationsById.TryGetValue(id, out var style) || style.IsMovable)
                {
                    Error(issues, project.Id, $"'{id}' is not a fixed-slot decoration");
                }

                if (!styles.Add(id))
                {
                    Error(issues, project.Id, $"'{id}' already belongs to another project");
                }
            }
        }

        foreach (var decoration in zone.Decorations)
        {
            Image(zone, issues, decoration.Id, decoration.AssetId);
            Prerequisites(decoration.Id, decoration.Prerequisites);
            RequirementList(decoration.Id, decoration.Requirements);
            if (!decoration.IsMovable && !styles.Contains(decoration.Id))
            {
                Error(issues, decoration.Id, "a fixed-slot decoration must belong to a project");
            }

            if (decoration.Footprint is { } f && !zone.Layout.FreeDecorationAreas.Any(a => a.Width >= f.Width && a.Height >= f.Height))
            {
                Error(issues, decoration.Id, "the footprint fits no free decoration area");
            }
        }

        foreach (var order in zone.Orders)
        {
            Prerequisites(order.Id, order.Prerequisites);
            RequirementList(order.Id, order.Requirements);
            RewardIds(order.Id, order.RewardIds);
        }

        if (zone.Orders.Sum(o => (long)o.Weight) > int.MaxValue)
        {
            Error(issues, "orders", "the weights add up to more than 2147483647");
        }

        foreach (var challenge in zone.Challenges)
        {
            RewardIds(challenge.Id, challenge.RewardIds);
            var c = challenge.Condition;
            foreach (var id in (c.ItemIds ?? []).Where(id => !zone.ItemsById.ContainsKey(id)).Concat((c.RecipeIds ?? []).Where(id => !zone.RecipesById.ContainsKey(id))))
            {
                Error(issues, challenge.Id, $"unknown ID '{id}'");
            }

            if ((c.ItemIds ?? c.RecipeIds) is { } set && c.Target > set.Count)
            {
                Error(issues, challenge.Id, "the target is larger than the set");
            }

            if (c.FilterId is { } filter && !FilterExists(zone, c.Statistic!, filter))
            {
                Error(issues, challenge.Id, $"'{filter}' is not a valid filter for {c.Statistic}");
            }
        }

        Cycles();

        void Prerequisites(string where, IReadOnlyList<string> ids)
        {
            foreach (var id in ids.Where(id => !zone.ProjectsById.ContainsKey(id)))
            {
                Error(issues, where, $"unknown prerequisite project '{id}'");
            }
        }

        void RewardIds(string where, IReadOnlyList<string> ids)
        {
            foreach (var id in ids.Where(id => !zone.RewardsById.ContainsKey(id)))
            {
                Error(issues, where, $"unknown reward '{id}'");
            }
        }

        void RequirementList(string where, IReadOnlyList<Requirement> requirements)
        {
            foreach (var r in requirements)
            {
                Selector(zone, issues, where, r);
            }

            // Partial deliveries are credited to a selector, so it has to identify one line.
            if (requirements.Select(r => r.Key).Distinct().Count() != requirements.Count)
            {
                Error(issues, where, "the same item or tag is required twice; combine the quantities");
            }
        }

        void Cycles()
        {
            var done = new HashSet<string>();
            bool progress;
            do
            {
                progress = false;
                foreach (var p in zone.Projects.Where(p => !done.Contains(p.Id) && p.Prerequisites.All(x => done.Contains(x) || !zone.ProjectsById.ContainsKey(x))))
                {
                    progress |= done.Add(p.Id);
                }
            }
            while (progress);
            foreach (var p in zone.Projects.Where(p => !done.Contains(p.Id)))
            {
                Error(issues, p.Id, "its prerequisites form a cycle");
            }
        }
    }

    private static bool FilterExists(ZoneContent zone, string statistic, string id) => statistic switch
    {
        Statistics.ItemsGenerated or Statistics.ItemsRecycled or Statistics.ItemsDiscovered => zone.ItemsById.ContainsKey(id),
        Statistics.MergesCompleted or Statistics.RecipesDiscovered => zone.RecipesById.ContainsKey(id),
        Statistics.OrdersCompleted => zone.OrdersById.ContainsKey(id),
        Statistics.ProjectsCompleted => zone.ProjectsById.ContainsKey(id),
        Statistics.DecorationsConstructed => zone.DecorationsById.ContainsKey(id),
        Statistics.DecorationsPlaced => zone.DecorationsById.TryGetValue(id, out var d) && d.IsMovable,
        _ => false,
    };

    private static void Rewards(ZoneContent zone, List<ContentIssue> issues)
    {
        foreach (var reward in zone.Rewards)
        {
            foreach (var action in reward.Actions)
            {
                var ok = action.Type switch
                {
                    "unlockGenerator" => zone.GeneratorsById.ContainsKey(action.GeneratorId!),
                    "unlockRecipe" => zone.RecipesById.ContainsKey(action.RecipeId!),
                    "unlockDecoration" => zone.DecorationsById.ContainsKey(action.DecorationId!),
                    "unlockProject" => zone.ProjectsById.ContainsKey(action.ProjectId!),
                    "grantItems" => zone.ItemsById.ContainsKey(action.ItemId!),
                    "expandBoard" => action.Width >= zone.Board.Width && action.Height >= zone.Board.Height,
                    "unblockCells" => action.Cells!.All(zone.Board.BlockedCells.Contains),
                    _ => KnownRewards.Contains(action.Type),
                };
                if (!ok)
                {
                    Error(issues, reward.Id, $"'{action.Type}' has an unknown or invalid target");
                }

                if (action.Type == "unlockGenerator" && zone.Board.InitialPlacements.Any(p => p.GeneratorId == action.GeneratorId))
                {
                    Error(issues, reward.Id, $"'{action.GeneratorId}' is already on the initial board");
                }
            }
        }
    }

    private static void Layout(ZoneContent zone, List<ContentIssue> issues)
    {
        var layout = zone.Layout;
        var bounds = new CellRect(0, 0, layout.Width, layout.Height);
        Image(zone, issues, "layout", layout.BackgroundAssetId);
        Image(zone, issues, "zone", zone.Zone.ThumbnailAssetId);
        for (var i = 0; i < layout.Slots.Count; i++)
        {
            var slot = layout.Slots[i];
            if (!bounds.Contains(slot.Rect))
            {
                Error(issues, slot.Id, "lies outside the world");
            }

            if (layout.Slots.Take(i).Any(s => s.Rect.Overlaps(slot.Rect)))
            {
                Error(issues, slot.Id, "overlaps another slot");
            }

            if (layout.FreeDecorationAreas.Any(a => a.Overlaps(slot.Rect)))
            {
                Error(issues, slot.Id, "overlaps a free decoration area");
            }
        }

        if (layout.FreeDecorationAreas.Any(a => !bounds.Contains(a)))
        {
            Error(issues, "layout", "a free decoration area lies outside the world");
        }
    }

    private static void Texts(ZoneContent zone, List<ContentIssue> issues)
    {
        if (!zone.Localization.TryGetValue(zone.Manifest.DefaultLocale, out var texts))
        {
            Error(issues, "localization", "the default locale is missing");
            return;
        }

        var keys = zone.Items.Select(x => x.NameKey)
            .Concat(zone.Generators.Select(x => x.NameKey))
            .Concat(zone.Projects.Select(x => x.NameKey))
            .Concat(zone.Decorations.Select(x => x.NameKey))
            .Concat(zone.Orders.Select(x => x.NameKey))
            .Concat(zone.Challenges.Select(x => x.NameKey))
            .Append(zone.Zone.NameKey)
            .Append(zone.Zone.DescriptionKey);
        foreach (var key in keys.Distinct().Where(k => !texts.ContainsKey(k)))
        {
            Error(issues, "localization", $"'{key}' has no text in {zone.Manifest.DefaultLocale}");
        }
    }

    /// <summary>Plays the unlock graph forward by type: what can be produced, which stage that completes, what it unlocks.</summary>
    private static void Reachability(ZoneContent zone, List<ContentIssue> issues)
    {
        var engine = new ZoneEngine(zone, new SeededRandomSource(1));
        var generators = zone.Board.InitialPlacements.Select(p => p.GeneratorId).OfType<string>().ToHashSet();
        var recipes = zone.Recipes.Where(r => !zone.IsRewardGated(r.Id)).Select(r => r.Id).ToHashSet();
        var granted = new HashSet<string>();
        var grantedItems = new HashSet<string>();
        var completed = new HashSet<string>();
        var claimed = new HashSet<string>();
        IReadOnlySet<string> items;
        bool changed;
        do
        {
            changed = false;
            items = engine.Obtainable(generators, recipes);
            foreach (var project in zone.Projects.Where(p => !completed.Contains(p.Id) && Open(p)))
            {
                var available = project.Decorations.Select(d => zone.DecorationsById[d]).Where(d => granted.Contains(d.Id) || Buildable(d)).ToList();
                if (available.Count > 0)
                {
                    completed.Add(project.Id);
                    Grant(project.FirstCompletionRewards);
                    changed = true;
                    break; // Recompute what is obtainable before judging the next stage.
                }
            }

            foreach (var challenge in zone.Challenges.Where(c => !claimed.Contains(c.Id) && Achievable(c)))
            {
                claimed.Add(challenge.Id);
                Grant(challenge.RewardIds);
                changed = true;
            }
        }
        while (changed);

        foreach (var id in zone.Zone.CompletionProjectIds.Where(id => !completed.Contains(id)))
        {
            Error(issues, id, "cannot be completed with anything the player can obtain");
        }

        foreach (var d in zone.Decorations.Where(d => !granted.Contains(d.Id) && !(d.Prerequisites.All(completed.Contains) && Buildable(d))))
        {
            Error(issues, d.Id, "can never be built");
        }

        foreach (var o in zone.Orders.Where(o => !o.Prerequisites.All(completed.Contains) || !o.Requirements.All(Obtainable)))
        {
            Error(issues, o.Id, "can never be delivered");
        }

        foreach (var c in zone.Challenges.Where(c => !claimed.Contains(c.Id)))
        {
            Error(issues, c.Id, "can never be completed");
        }

        foreach (var item in zone.Items.Where(i => !items.Contains(i.Id) && !grantedItems.Contains(i.Id)))
        {
            issues.Add(new(IssueSeverity.Warning, item.Id, "is never produced"));
        }

        bool Open(ProjectDef p) => p.Prerequisites.All(completed.Contains) && (!zone.IsRewardGated(p.Id) || granted.Contains(p.Id));

        bool Buildable(DecorationDef d) => (!d.IsMovable || !zone.IsRewardGated(d.Id) || granted.Contains(d.Id)) && d.Prerequisites.All(completed.Contains) && d.Requirements.All(Obtainable);

        // One-time grants are not a renewable source, so they do not satisfy requirements here.
        bool Obtainable(Requirement r) => zone.Matching(r).Any(i => items.Contains(i.Id));

        bool Achievable(ChallengeDef c) => c.Condition switch
        {
            { ItemIds: { } ids } => ids.Count(i => items.Contains(i) || grantedItems.Contains(i)) >= c.Condition.Target,
            { RecipeIds: { } ids } => ids.Count(CanMake) >= c.Condition.Target,
            { Statistic: Statistics.OrdersCompleted } => zone.Orders.Any(o => (c.Condition.FilterId ?? o.Id) == o.Id && (o.Repeatable || c.Condition.Target == 1) && o.Prerequisites.All(completed.Contains) && o.Requirements.All(Obtainable)),
            { Statistic: Statistics.PointsEarned } => zone.Orders.Any(o => o.Repeatable && o.Prerequisites.All(completed.Contains)),
            { Statistic: Statistics.ProjectsCompleted } => c.Condition.FilterId is { } p ? completed.Contains(p) : completed.Count >= c.Condition.Target,
            { Statistic: Statistics.DecorationsConstructed } => zone.Decorations.Any(d => (c.Condition.FilterId ?? d.Id) == d.Id && Buildable(d)),
            { Statistic: Statistics.DecorationsPlaced } => zone.Decorations.Any(d => d.IsMovable && (c.Condition.FilterId ?? d.Id) == d.Id && Buildable(d)),
            { Statistic: Statistics.MergesCompleted } => zone.Recipes.Any(r => (c.Condition.FilterId ?? r.Id) == r.Id && CanMake(r.Id)),
            { Statistic: Statistics.ItemsDiscovered } => items.Count >= c.Condition.Target || c.Condition.FilterId is not null,
            { Statistic: Statistics.RecipesDiscovered } => zone.Recipes.Count(r => CanMake(r.Id)) >= c.Condition.Target,
            _ => c.Condition.FilterId is not { } item || items.Contains(item),
        };

        bool CanMake(string recipeId) => recipes.Contains(recipeId) && zone.RecipesById[recipeId].Inputs.All(Obtainable);

        void Grant(IEnumerable<string> rewardIds)
        {
            foreach (var a in rewardIds.SelectMany(id => zone.RewardsById[id].Actions))
            {
                _ = a.Type switch
                {
                    "unlockGenerator" => generators.Add(a.GeneratorId!),
                    "unlockRecipe" => recipes.Add(a.RecipeId!),
                    "unlockDecoration" => granted.Add(a.DecorationId!),
                    "unlockProject" => granted.Add(a.ProjectId!),
                    "grantItems" => grantedItems.Add(a.ItemId!),
                    _ => false,
                };
            }
        }
    }

    private static void Selector(ZoneContent zone, List<ContentIssue> issues, string where, Requirement r)
    {
        if (!zone.Matching(r).Any())
        {
            Error(issues, where, r.ItemId is null ? $"no item has the tag '{r.Tag}'" : $"unknown item '{r.ItemId}'");
        }
    }

    private static void Image(ZoneContent zone, List<ContentIssue> issues, string where, string assetId)
    {
        if (!zone.Assets.TryGetValue(assetId, out var asset) || !asset.IsImage)
        {
            Error(issues, where, $"'{assetId}' is not a declared image asset");
        }
    }
}
