namespace Good.Merge.Engine;

/// <summary>
/// Decides whether a newer zone may replace an installed one without damaging saves. Updates are additive: everything a
/// save can refer to must still exist and mean the same.
/// </summary>
public static class ContentCompatibility
{
    public static IReadOnlyList<string> FindBreaks(ZoneContent installed, ZoneContent update)
    {
        ArgumentNullException.ThrowIfNull(installed);
        ArgumentNullException.ThrowIfNull(update);
        var breaks = new List<string>();
        if (installed.ZoneId != update.ZoneId)
        {
            return ["it is a different zone"];
        }

        Kept("item", installed.ItemsById.Keys, update.ItemsById.ContainsKey);
        Kept("generator", installed.GeneratorsById.Keys, update.GeneratorsById.ContainsKey);
        Kept("order", installed.OrdersById.Keys, update.OrdersById.ContainsKey);
        Kept("challenge", installed.ChallengesById.Keys, update.ChallengesById.ContainsKey);
        Kept("asset", installed.Assets.Keys, update.Assets.ContainsKey);
        foreach (var recipe in installed.Recipes)
        {
            // Saved misses refer to a recipe and one of its outcomes.
            if (!update.RecipesById.TryGetValue(recipe.Id, out var next) || recipe.Outputs.Any(o => next.Outputs.All(n => n.ItemId != o.ItemId)))
            {
                breaks.Add($"recipe '{recipe.Id}' was removed or lost an outcome");
            }
        }

        foreach (var project in installed.Projects)
        {
            if (!update.ProjectsById.TryGetValue(project.Id, out var next)
                || next.SlotId != project.SlotId
                || project.Decorations.Any(d => !next.Decorations.Contains(d))
                || next.Prerequisites.Any(p => !project.Prerequisites.Contains(p))
                || project.FirstCompletionRewards.Any(r => !next.FirstCompletionRewards.Contains(r)))
            {
                breaks.Add($"project '{project.Id}' was removed or changed");
            }
        }

        foreach (var decoration in installed.Decorations)
        {
            if (!update.DecorationsById.TryGetValue(decoration.Id, out var next)
                || next.PlacementType != decoration.PlacementType
                || next.Footprint != decoration.Footprint
                || (decoration.AllowMirror && !next.AllowMirror)
                || !next.Requirements.OrderBy(r => r.Key, StringComparer.Ordinal).SequenceEqual(decoration.Requirements.OrderBy(r => r.Key, StringComparer.Ordinal)))
            {
                breaks.Add($"decoration '{decoration.Id}' was removed or changed");
            }
        }

        foreach (var reward in installed.Rewards)
        {
            // Pending rewards refer to an action by position, so existing actions keep theirs.
            if (!update.RewardsById.TryGetValue(reward.Id, out var next)
                || next.Actions.Count < reward.Actions.Count
                || reward.Actions.Where((a, i) => next.Actions[i].Type != a.Type || next.Actions[i].GeneratorId != a.GeneratorId || next.Actions[i].ItemId != a.ItemId || next.Actions[i].Quantity < a.Quantity).Any())
            {
                breaks.Add($"reward '{reward.Id}' was removed or changed");
            }
        }

        foreach (var slot in installed.Layout.Slots.Where(s => !update.Layout.Slots.Contains(s)))
        {
            breaks.Add($"slot '{slot.Id}' was removed or moved");
        }

        if (installed.Layout.FreeDecorationAreas.Any(a => !update.Layout.FreeDecorationAreas.Any(n => n.Contains(a))))
        {
            breaks.Add("a free decoration area became smaller");
        }

        if (update.Board.Width < installed.Board.Width || update.Board.Height < installed.Board.Height || update.Board.BlockedCells.Any(c => !installed.Board.BlockedCells.Contains(c)))
        {
            breaks.Add("the board became smaller");
        }

        return breaks;

        void Kept(string kind, IEnumerable<string> ids, Func<string, bool> exists)
        {
            foreach (var id in ids.Where(id => !exists(id)))
            {
                breaks.Add($"{kind} '{id}' was removed");
            }
        }
    }
}
