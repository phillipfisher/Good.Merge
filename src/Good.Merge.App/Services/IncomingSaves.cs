using System.Collections.Concurrent;

namespace Good.Merge.App.Services;

/// <summary>Save files opened with Good Merge from outside, already copied into the cache. The home page offers to import them.</summary>
public static class IncomingSaves
{
    private static readonly ConcurrentQueue<(string Name, string Path)> Queue = [];

    public static event Action? Arrived;

    public static void Add(string name, string path)
    {
        Queue.Enqueue((name, path));
        Arrived?.Invoke();
    }

    public static bool TryTake(out (string Name, string Path) file) => Queue.TryDequeue(out file);
}
