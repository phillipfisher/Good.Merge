using Good.Merge.Content;

namespace Good.Merge.Client;

/// <summary>Keeps the zone that ships with the app installed, so that a first start and a damaged install both work offline.</summary>
public static class StarterContent
{
    public static string Ensure(ContentStore store, Stream archive)
    {
        ArgumentNullException.ThrowIfNull(store);
        string zoneId;
        string version;
        using (var package = new PackageArchive(archive))
        {
            var manifest = StrictJson.Parse(package.Read("manifest.json"), "manifest.json");
            zoneId = manifest.GetProperty("zoneId").GetString()!;
            version = manifest.GetProperty("contentVersion").GetString()!;
        }

        var installed = store.FindZone(zoneId);
        if (installed is not null && !IsUsable(store, zoneId))
        {
            store.Forget(zoneId);
            installed = null;
        }

        if (installed is null || EngineInfo.Compare(version, installed.ContentVersion) > 0)
        {
            archive.Position = 0;
            store.InstallZone(archive, bundled: true);
        }

        return zoneId;
    }

    private static bool IsUsable(ContentStore store, string zoneId)
    {
        try
        {
            store.LoadZone(zoneId);
            return true;
        }
        catch (Exception ex) when (ex is PackageException or IOException)
        {
            return false;
        }
    }
}
