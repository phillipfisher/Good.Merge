using Good.Merge.Engine;

namespace Good.Merge.Client;

/// <summary>
/// Three short tips on the player's real zone. A tip ends when the player does the thing, however they do it.
/// </summary>
public static class Tutorial
{
    public static TutorialStep Advance(TutorialStep step, IReadOnlyList<GameEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        return step switch
        {
            TutorialStep.Generate when events.Any(e => e is ItemGenerated) => TutorialStep.Merge,
            TutorialStep.Merge when events.Any(e => e is ItemsMerged) => TutorialStep.Deliver,
            TutorialStep.Deliver when events.Any(e => e is ItemRemoved { Reason: RemovalReason.Delivered }) => TutorialStep.Done,
            _ => step,
        };
    }

    public static TutorialStep Next(TutorialStep step) => step >= TutorialStep.Deliver ? TutorialStep.Done : step + 1;
}
