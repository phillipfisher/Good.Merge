namespace Good.Merge.Content;

public static class AtomicFile
{
    /// <summary>
    /// Replaces a file completely or not at all. The new bytes are flushed to the device before the rename, and the
    /// previous version is kept beside it when <paramref name="backup"/> is given.
    /// </summary>
    public static void Write(string path, ReadOnlySpan<byte> data, string? backup = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(data);
            stream.Flush(flushToDisk: true);
        }

        if (backup is not null && File.Exists(path))
        {
            File.Replace(temporary, path, backup);
        }
        else
        {
            File.Move(temporary, path, overwrite: true);
        }
    }
}
