using Good.Merge.Content;
using Good.Merge.Engine;

namespace Good.Merge.Client;

public enum ImportProblem
{
    None,

    /// <summary>Damaged, changed, or not a Good Merge save.</summary>
    Invalid,

    NeedsNewerApp,
    ZoneNotInstalled,
    NeedsNewerZone,
}

/// <summary>A checked save that has not replaced anything yet.</summary>
public sealed record ImportCandidate(ImportProblem Problem, string Detail, SaveContent? Save, ZoneContent? Zone);

/// <summary>Everything that belongs to one player: progress, preferences and the open zone. Keyed by the shared player ID.</summary>
public sealed class PlayerSession
{
    private readonly ContentStore _content;
    private readonly IRandomSource _random;
    private readonly ProgressStore _progress;

    public PlayerSession(string folder, ContentStore content, IRandomSource? random = null, TimeProvider? time = null)
    {
        _content = content;
        _random = random ?? new SystemRandomSource();
        _progress = new ProgressStore(Path.Combine(folder, "zones"), time);
        Settings = new JsonFile<PlayerSettings>(Path.Combine(folder, "settings.json"), ClientJson.Default.PlayerSettings);
        View = new JsonFile<ViewState>(Path.Combine(folder, "view.json"), ClientJson.Default.ViewState);
    }

    public JsonFile<PlayerSettings> Settings { get; }

    public JsonFile<ViewState> View { get; }

    /// <summary>The zone in memory, or null before the first one is opened.</summary>
    public ZoneSession? Zone { get; private set; }

    public IReadOnlyDictionary<string, SaveHeader> Progress() => _progress.Headers();

    /// <summary>Reads progress for the player picker without creating anything.</summary>
    public static SaveHeader? Peek(string folder) =>
        new ProgressStore(Path.Combine(folder, "zones")).Headers().Values.MaxBy(h => h.SavedAt);

    /// <summary>Opens an installed zone, starting it when the player has no progress there. Slow; call it off the UI thread.</summary>
    /// <exception cref="DamagedSaveException">The save cannot be read.</exception>
    /// <exception cref="PackageException">The zone cannot be loaded, or is older than the save.</exception>
    public async Task<ZoneSession> OpenZoneAsync(string zoneId)
    {
        if (Zone is { } open)
        {
            await open.FlushAsync();
            if (open.Zone.ZoneId == zoneId && _content.FindZone(zoneId)?.ContentVersion == open.Zone.Manifest.ContentVersion)
            {
                return open;
            }
        }

        var zone = _content.LoadZone(zoneId);
        var engine = new ZoneEngine(zone, _random);
        var stored = _progress.Load(zoneId);
        ZoneState state;
        if (stored.State is null)
        {
            state = engine.CreateInitialState();
            ZoneSession.Write(_progress, engine, state);
        }
        else
        {
            if (EngineInfo.Compare(stored.Header!.ContentVersion, zone.Manifest.ContentVersion) > 0)
            {
                throw new PackageException(PackageError.Incompatible, "the progress was saved with a newer version of the zone");
            }

            if (StateValidator.Validate(zone, stored.State).Count > 0)
            {
                throw new DamagedSaveException(zoneId);
            }

            state = engine.Refresh(stored.State);
        }

        Zone = new ZoneSession(zone, _progress, state, _random, stored.Condition);
        View.Update(v => v with { LastZoneId = zoneId });
        return Zone;
    }

    public Task FlushAsync() => Zone?.FlushAsync() ?? Task.CompletedTask;

    /// <summary>Writes the last committed progress of a zone as a portable file.</summary>
    public async Task ExportAsync(string zoneId, Stream target, DateTimeOffset now)
    {
        await FlushAsync();
        var stored = _progress.Load(zoneId);
        SavePackage.Write(target, new SaveContent(zoneId, stored.Header!.ContentVersion, now, stored.State!));
    }

    /// <summary>Checks a file completely without changing anything.</summary>
    public ImportCandidate CheckImport(Stream file)
    {
        SaveContent save;
        try
        {
            using var archive = new PackageArchive(file);
            save = SavePackage.Read(archive);
        }
        catch (PackageException ex)
        {
            return new ImportCandidate(ex.Error == PackageError.NeedsNewerApp ? ImportProblem.NeedsNewerApp : ImportProblem.Invalid, ex.Message, null, null);
        }

        if (_content.FindZone(save.ZoneId) is null)
        {
            return new ImportCandidate(ImportProblem.ZoneNotInstalled, save.ZoneId, save, null);
        }

        var zone = _content.LoadZone(save.ZoneId);
        if (EngineInfo.Compare(save.ContentVersion, zone.Manifest.ContentVersion) > 0)
        {
            return new ImportCandidate(ImportProblem.NeedsNewerZone, save.ContentVersion, save, zone);
        }

        var problems = StateValidator.Validate(zone, save.State);
        return problems.Count > 0
            ? new ImportCandidate(ImportProblem.Invalid, problems[0], save, zone)
            : new ImportCandidate(ImportProblem.None, string.Empty, save, zone);
    }

    /// <summary>Replaces the player's progress in that zone. The old progress stays if anything fails.</summary>
    public async Task ReplaceAsync(ImportCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate is not { Problem: ImportProblem.None, Save: { } save, Zone: { } zone })
        {
            throw new ArgumentException("Only a checked save can replace progress.", nameof(candidate));
        }

        var engine = new ZoneEngine(zone, _random);
        await StartOverAsync(engine, engine.Refresh(save.State));
    }

    /// <summary>Erases this player's progress in one zone, including the backup, because erasing is the point.</summary>
    public void ResetZone(string zoneId)
    {
        _progress.Delete(zoneId);
        if (Zone?.Zone.ZoneId == zoneId)
        {
            Zone = null;
        }

        View.Update(v => v with { Zones = [.. v.Zones.Where(z => z.ZoneId != zoneId)], LastZoneId = v.LastZoneId == zoneId ? null : v.LastZoneId });
    }

    /// <summary>Erases this player's progress in every zone. Preferences, players and installed content stay.</summary>
    public void ResetAll()
    {
        foreach (var zoneId in _progress.Headers().Keys)
        {
            ResetZone(zoneId);
        }

        View.Update(_ => new ViewState());
    }

    /// <summary>Starts a zone again whose save is unreadable. The damaged files are kept.</summary>
    public void SetAsideDamaged(string zoneId) => _progress.SetAsideDamaged(zoneId);

    private async Task StartOverAsync(ZoneEngine engine, ZoneState state)
    {
        if (Zone is { } open && open.Zone.ZoneId == engine.Zone.ZoneId)
        {
            if (!await open.ReplaceAsync(state))
            {
                throw new IOException("Progress could not be saved.");
            }

            return;
        }

        await Task.Run(() => ZoneSession.Write(_progress, engine, state));
    }
}
