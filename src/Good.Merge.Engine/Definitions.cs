using System.Text.Json.Serialization;

namespace Good.Merge.Engine;

// Immutable gameplay data exactly as authored in a zone package. Nothing here knows any particular zone.

/// <summary>Matches items by exact ID or by exact tag, never both.</summary>
public sealed record Requirement(string? ItemId, string? Tag, int Quantity)
{
    /// <summary>Stable identity of this selector inside one requirement list. '#' cannot occur in an ID.</summary>
    [JsonIgnore]
    public string Key => ItemId ?? "#" + Tag;

    public bool Matches(ItemDef item) => ItemId is not null ? item.Id == ItemId : item.Tags.Contains(Tag!);
}

public sealed record Cell(int X, int Y);

public sealed record CellRect(int X, int Y, int Width, int Height)
{
    public bool Contains(CellRect other) => other.X >= X && other.Y >= Y && other.X + other.Width <= X + Width && other.Y + other.Height <= Y + Height;

    public bool Overlaps(CellRect other) => X < other.X + other.Width && other.X < X + Width && Y < other.Y + other.Height && other.Y < Y + Height;
}

public sealed record InitialPlacement(int X, int Y, string? ItemId, string? GeneratorId);

public sealed record BoardDef(int Width, int Height, int InitialStorageSlots, bool AllowRecycling, IReadOnlyList<Cell> BlockedCells, IReadOnlyList<InitialPlacement> InitialPlacements);

public sealed record ItemDef(string Id, string NameKey, string AssetId, string Category, int Tier, bool Discoverable, bool Recyclable, IReadOnlyList<string> Tags);

public sealed record WeightedOutput(string ItemId, int Weight);

public sealed record GeneratorDef(string Id, string NameKey, string AssetId, bool Movable, IReadOnlyList<WeightedOutput> Outputs);

public sealed record RandomProtection(string Mode, int GuaranteeAfterMisses);

public sealed record RecipeDef(string Id, IReadOnlyList<Requirement> Inputs, IReadOnlyList<WeightedOutput> Outputs, RandomProtection? RandomProtection);

public sealed record ProjectDef(string Id, string NameKey, string SlotId, IReadOnlyList<string> Prerequisites, IReadOnlyList<string> Decorations, IReadOnlyList<string> FirstCompletionRewards, bool RenovationAllowed);

public sealed record Footprint(int Width, int Height);

public sealed record DecorationDef(string Id, string NameKey, string AssetId, IReadOnlyList<Requirement> Requirements, IReadOnlyList<string> Prerequisites, string PlacementType, string UnlockPolicy, Footprint? Footprint)
{
    /// <summary>Format 2. Only authored art that still makes sense when mirrored sets this.</summary>
    public bool AllowMirror { get; init; }

    [JsonIgnore]
    public bool IsMovable => PlacementType == "freePlacement";
}

public sealed record OrderDef(string Id, string NameKey, bool Repeatable, int Weight, IReadOnlyList<Requirement> Requirements, IReadOnlyList<string> Prerequisites, IReadOnlyList<string> RewardIds);

public sealed record ChallengeCondition(string Type, int Target)
{
    public string? Statistic { get; init; }

    public string? FilterId { get; init; }

    public IReadOnlyList<string>? ItemIds { get; init; }

    public IReadOnlyList<string>? RecipeIds { get; init; }
}

public sealed record ChallengeDef(string Id, string NameKey, ChallengeCondition Condition, IReadOnlyList<string> RewardIds);

public sealed record RewardAction(string Type)
{
    public string? GeneratorId { get; init; }

    public string? RecipeId { get; init; }

    public string? DecorationId { get; init; }

    public string? ProjectId { get; init; }

    public string? ItemId { get; init; }

    public int Quantity { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    public IReadOnlyList<Cell>? Cells { get; init; }
}

public sealed record RewardDef(string Id, IReadOnlyList<RewardAction> Actions);

public sealed record SlotDef(string Id, int X, int Y, int Width, int Height)
{
    [JsonIgnore]
    public CellRect Rect => new(X, Y, Width, Height);
}

public sealed record LayoutDef(string Projection, int Width, int Height, int TileWidth, int TileHeight, string BackgroundAssetId, IReadOnlyList<SlotDef> Slots, IReadOnlyList<CellRect> FreeDecorationAreas);

public sealed record Anchor(double X, double Y);

public sealed record AssetDef(string Kind, string Path)
{
    public int LogicalWidth { get; init; }

    public int LogicalHeight { get; init; }

    public Anchor? Anchor { get; init; }

    [JsonIgnore]
    public bool IsImage => Kind == "image";
}

public sealed record ZoneDef(string NameKey, string DescriptionKey, string ThumbnailAssetId, IReadOnlyList<string> CompletionProjectIds);

public sealed record ZoneManifest(string Type, int FormatVersion, string ZoneId, string Slug, string ContentVersion, string MinimumEngineVersion, string Publisher, string DefaultLocale, IReadOnlyList<string> SupportedLocales, IReadOnlyDictionary<string, string> Files);

/// <summary>Strings used by definitions, so that a typo cannot silently disable a rule.</summary>
public static class Statistics
{
    public const string ItemsGenerated = "itemsGenerated";
    public const string MergesCompleted = "mergesCompleted";
    public const string OrdersCompleted = "ordersCompleted";
    public const string ProjectsCompleted = "projectsCompleted";
    public const string DecorationsConstructed = "decorationsConstructed";
    public const string DecorationsPlaced = "decorationsPlaced";
    public const string PointsEarned = "pointsEarned";
    public const string ItemsRecycled = "itemsRecycled";
    public const string ItemsDiscovered = "itemsDiscovered";
    public const string RecipesDiscovered = "recipesDiscovered";
}
