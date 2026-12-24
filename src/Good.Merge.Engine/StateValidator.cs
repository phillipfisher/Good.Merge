namespace Good.Merge.Engine;

/// <summary>
/// Checks a state from outside the engine, such as an imported save, against the installed zone before it may replace anything.
/// </summary>
public static class StateValidator
{
    public static IReadOnlyList<string> Validate(ZoneContent zone, ZoneState state)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(state);
        var problems = new List<string>();
        var instances = new HashSet<string>();
        Board();
        Known("recipe", state.UnlockedRecipes, zone.RecipesById.ContainsKey);
        Known("generator", state.UnlockedGenerators, zone.GeneratorsById.ContainsKey);
        Known("project", state.UnlockedProjects.Concat(state.CompletedProjects), zone.ProjectsById.ContainsKey);
        Known("decoration", state.UnlockedDecorations, zone.DecorationsById.ContainsKey);
        Known("challenge", state.CompletedChallenges, zone.ChallengesById.ContainsKey);
        Known("item", state.DiscoveredItems, zone.ItemsById.ContainsKey);
        Known("recipe", state.DiscoveredRecipes, zone.RecipesById.ContainsKey);
        Progress();
        World();
        Rewards();
        return problems;

        void Known(string kind, IEnumerable<string> ids, Func<string, bool> exists)
        {
            foreach (var id in ids.Where(id => !exists(id)))
            {
                problems.Add($"unknown {kind} '{id}'");
            }
        }

        void Instance(string id)
        {
            if (!instances.Add(id))
            {
                problems.Add($"instance {id} exists twice");
            }
        }

        void Board()
        {
            var board = state.Board;
            var cells = new HashSet<Cell>(board.BlockedCells);
            if (board.Width < zone.Board.Width || board.Height < zone.Board.Height)
            {
                problems.Add("the board is smaller than the zone's");
            }

            if (board.BlockedCells.Any(c => c.X >= board.Width || c.Y >= board.Height || !zone.Board.BlockedCells.Contains(c)))
            {
                problems.Add("a blocked cell is not blocked in the zone");
            }

            foreach (var p in board.Placements)
            {
                Instance(p.InstanceId);
                if (p.X >= board.Width || p.Y >= board.Height || !cells.Add(new Cell(p.X, p.Y)))
                {
                    problems.Add($"cell {p.X},{p.Y} is invalid or used twice");
                }

                if (p.ItemId is { } item && !zone.ItemsById.ContainsKey(item))
                {
                    problems.Add($"unknown item '{item}'");
                }

                if (p.GeneratorId is { } generator && !state.UnlockedGenerators.Contains(generator))
                {
                    problems.Add($"generator '{generator}' is not unlocked");
                }
            }

            var generators = board.Placements.Select(p => p.GeneratorId).OfType<string>().ToList();
            if (generators.Distinct().Count() != generators.Count)
            {
                problems.Add("a generator exists twice");
            }

            foreach (var id in state.UnlockedGenerators.Where(id => !generators.Contains(id) && !state.PendingRewards.Exists(p => PendingAction(p)?.GeneratorId == id)))
            {
                problems.Add($"generator '{id}' is unlocked but missing");
            }

            if (state.Storage.Items.Count > state.Storage.Capacity)
            {
                problems.Add("storage holds more than its capacity");
            }

            foreach (var i in state.Storage.Items)
            {
                Instance(i.InstanceId);
                if (!zone.ItemsById.ContainsKey(i.ItemId))
                {
                    problems.Add($"unknown item '{i.ItemId}'");
                }
            }
        }

        RewardAction? PendingAction(PendingReward p) =>
            zone.RewardsById.TryGetValue(p.RewardId, out var r) && p.ActionIndex < r.Actions.Count ? r.Actions[p.ActionIndex] : null;

        void Progress()
        {
            if (state.CompletedProjects.Any(p => !state.UnlockedProjects.Contains(p)))
            {
                problems.Add("a completed project is not unlocked");
            }

            foreach (var project in state.CompletedProjects.Select(zone.ProjectsById.GetValueOrDefault).OfType<ProjectDef>())
            {
                if (!project.Decorations.Any(state.OwnedPermanentStyles.Contains))
                {
                    problems.Add($"project '{project.Id}' is complete without an owned style");
                }

                if (!project.Prerequisites.All(state.CompletedProjects.Contains))
                {
                    problems.Add($"project '{project.Id}' is complete before its prerequisites");
                }
            }

            Known("order", state.CompletedOrders.Select(o => o.OrderId), zone.OrdersById.ContainsKey);
            foreach (var o in state.CompletedOrders)
            {
                Instance(o.InstanceId);
            }

            if (state.ActiveOrder is { } order)
            {
                Known("order", [order.OrderId], zone.OrdersById.ContainsKey);
                Instance(order.InstanceId);
            }

            if (state.ActiveConstruction is { } active)
            {
                if (!zone.ProjectByStyle.TryGetValue(active.DecorationId, out var project) || (active.ProjectId ?? project.Id) != project.Id)
                {
                    problems.Add("the active construction does not exist");
                }
                else if (state.OwnedPermanentStyles.Contains(active.DecorationId) || !state.UnlockedProjects.Contains(project.Id))
                {
                    problems.Add("the active construction is already owned or still locked");
                }
            }

            if (state.FocusTargetItemId is { } focus)
            {
                Known("item", [focus], zone.ItemsById.ContainsKey);
            }

            var counters = new HashSet<(string, string)>();
            foreach (var c in state.RandomProtectionCounters)
            {
                if (!zone.RecipesById.TryGetValue(c.RecipeId, out var recipe) || recipe.RandomProtection is null
                    || !recipe.Outputs.Any(o => o.ItemId == c.TargetItemId) || !counters.Add((c.RecipeId, c.TargetItemId)))
                {
                    problems.Add($"the counter for '{c.RecipeId}' is invalid");
                }
            }

            Contributions();
        }

        void Contributions()
        {
            var keys = new HashSet<(string, string)>();
            foreach (var c in state.ConstructionContributions)
            {
                if (!zone.ProjectByStyle.TryGetValue(c.DecorationId, out var project)
                    || state.OwnedPermanentStyles.Contains(c.DecorationId)
                    || !state.UnlockedProjects.Contains(project.Id)
                    || zone.DecorationsById[c.DecorationId].Requirements.FirstOrDefault(r => r.Key == c.Key) is not { } requirement
                    || c.Delivered > requirement.Quantity
                    || !keys.Add((c.DecorationId, c.Key)))
                {
                    problems.Add($"the delivery for '{c.DecorationId}' is invalid");
                }
            }

            foreach (var group in state.ConstructionContributions.GroupBy(c => c.DecorationId))
            {
                if (zone.DecorationsById.TryGetValue(group.Key, out var style) && style.Requirements.All(r => state.Delivered(style.Id, r.Key) >= r.Quantity))
                {
                    problems.Add($"'{group.Key}' is fully delivered but not owned");
                }
            }
        }

        void World()
        {
            foreach (var id in state.OwnedPermanentStyles.Where(id => !zone.ProjectByStyle.ContainsKey(id)))
            {
                problems.Add($"unknown style '{id}'");
            }

            var valid = true;
            foreach (var d in state.OwnedDecorations)
            {
                Instance(d.InstanceId);
                if (!zone.DecorationsById.TryGetValue(d.DecorationId, out var def) || !def.IsMovable)
                {
                    problems.Add($"unknown decoration '{d.DecorationId}'");
                    valid = false;
                }
            }

            if (!valid)
            {
                return;
            }

            var engine = new ZoneEngine(zone, new SystemRandomSource());
            if (!engine.IsLayoutValid(state, state.World))
            {
                problems.Add("the world contains something that is not owned or does not fit");
            }

            // An older snapshot may stop fitting after a content update; restoring it explains that. Only identity matters here.
            if (state.SavedLayouts.Select(l => l.Id).Distinct().Count() != state.SavedLayouts.Count)
            {
                problems.Add("a saved layout exists twice");
            }
        }

        void Rewards()
        {
            foreach (var p in state.PendingRewards)
            {
                var action = PendingAction(p);
                if (action is null || action.Type is not ("grantItems" or "unlockGenerator")
                    || p.Remaining > (action.Type == "grantItems" ? action.Quantity : 1)
                    || !state.RewardClaims.Contains($"{p.EventId}:{p.RewardId}"))
                {
                    problems.Add($"the pending reward '{p.RewardId}' is invalid");
                }
            }

            foreach (var project in state.CompletedProjects.Select(zone.ProjectsById.GetValueOrDefault).OfType<ProjectDef>())
            {
                // Fewer claims than the content lists is normal after an update; Refresh grants the new ones.
                if (project.FirstCompletionRewards.Count > 0 && !project.FirstCompletionRewards.Any(r => state.RewardClaims.Contains($"project:{project.Id}:{r}")))
                {
                    problems.Add($"project '{project.Id}' is complete but its rewards were never claimed");
                }
            }

            foreach (var claim in state.RewardClaims)
            {
                var parts = claim.Split(':');
                var ok = parts.Length == 3 && parts[0] switch
                {
                    "project" => state.CompletedProjects.Contains(parts[1]),
                    "challenge" => state.CompletedChallenges.Contains(parts[1]),
                    "order" => state.CompletedOrders.Exists(o => o.InstanceId == parts[1]),
                    _ => false,
                };
                if (!ok)
                {
                    problems.Add($"the reward claim '{claim}' has no matching event");
                }
            }
        }
    }
}
