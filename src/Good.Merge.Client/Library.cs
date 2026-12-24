using Good.Merge.Content;

namespace Good.Merge.Client;

public enum ZoneProgress
{
    NotStarted,
    InProgress,
    Completed,
}

/// <summary>One card in Explore Zones.</summary>
public sealed record LibraryZone(string ZoneId, string Name, CatalogZone? Entry, InstalledPackage? Installed, ZoneProgress Progress, SaveHeader? Save, IReadOnlyList<string> MissingZones)
{
    /// <summary>Started zones stay open even if the catalog adds a requirement later.</summary>
    public bool IsLocked => MissingZones.Count > 0 && Save is null;
}

public static class ZoneLibrary
{
    /// <summary>Catalog zones in progression order, followed by installed or saved zones the catalog does not list.</summary>
    public static IReadOnlyList<LibraryZone> Build(CatalogDocument catalog, InstalledContent installed, IReadOnlyDictionary<string, SaveHeader> saves)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(installed);
        ArgumentNullException.ThrowIfNull(saves);
        var names = catalog.Zones.ToDictionary(z => z.ZoneId, z => z.Name);
        var list = Ordered(catalog.Zones).Select(z => Card(z.ZoneId, z.Name, z)).ToList();
        list.AddRange(installed.Zones.Where(z => !names.ContainsKey(z.Id)).Select(z => Card(z.Id, z.Name, null)));
        return list;

        LibraryZone Card(string id, string name, CatalogZone? entry)
        {
            var save = saves.GetValueOrDefault(id);
            return new LibraryZone(
                id, name, entry, installed.Zones.FirstOrDefault(z => z.Id == id),
                save is null ? ZoneProgress.NotStarted : save.IsComplete ? ZoneProgress.Completed : ZoneProgress.InProgress,
                save, [.. (entry?.Prerequisites ?? []).Where(p => saves.GetValueOrDefault(p) is not { IsComplete: true }).Select(p => names[p])]);
        }
    }

    private static IEnumerable<CatalogZone> Ordered(IReadOnlyList<CatalogZone> zones)
    {
        var done = new HashSet<string>();
        while (zones.FirstOrDefault(z => !done.Contains(z.ZoneId) && z.Prerequisites.All(done.Contains)) is { } next)
        {
            done.Add(next.ZoneId);
            yield return next;
        }
    }
}
