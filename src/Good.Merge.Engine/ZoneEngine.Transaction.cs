namespace Good.Merge.Engine;

public sealed partial class ZoneEngine
{
    /// <summary>One action in progress on a private copy of the state.</summary>
    private sealed class Transaction(ZoneEngine engine, ZoneState state)
    {
        private readonly List<GameEvent> _events = [];

        public ZoneState State { get; } = state;

        public IReadOnlyList<GameEvent> Events => _events;

        private ZoneContent Zone => engine.Zone;

        public void Emit(GameEvent e) => _events.Add(e);

        public void Count(string statistic, string? filterId, int amount = 1)
        {
            Add(statistic);
            if (filterId is not null)
            {
                Add($"{statistic}:{filterId}");
            }

            void Add(string key) => State.Stats[key] = (int)Math.Min(int.MaxValue, (long)State.Stats.GetValueOrDefault(key) + amount);
        }

        public Placement PutItem(string itemId, Cell cell)
        {
            var placement = new Placement(cell.X, cell.Y, engine.NewId(), itemId, null);
            State.Board.Placements.Add(placement);
            Discover(itemId);
            return placement;
        }

        public void Take(string instanceId, string itemId, RemovalReason reason)
        {
            State.Board.Placements.RemoveAll(p => p.InstanceId == instanceId);
            State.Storage.Items.RemoveAll(i => i.InstanceId == instanceId);
            Emit(new ItemRemoved(instanceId, itemId, reason));
        }

        /// <summary>Draws the output, or uses the focused one once enough eligible merges have missed it.</summary>
        public (string ItemId, bool Guaranteed) ResolveOutput(RecipeDef recipe)
        {
            var target = State.FocusTargetItemId;
            if (recipe.RandomProtection is not { } protection || target is null || !recipe.Outputs.Any(o => o.ItemId == target))
            {
                return (engine.Draw(recipe.Outputs), false);
            }

            var index = State.RandomProtectionCounters.FindIndex(c => c.RecipeId == recipe.Id && c.TargetItemId == target);
            var misses = index < 0 ? 0 : State.RandomProtectionCounters[index].Misses;
            var guaranteed = misses >= protection.GuaranteeAfterMisses;
            var output = guaranteed ? target : engine.Draw(recipe.Outputs);
            var counter = new ProtectionCounter(recipe.Id, target, output == target ? 0 : misses + 1);
            if (index < 0)
            {
                State.RandomProtectionCounters.Add(counter);
            }
            else
            {
                State.RandomProtectionCounters[index] = counter;
            }

            return (output, guaranteed);
        }

        /// <summary>Grants every reward that this event has not granted before. Returns the newly granted actions.</summary>
        public IReadOnlyList<RewardAction> Claim(string eventId, IEnumerable<string> rewardIds)
        {
            var granted = new List<RewardAction>();
            foreach (var rewardId in rewardIds)
            {
                if (!State.RewardClaims.Add($"{eventId}:{rewardId}"))
                {
                    continue;
                }

                var actions = Zone.RewardsById[rewardId].Actions;
                for (var i = 0; i < actions.Count; i++)
                {
                    granted.Add(actions[i]);

                    // Everything that needs room goes through the pending list, so nothing can be lost on a full board.
                    if (actions[i].Type is "grantItems" or "unlockGenerator")
                    {
                        State.PendingRewards.Add(new PendingReward(eventId, rewardId, i, actions[i].Type == "grantItems" ? actions[i].Quantity : 1));
                    }
                    else
                    {
                        Apply(rewardId, actions[i]);
                    }
                }
            }

            return granted;
        }

        /// <summary>Brings everything that follows from the action to rest inside the same transaction.</summary>
        public void Settle()
        {
            bool changed;
            do
            {
                UnlockProjects();
                GrantStyles();
                changed = CompleteChallenges();
            }
            while (changed);

            DeliverPending();
            UnlockProjects();
            EnsureOrder(null);
            engine.RefreshFocus(State);
        }

        public void EnsureOrder(string? skippedOrderId)
        {
            if (State.ActiveOrder is not null)
            {
                return;
            }

            var eligible = engine.EligibleOrders(State);
            if (eligible.Count > 1)
            {
                eligible = [.. eligible.Where(o => o.Id != skippedOrderId)];
            }

            if (eligible.Count > 0)
            {
                var id = engine.Draw([.. eligible.Select(o => new WeightedOutput(o.Id, o.Weight))]);
                State.ActiveOrder = new ActiveOrder(engine.NewId(), id);
            }
        }

        private void Discover(string itemId)
        {
            if (Zone.ItemsById[itemId].Discoverable && State.DiscoveredItems.Add(itemId))
            {
                Emit(new ItemDiscovered(itemId));
            }
        }

        private void Apply(string rewardId, RewardAction action)
        {
            var board = State.Board;
            switch (action.Type)
            {
                case "unlockRecipe":
                    State.UnlockedRecipes.Add(action.RecipeId!);
                    break;
                case "unlockDecoration":
                    State.UnlockedDecorations.Add(action.DecorationId!);
                    break;
                case "unlockProject":
                    // The claim itself records the grant; UnlockProjects still waits for the prerequisites.
                    break;
                case "addStorageSlots":
                    State.Storage.Capacity = Math.Min(4096, State.Storage.Capacity + Math.Min(4096, action.Quantity));
                    break;
                case "awardPoints":
                    Count(Statistics.PointsEarned, null, action.Quantity);
                    break;
                case "expandBoard":
                    board.Width = Math.Max(board.Width, action.Width);
                    board.Height = Math.Max(board.Height, action.Height);
                    break;
                case "unblockCells":
                    board.BlockedCells.RemoveAll(action.Cells!.Contains);
                    break;
                default:
                    throw new InvalidOperationException($"Reward action '{action.Type}' passed validation but is not implemented.");
            }

            Emit(new RewardArrived(rewardId, action));
        }

        private void DeliverPending()
        {
            for (var i = 0; i < State.PendingRewards.Count;)
            {
                var pending = State.PendingRewards[i];
                var action = Zone.RewardsById[pending.RewardId].Actions[pending.ActionIndex];
                var remaining = pending.Remaining;
                if (action.Type == "unlockGenerator")
                {
                    State.UnlockedGenerators.Add(action.GeneratorId!);
                    if (State.Board.Placements.Any(p => p.GeneratorId == action.GeneratorId))
                    {
                        remaining = 0;
                    }
                    else if (State.Board.FirstFree() is { } cell)
                    {
                        State.Board.Placements.Add(new Placement(cell.X, cell.Y, engine.NewId(), null, action.GeneratorId));
                        remaining = 0;
                    }
                }
                else
                {
                    while (remaining > 0 && (State.Board.FirstFree() is not null || State.Storage.Free > 0))
                    {
                        if (State.Board.FirstFree() is { } cell)
                        {
                            PutItem(action.ItemId!, cell);
                        }
                        else
                        {
                            State.Storage.Items.Add(new StoredItem(engine.NewId(), action.ItemId!));
                            Discover(action.ItemId!);
                        }

                        remaining--;
                    }
                }

                if (remaining == 0)
                {
                    State.PendingRewards.RemoveAt(i);
                    Emit(new RewardArrived(pending.RewardId, action));
                }
                else
                {
                    State.PendingRewards[i++] = pending with { Remaining = remaining };
                }
            }
        }

        private void UnlockProjects()
        {
            foreach (var project in Zone.Projects)
            {
                if (!State.UnlockedProjects.Contains(project.Id)
                    && project.Prerequisites.All(State.CompletedProjects.Contains)
                    && (!Zone.IsRewardGated(project.Id) || IsGranted(project.Id)))
                {
                    State.UnlockedProjects.Add(project.Id);
                }
            }
        }

        private bool IsGranted(string projectId) => State.RewardClaims.Any(claim =>
            Zone.RewardsById.TryGetValue(claim[(claim.LastIndexOf(':') + 1)..], out var reward)
            && reward.Actions.Any(a => a.Type == "unlockProject" && a.ProjectId == projectId));

        /// <summary>A granted permanent style is owned as soon as its own prerequisites are met.</summary>
        private void GrantStyles()
        {
            foreach (var id in State.UnlockedDecorations)
            {
                if (Zone.DecorationsById.TryGetValue(id, out var style) && !style.IsMovable
                    && !State.OwnedPermanentStyles.Contains(id) && engine.PrerequisitesMet(State, style))
                {
                    State.OwnedPermanentStyles.Add(id);
                    State.ConstructionContributions.RemoveAll(c => c.DecorationId == id);
                }
            }
        }

        private bool CompleteChallenges()
        {
            var changed = false;
            foreach (var challenge in Zone.Challenges)
            {
                if (!State.CompletedChallenges.Contains(challenge.Id) && ChallengeProgress(State, challenge) >= challenge.Condition.Target)
                {
                    State.CompletedChallenges.Add(challenge.Id);
                    Emit(new ChallengeCompleted(challenge.Id));
                    Claim("challenge:" + challenge.Id, challenge.RewardIds);
                    changed = true;
                }
            }

            return changed;
        }
    }

    private string NewId() => random.NewId();
}
