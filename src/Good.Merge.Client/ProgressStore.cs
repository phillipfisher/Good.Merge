using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Good.Merge.Content;
using Good.Merge.Engine;

namespace Good.Merge.Client;

/// <summary>What is known about a save without its zone. The counts let the library show progress for removed zones.</summary>
public sealed record SaveHeader(int Format, string ContentVersion, string Sha256, int Completed, int Total, DateTimeOffset SavedAt)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsComplete => Total > 0 && Completed >= Total;
}

public enum SaveCondition
{
    None,
    Good,

    /// <summary>The newest file was damaged and the one before it was used.</summary>
    RecoveredFromBackup,
}

public sealed record StoredProgress(SaveCondition Condition, SaveHeader? Header, ZoneState? State);

/// <summary>Neither the save nor its backup can be read. Both files are still there.</summary>
public sealed class DamagedSaveException(string zoneId) : Exception($"The progress of zone {zoneId} cannot be read.");

/// <summary>
/// Progress of one player: one file per zone with a one-line header and the save format's progress.json. The previous
/// version stays beside it, so a damaged file costs at most the last action.
/// </summary>
public sealed class ProgressStore(string folder, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private string OldFolder => folder + ".old";

    private string NewFolder => folder + ".new";

    /// <summary>Every zone this player has progress in, including zones that are not installed now.</summary>
    public IReadOnlyDictionary<string, SaveHeader> Headers()
    {
        var headers = new Dictionary<string, SaveHeader>();
        if (Directory.Exists(folder))
        {
            foreach (var zoneId in Directory.EnumerateFiles(folder, "*.save*").Select(f => Path.GetFileName(f).Split('.')[0]).Distinct())
            {
                if ((TryRead(PathOf(zoneId)) ?? TryRead(BackupOf(zoneId))) is { } found)
                {
                    headers[zoneId] = found.Header;
                }
            }
        }

        return headers;
    }

    /// <summary>Zones with files that cannot be read any more.</summary>
    public IReadOnlyList<string> Damaged()
    {
        var readable = Headers();
        return Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "*.save*").Select(f => Path.GetFileName(f).Split('.')[0]).Distinct().Where(z => !readable.ContainsKey(z))]
            : [];
    }

    public StoredProgress Load(string zoneId)
    {
        if (TryRead(PathOf(zoneId)) is { } current)
        {
            return new StoredProgress(SaveCondition.Good, current.Header, current.State);
        }

        if (TryRead(BackupOf(zoneId)) is { } backup)
        {
            // Without a current file the last write was interrupted between two renames; nothing was lost then either.
            return new StoredProgress(File.Exists(PathOf(zoneId)) ? SaveCondition.RecoveredFromBackup : SaveCondition.Good, backup.Header, backup.State);
        }

        return File.Exists(PathOf(zoneId)) || File.Exists(BackupOf(zoneId))
            ? throw new DamagedSaveException(zoneId)
            : new StoredProgress(SaveCondition.None, null, null);
    }

    public SaveHeader Save(string zoneId, string contentVersion, ZoneState state, int completed, int total)
    {
        var progress = SavePackage.WriteProgress(state);
        var header = new SaveHeader(SavePackage.FormatVersion, contentVersion, Convert.ToHexStringLower(SHA256.HashData(progress)), completed, total, _time.GetUtcNow());
        byte[] file = [.. JsonSerializer.SerializeToUtf8Bytes(header, CompactJson.Default.SaveHeader), (byte)'\n', .. progress];

        // A damaged file must not replace the good backup.
        var keep = File.Exists(PathOf(zoneId)) && TryRead(PathOf(zoneId)) is not null;
        AtomicFile.Write(PathOf(zoneId), file, keep ? BackupOf(zoneId) : null);
        return header;
    }

    /// <summary>Erases a zone's progress after the player confirmed it.</summary>
    public void Delete(string zoneId)
    {
        File.Delete(BackupOf(zoneId));
        File.Delete(PathOf(zoneId));
    }

    /// <summary>Moves unreadable files out of the way so that the zone can start again. They are not deleted.</summary>
    public void SetAsideDamaged(string zoneId)
    {
        var stamp = _time.GetUtcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var kept = Directory.CreateDirectory(Path.Combine(folder, "damaged")).FullName;
        foreach (var path in new[] { PathOf(zoneId), BackupOf(zoneId) }.Where(File.Exists))
        {
            File.Move(path, Path.Combine(kept, $"{stamp}-{Path.GetFileName(path)}"), overwrite: true);
        }
    }

    /// <summary>
    /// Changes several zones completely or not at all: the changes are made in a copy of the folder, which then takes its
    /// place. When the app is stopped in between, <see cref="Recover"/> finds either the old or the new folder.
    /// </summary>
    public void Replace(Action<ProgressStore> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Recover();
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                var copy = Path.Combine(NewFolder, Path.GetRelativePath(folder, path));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(path, copy);
            }

            change(new ProgressStore(NewFolder, _time));
            Directory.CreateDirectory(NewFolder);
            Directory.Move(folder, OldFolder);
            Directory.Move(NewFolder, folder);
        }
        catch
        {
            Recover();
            throw;
        }

        TryDeleteFolder(OldFolder);
    }

    /// <summary>Finishes or undoes an interrupted <see cref="Replace"/>. Until the last step the old folder counts.</summary>
    public void Recover()
    {
        if (!Directory.Exists(folder) && Directory.Exists(OldFolder))
        {
            Directory.Move(OldFolder, folder);
        }

        TryDeleteFolder(OldFolder);
        TryDeleteFolder(NewFolder);
    }

    private static void TryDeleteFolder(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It is only a leftover; the next start tries again.
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private static (SaveHeader Header, ZoneState State)? TryRead(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var bytes = File.ReadAllBytes(path);
        var end = Array.IndexOf(bytes, (byte)'\n');
        if (end < 0)
        {
            return null;
        }

        try
        {
            var header = JsonSerializer.Deserialize(bytes.AsSpan(0, end), CompactJson.Default.SaveHeader);
            var progress = bytes.AsMemory(end + 1);
            return header is { Sha256: not null, ContentVersion: not null } && Convert.ToHexStringLower(SHA256.HashData(progress.Span)) == header.Sha256
                ? (header, SavePackage.ReadProgress(progress, header.Format))
                : null;
        }
        catch (Exception ex) when (ex is JsonException or PackageException)
        {
            return null;
        }
    }

    private string PathOf(string zoneId) => Path.Combine(folder, zoneId + ".save");

    private string BackupOf(string zoneId) => Path.Combine(folder, zoneId + ".save.bak");
}
