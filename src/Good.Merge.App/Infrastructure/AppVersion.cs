using System.Reflection;

namespace Good.Merge.App.Infrastructure;

/// <summary>The version from the project file, identical on every platform.</summary>
public static class AppVersion
{
    public static string Display { get; } = Read("DisplayVersion");

    public static string Build { get; } = Read("BuildNumber");

    private static string Read(string key) =>
        typeof(AppVersion).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value ?? "?";
}
