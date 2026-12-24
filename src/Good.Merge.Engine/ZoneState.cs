using System.Text.Json.Serialization;

namespace Good.Merge.Engine;

// The player's progress in one zone. The shape is progress.json of the save format, version 2.

/// <summary>An item or a generator on the merge board.</summary>
public sealed record Placement(int X, int Y, string InstanceId, string? ItemId, string? GeneratorId)
{
    [JsonIgnore]
    public bool IsGenerator => GeneratorId is not null;
}

public sealed record StoredItem(string InstanceId, string ItemId);

public sealed record PendingReward(string EventId, string RewardId, int ActionIndex, int Remaining);

public sealed record ActiveOrder(string InstanceId, string OrderId);

public sealed record ActiveConstruction(string DecorationId, string? ProjectId);

public sealed record ProtectionCounter(string RecipeId, string TargetItemId, int Misses);

public sealed record OwnedDecoration(string InstanceId, string DecorationId);

public sealed record PlacedDecoration(string InstanceId, int X, int Y)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MirrorX { get; init; }
}

/// <summary>Items already delivered towards one requirement of a permanent style that is not finished yet.</summary>
public sealed record Contribution(string DecorationId, string? ItemId, string? Tag, int Delivered)
{
    [JsonIgnore]
    public string Key => ItemId ?? "#" + Tag;
}

public sealed class BoardState
{
    public int Width { get; set; }

    public int Height { get; set; }

    public List<Cell> BlockedCells { get; set; } = [];

    public List<Placement> Placements { get; set; } = [];

    public Placement? At(int x, int y) => Placements.Find(p => p.X == x && p.Y == y);

    public Placement? Find(string instanceId) => Placements.Find(p => p.InstanceId == instanceId);

    public bool IsOpen(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && !BlockedCells.Contains(new Cell(x, y));

    /// <summary>The first free cell in row-major order, or null when the board is full.</summary>
    public Cell? FirstFree()
    {
        var used = Placements.Select(p => (p.X, p.Y)).Concat(BlockedCells.Select(c => (c.X, c.Y))).ToHashSet();
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (!used.Contains((x, y)))
                {
                    return new Cell(x, y);
                }
            }
        }

        return null;
    }

    internal BoardState Clone() => new() { Width = Width, Height = Height, BlockedCells = [.. BlockedCells], Placements = [.. Placements] };
}

public sealed class StorageState
{
    public int Capacity { get; set; }

    public List<StoredItem> Items { get; set; } = [];

    [JsonIgnore]
    public int Free => Math.Max(0, Capacity - Items.Count);

    internal StorageState Clone() => new() { Capacity = Capacity, Items = [.. Items] };
}

public sealed class WorldState
{
    /// <summary>Slot ID to the permanent style shown there.</summary>
    public Dictionary<string, string> FixedSlots { get; set; } = [];

    public List<PlacedDecoration> Placed { get; set; } = [];

    public WorldState Clone() => new() { FixedSlots = new(FixedSlots), Placed = [.. Placed] };
}

public sealed record SavedLayout(string Id, string Name, WorldState World);

public sealed class ZoneState
{
    public BoardState Board { get; set; } = new();

    public StorageState Storage { get; set; } = new();

    public List<PendingReward> PendingRewards { get; set; } = [];

    public HashSet<string> UnlockedGenerators { get; set; } = [];

    public HashSet<string> UnlockedRecipes { get; set; } = [];

    public HashSet<string> UnlockedProjects { get; set; } = [];

    public HashSet<string> UnlockedDecorations { get; set; } = [];

    public HashSet<string> CompletedProjects { get; set; } = [];

    public HashSet<string> CompletedChallenges { get; set; } = [];

    public List<ActiveOrder> CompletedOrders { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public ActiveOrder? ActiveOrder { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public ActiveConstruction? ActiveConstruction { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? FocusTargetItemId { get; set; }

    public List<ProtectionCounter> RandomProtectionCounters { get; set; } = [];

    public HashSet<string> DiscoveredItems { get; set; } = [];

    public HashSet<string> DiscoveredRecipes { get; set; } = [];

    public HashSet<string> OwnedPermanentStyles { get; set; } = [];

    public List<OwnedDecoration> OwnedDecorations { get; set; } = [];

    public WorldState World { get; set; } = new();

    public List<SavedLayout> SavedLayouts { get; set; } = [];

    public Dictionary<string, int> Stats { get; set; } = [];

    public HashSet<string> RewardClaims { get; set; } = [];

    /// <summary>Save format 2: partial deliveries, kept separately for every style.</summary>
    public List<Contribution> ConstructionContributions { get; set; } = [];

    public int Stat(string statistic, string? filterId = null) => Stats.GetValueOrDefault(filterId is null ? statistic : $"{statistic}:{filterId}");

    public int Delivered(string decorationId, string requirementKey) =>
        ConstructionContributions.Find(c => c.DecorationId == decorationId && c.Key == requirementKey)?.Delivered ?? 0;

    /// <summary>A deep copy. Actions change a copy, so a failed action cannot leave anything half done.</summary>
    public ZoneState Clone() => new()
    {
        Board = Board.Clone(),
        Storage = Storage.Clone(),
        PendingRewards = [.. PendingRewards],
        UnlockedGenerators = [.. UnlockedGenerators],
        UnlockedRecipes = [.. UnlockedRecipes],
        UnlockedProjects = [.. UnlockedProjects],
        UnlockedDecorations = [.. UnlockedDecorations],
        CompletedProjects = [.. CompletedProjects],
        CompletedChallenges = [.. CompletedChallenges],
        CompletedOrders = [.. CompletedOrders],
        ActiveOrder = ActiveOrder,
        ActiveConstruction = ActiveConstruction,
        FocusTargetItemId = FocusTargetItemId,
        RandomProtectionCounters = [.. RandomProtectionCounters],
        DiscoveredItems = [.. DiscoveredItems],
        DiscoveredRecipes = [.. DiscoveredRecipes],
        OwnedPermanentStyles = [.. OwnedPermanentStyles],
        OwnedDecorations = [.. OwnedDecorations],
        World = World.Clone(),
        SavedLayouts = [.. SavedLayouts.Select(l => l with { World = l.World.Clone() })],
        Stats = new(Stats),
        RewardClaims = [.. RewardClaims],
        ConstructionContributions = [.. ConstructionContributions],
    };
}
