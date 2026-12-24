namespace Good.Merge.Engine;

/// <summary>An item instance that a delivery may consume.</summary>
public sealed record Supply(string InstanceId, ItemDef Item, bool FromStorage);

/// <summary>One requirement with the amount still missing.</summary>
public sealed record Demand(Requirement Requirement, int Missing);

/// <summary>
/// Assigns distinct item instances to requirements. One instance never counts twice, and as many requirements
/// as possible are filled even when an exact item and a tag want the same instance.
/// </summary>
public static class RequirementMatcher
{
    public static IReadOnlyList<(Supply Supply, int Demand)> Match(IReadOnlyList<Demand> demands, IReadOnlyList<Supply> supplies)
    {
        // Exact requirements are served first, so a tag only takes what they leave when there is a choice.
        var order = Enumerable.Range(0, demands.Count).OrderBy(i => demands[i].Requirement.ItemId is null).ToArray();
        var assigned = new List<int>[demands.Count];
        for (var i = 0; i < assigned.Length; i++)
        {
            assigned[i] = [];
        }

        for (var s = 0; s < supplies.Count; s++)
        {
            Assign(s, new bool[demands.Count]);
        }

        return [.. assigned.SelectMany((list, d) => list.Select(s => (supplies[s], d)))];

        bool Assign(int supply, bool[] visited)
        {
            foreach (var d in order)
            {
                if (visited[d] || demands[d].Missing <= 0 || !demands[d].Requirement.Matches(supplies[supply].Item))
                {
                    continue;
                }

                visited[d] = true;
                if (assigned[d].Count < demands[d].Missing)
                {
                    assigned[d].Add(supply);
                    return true;
                }

                for (var i = 0; i < assigned[d].Count; i++)
                {
                    if (Assign(assigned[d][i], visited))
                    {
                        assigned[d][i] = supply;
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
