namespace Good.Merge.Content;

public enum PackageError
{
    /// <summary>Damaged, unsafe, or not what its manifest says.</summary>
    Invalid,

    /// <summary>A newer format or engine is required.</summary>
    NeedsNewerApp,

    /// <summary>Fine in itself, but not for the installed zone or an existing save.</summary>
    Incompatible,

    /// <summary>The device or the chosen storage limit has no room.</summary>
    NoSpace,
}

/// <summary>A package was rejected. Nothing was installed or changed.</summary>
public sealed class PackageException(PackageError error, string message, Exception? inner = null) : Exception(message, inner)
{
    public PackageError Error { get; } = error;
}

public static class EngineInfo
{
    /// <summary>Compared with minimumEngineVersion of packages.</summary>
    public const string Version = "1.0.0";

    public const int LatestFormat = 2;

    /// <summary>Compares two validated three-part versions numerically.</summary>
    public static int Compare(string a, string b) => System.Version.Parse(a).CompareTo(System.Version.Parse(b));
}
