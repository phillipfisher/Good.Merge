namespace Good.Merge.Engine;

public enum ActionFailure
{
    None,
    NotFound,
    BoardFull,
    InvalidCell,
    CellOccupied,
    NoRecipe,
    NotMovable,
    NotRecyclable,
    StorageLocked,
    StorageFull,
    Locked,
    AlreadyOwned,
    NotOwned,
    NothingToDeliver,
    MissingItems,
    RenovationNotAllowed,
    OutsideArea,
    Occupied,
    MirrorNotAllowed,
    InvalidName,
    TooMany,
    InvalidLayout,
    NotRelevant,
    Unchanged,
}

/// <summary>Something that happened in a committed action, for animation, sound and announcements.</summary>
public abstract record GameEvent;

public sealed record ItemGenerated(string GeneratorInstanceId, Placement Item) : GameEvent;

public sealed record ItemsMerged(string RecipeId, string SourceInstanceId, string TargetInstanceId, Placement Result, bool Guaranteed) : GameEvent;

public sealed record ItemMoved(string InstanceId, Cell From, Cell To) : GameEvent;

public sealed record ItemRemoved(string InstanceId, string ItemId, RemovalReason Reason) : GameEvent;

public enum RemovalReason
{
    Recycled,
    Stored,
    Delivered,
}

public sealed record ItemDiscovered(string ItemId) : GameEvent;

public sealed record RecipeDiscovered(string RecipeId) : GameEvent;

public sealed record StyleCompleted(string DecorationId, string ProjectId, bool Renovation) : GameEvent;

public sealed record ProjectCompleted(string ProjectId, string DecorationId, IReadOnlyList<RewardAction> Rewards) : GameEvent;

public sealed record ZoneCompleted : GameEvent;

public sealed record DecorationBuilt(string InstanceId, string DecorationId) : GameEvent;

public sealed record OrderCompleted(string OrderId, int Points) : GameEvent;

public sealed record ChallengeCompleted(string ChallengeId) : GameEvent;

public sealed record RewardArrived(string RewardId, RewardAction Action) : GameEvent;

/// <summary>State is the new state after success and the untouched original after failure.</summary>
public sealed record ActionResult(ActionFailure Failure, ZoneState State, IReadOnlyList<GameEvent> Events)
{
    public bool Success => Failure == ActionFailure.None;
}

/// <summary>Randomness and new instance IDs. Injected so that tests and simulations are repeatable.</summary>
public interface IRandomSource
{
    /// <summary>A uniform integer from 0 up to but excluding <paramref name="exclusiveMax"/>.</summary>
    int Next(int exclusiveMax);

    string NewId();
}

public sealed class SystemRandomSource : IRandomSource
{
    public int Next(int exclusiveMax) => Random.Shared.Next(exclusiveMax);

    public string NewId() => Guid.NewGuid().ToString("D");
}

public sealed class SeededRandomSource(int seed) : IRandomSource
{
    private readonly Random _random = new(seed);

    /// <summary>How often a value was drawn, for proving that failed actions draw nothing.</summary>
    public int Draws { get; private set; }

    public int Next(int exclusiveMax)
    {
        Draws++;
        return _random.Next(exclusiveMax);
    }

    public string NewId()
    {
        var bytes = new byte[16];
        _random.NextBytes(bytes);
        return new Guid(bytes).ToString("D");
    }
}
