using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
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

public enum RestoreStatus
{
    /// <summary>The backup and this device differ, or the device has no progress there.</summary>
    Available,

    /// <summary>The device already has exactly this progress.</summary>
    Same,

    NeedsNewerZone,

    /// <summary>The progress does not fit the installed zone.</summary>
    Invalid,
}

/// <summary>One zone of a checked backup beside what the device has now.</summary>
/// <param name="Installed">When false, the progress can be restored but only played after a download.</param>
public sealed record RestoreZone(BackupZone Backup, SaveHeader? Current, RestoreStatus Status, int Completed, int Total, bool Installed)
{
    /// <summary>Like Good Pixel, a restore does not lose completed work unless the player asks for that.</summary>
    public bool Suggested => Status == RestoreStatus.Available && (Current is null || Completed >= Current.Completed);
}

/// <summary>A checked backup that has not changed anything yet.</summary>
public sealed record RestorePlan(ImportProblem Problem, BackupContent? Backup, IReadOnlyList<RestoreZone> Zones);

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
        _progress.Recover();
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

    /// <summary>Writes everything of this player into one file. Returns zones that are missing in it because their files are damaged.</summary>
    public async Task<IReadOnlyList<string>> BackupAsync(Stream target, string appVersion, DateTimeOffset now)
    {
        await FlushAsync();
        return await Task.Run(() =>
        {
            var zones = new List<BackupZone>();
            foreach (var zoneId in _progress.Headers().Keys.Order(StringComparer.Ordinal))
            {
                var (_, header, state) = _progress.Load(zoneId);
                zones.Add(new BackupZone(zoneId, header!.ContentVersion, header.Completed, header.Total, header.SavedAt, state!));
            }

            var last = zones.Any(z => z.ZoneId == View.Current.LastZoneId) ? View.Current.LastZoneId : null;
            var settings = JsonSerializer.SerializeToUtf8Bytes(Settings.Current, ClientJson.Default.PlayerSettings);
            BackupPackage.Write(target, new BackupContent(now, appVersion, View.Current.Tutorial.ToString(), last, zones, settings));
            return _progress.Damaged();
        });
    }

    /// <summary>Checks a backup completely and compares it with this device, without changing anything.</summary>
    public RestorePlan CheckBackup(Stream file)
    {
        BackupContent backup;
        try
        {
            using var archive = new PackageArchive(file);
            backup = BackupPackage.Read(archive);
        }
        catch (PackageException ex)
        {
            return new RestorePlan(ex.Error == PackageError.NeedsNewerApp ? ImportProblem.NeedsNewerApp : ImportProblem.Invalid, null, []);
        }

        var current = _progress.Headers();
        return new RestorePlan(ImportProblem.None, backup, [.. backup.Zones.Select(z => Compare(z, current.GetValueOrDefault(z.ZoneId)))]);
    }

    /// <summary>
    /// Replaces the chosen zones, all or none. Zones that are not chosen or not in the backup stay as they are. No zone is
    /// open afterwards.
    /// </summary>
    public async Task RestoreAsync(RestorePlan plan, IReadOnlyCollection<string> zoneIds, bool settings)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var backup = plan.Backup ?? throw new ArgumentException("Only a checked backup can be restored.", nameof(plan));
        var chosen = plan.Zones.Where(z => z.Status == RestoreStatus.Available && zoneIds.Contains(z.Backup.ZoneId)).ToList();
        await FlushAsync();
        if (chosen.Count > 0)
        {
            await Task.Run(() => _progress.Replace(store =>
            {
                foreach (var zone in chosen)
                {
                    store.Save(zone.Backup.ZoneId, zone.Backup.ContentVersion, zone.Backup.State, zone.Completed, zone.Total);
                }
            }));
            Zone = null;
        }

        var last = chosen.Any(z => z.Installed && z.Backup.ZoneId == backup.LastZoneId) ? backup.LastZoneId : null;
        var tutorial = Enum.Parse<TutorialStep>(backup.Tutorial);
        View.Update(v => v with { LastZoneId = last ?? v.LastZoneId, Tutorial = tutorial > v.Tutorial ? tutorial : v.Tutorial });
        if (settings && backup.Settings is { } saved)
        {
            Settings.Update(s => Merge(s, saved));
        }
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

    private RestoreZone Compare(BackupZone backup, SaveHeader? current)
    {
        var (completed, total, status, installed) = (Math.Min(backup.Completed, backup.Total), backup.Total, RestoreStatus.Available, _content.FindZone(backup.ZoneId) is not null);
        if (installed)
        {
            var zone = _content.LoadZone(backup.ZoneId);
            if (EngineInfo.Compare(backup.ContentVersion, zone.Manifest.ContentVersion) > 0)
            {
                status = RestoreStatus.NeedsNewerZone;
            }
            else if (StateValidator.Validate(zone, backup.State).Count > 0)
            {
                status = RestoreStatus.Invalid;
            }
            else
            {
                (completed, total) = (new ZoneEngine(zone, _random).CompletedMainProjects(backup.State), zone.Zone.CompletionProjectIds.Count);
            }
        }

        if (status == RestoreStatus.Available && current?.Sha256 == PackageWriter.Hash(SavePackage.WriteProgress(backup.State)))
        {
            status = RestoreStatus.Same;
        }

        return new RestoreZone(backup, current, status, completed, total, installed);
    }

    /// <summary>Lays the preferences of a backup over the current ones, so that missing ones keep their value.</summary>
    private static PlayerSettings Merge(PlayerSettings current, byte[] saved)
    {
        var merged = JsonSerializer.SerializeToNode(current, ClientJson.Default.PlayerSettings)!.AsObject();
        // No language means "follow the system", which is a choice too.
        merged.Remove("language");
        foreach (var (name, value) in JsonNode.Parse(saved)!.AsObject())
        {
            merged[name] = value?.DeepClone();
        }

        var settings = merged.Deserialize(ClientJson.Default.PlayerSettings)!;
        try
        {
            _ = settings.Language is { } language ? new CultureInfo(language) : null;
            return settings;
        }
        catch (CultureNotFoundException)
        {
            return settings with { Language = current.Language };
        }
    }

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
