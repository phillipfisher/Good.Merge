using Good.Merge.Engine;

namespace Good.Merge.Client;

public sealed class StateChangedEventArgs(ZoneState before, ActionResult result) : EventArgs
{
    public ZoneState Before { get; } = before;

    public ActionResult Result { get; } = result;
}

/// <summary>
/// One open zone. Every action is written to disk before anyone sees its result. If writing fails, the result is held back
/// and nothing else can happen until a retry succeeds, so the screen never shows progress that could disappear.
/// </summary>
public sealed class ZoneSession
{
    private readonly ProgressStore _store;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ActionResult? _unsaved;

    internal ZoneSession(ZoneContent zone, ProgressStore store, ZoneState state, IRandomSource random, SaveCondition condition)
    {
        _store = store;
        Engine = new ZoneEngine(zone, random);
        State = state;
        Condition = condition;
    }

    /// <summary>Raised on the caller's context after an action was saved.</summary>
    public event EventHandler<StateChangedEventArgs>? Changed;

    /// <summary>Raised when saving fails and when a retry succeeds.</summary>
    public event EventHandler? SaveProblemChanged;

    public ZoneEngine Engine { get; }

    public ZoneContent Zone => Engine.Zone;

    /// <summary>The committed state. Treat it as read-only.</summary>
    public ZoneState State { get; private set; }

    public SaveCondition Condition { get; }

    public bool HasSaveProblem => _unsaved is not null;

    /// <summary>Runs one action. The result is null when an earlier action still waits for its save.</summary>
    public async Task<ActionResult?> RunAsync(Func<ZoneEngine, ZoneState, ActionResult> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await _gate.WaitAsync();
        try
        {
            if (_unsaved is not null)
            {
                return null;
            }

            var result = action(Engine, State);
            if (!result.Success)
            {
                return result;
            }

            _unsaved = result;
            return await CommitAsync(announce: true) ? result : null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Writes a held-back result again. True when nothing is unsaved any more.</summary>
    public async Task<bool> RetryAsync()
    {
        await _gate.WaitAsync();
        try
        {
            return _unsaved is null || await CommitAsync(announce: false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Waits for a running save. Throws when progress is still unsaved, as Good.Frame expects.</summary>
    public async Task FlushAsync()
    {
        if (!await RetryAsync())
        {
            throw new IOException("Progress could not be saved.");
        }
    }

    /// <summary>For replacing the state as a whole, for example after an import.</summary>
    internal async Task<bool> ReplaceAsync(ZoneState state) =>
        await RunAsync((_, _) => new ActionResult(ActionFailure.None, state, [])) is not null;

    private async Task<bool> CommitAsync(bool announce)
    {
        var result = _unsaved!;
        try
        {
            await Task.Run(() => Write(_store, Engine, result.State));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (announce)
            {
                SaveProblemChanged?.Invoke(this, EventArgs.Empty);
            }

            return false;
        }

        _unsaved = null;
        var before = State;
        State = result.State;
        if (!announce)
        {
            SaveProblemChanged?.Invoke(this, EventArgs.Empty);
        }

        Changed?.Invoke(this, new StateChangedEventArgs(before, result));
        return true;
    }

    internal static void Write(ProgressStore store, ZoneEngine engine, ZoneState state) =>
        store.Save(engine.Zone.ZoneId, engine.Zone.Manifest.ContentVersion, state, engine.CompletedMainProjects(state), engine.Zone.Zone.CompletionProjectIds.Count);
}
