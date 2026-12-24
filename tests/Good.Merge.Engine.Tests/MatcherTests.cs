using Good.Merge.Engine;

namespace Good.Merge.Tests;

public sealed class MatcherTests
{
    [Fact]
    public void An_item_wanted_by_a_tag_and_by_name_goes_where_it_completes_more()
    {
        var rose = new ItemDef("rose", "rose", "rose", "flowers", 1, true, true, ["flower"]);
        var tulip = rose with { Id = "tulip" };
        Demand[] demands = [new(new Requirement(null, "flower", 1), 1), new(new Requirement("rose", null, 1), 1)];
        var match = RequirementMatcher.Match(demands, [new("a", rose, false), new("b", tulip, false)]);
        Assert.Equal([("a", 1), ("b", 0)], match.Select(m => (m.Supply.InstanceId, m.Demand)).Order());

        // The same in the other order, where the greedy choice has to be revised.
        match = RequirementMatcher.Match([.. demands.Reverse()], [new("b", rose, false), new("a", rose, false), new("c", tulip, false)]);
        Assert.Equal(2, match.Count);
        Assert.Equal(2, match.Select(m => m.Supply.InstanceId).Distinct().Count());
    }

    [Fact]
    public void Never_more_than_missing()
    {
        var item = new ItemDef("x", "x", "x", "x", 1, true, true, []);
        Assert.Single(RequirementMatcher.Match([new(new Requirement("x", null, 3), 1)], [new("a", item, false), new("b", item, false)]));
    }
}
