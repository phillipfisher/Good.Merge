namespace Good.Merge.Client;

public enum InterfaceMode
{
    System,
    Light,
    Dark,
}

public enum TextSize
{
    System,
    Large,
    ExtraLarge,
}

/// <summary>Preferences of one player. The defaults are the ones in docs/design/SETTINGS.md.</summary>
public sealed record PlayerSettings
{
    public bool MergeHints { get; init; } = true;

    public bool ConfirmRecycling { get; init; } = true;

    public bool OutputPreview { get; init; } = true;

    public bool Celebrations { get; init; } = true;

    public bool TutorialTips { get; init; } = true;

    public bool Music { get; init; } = true;

    public double MusicVolume { get; init; } = 0.5;

    public bool Sound { get; init; } = true;

    public double SoundVolume { get; init; } = 0.75;

    public bool Haptics { get; init; } = true;

    public InterfaceMode Mode { get; init; }

    public bool AmbientAnimations { get; init; } = true;

    public bool ReduceMotion { get; init; }

    public bool HighContrast { get; init; }

    public bool TierNumbers { get; init; }

    public bool ExtraIndicators { get; init; }

    public bool TapToMerge { get; init; }

    public TextSize TextSize { get; init; }

    /// <summary>A shipped locale, or null to follow the system.</summary>
    public string? Language { get; init; }

    /// <summary>Zone ID and theme pack ID as "zone=pack" pairs. Original has no entry. Never part of progress or exports.</summary>
    public string ZoneThemes { get; init; } = string.Empty;

    public string? ThemeOf(string zoneId) =>
        ZoneThemes.Split(';').Select(p => p.Split('=')).FirstOrDefault(p => p.Length == 2 && p[0] == zoneId)?[1];

    public PlayerSettings WithTheme(string zoneId, string? packId)
    {
        var others = ZoneThemes.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith(zoneId + "=", StringComparison.Ordinal));
        return this with { ZoneThemes = string.Join(';', packId is null ? others : others.Append($"{zoneId}={packId}")) };
    }
}

/// <summary>Preferences about shared content on this device.</summary>
public sealed record DeviceSettings
{
    /// <summary>Limit for installed content in bytes, or null for unlimited.</summary>
    public long? StorageLimit { get; init; }

    public bool CellularDownloads { get; init; }

    public bool DailyRefresh { get; init; } = true;

    public DateTimeOffset? LastCatalogCheck { get; init; }
}

public enum PlayView
{
    Merge,
    World,
}

public enum SplitPreference
{
    Split,
    MaximizeMerge,
    MaximizeWorld,
}

public enum TutorialStep
{
    Generate,
    Merge,
    Deliver,
    Done,
}

/// <summary>Where the player left off in one zone.</summary>
public sealed record ZoneView(string ZoneId)
{
    public PlayView View { get; init; }

    public SplitPreference Split { get; init; }

    public string? Selected { get; init; }

    public double? CameraX { get; init; }

    public double? CameraY { get; init; }

    public double? CameraZoom { get; init; }
}

/// <summary>Navigation state of one player. Losing it loses no progress.</summary>
public sealed record ViewState
{
    public string? LastZoneId { get; init; }

    public TutorialStep Tutorial { get; init; }

    public IReadOnlyList<ZoneView> Zones { get; init; } = [];

    public ZoneView Zone(string zoneId) => Zones.FirstOrDefault(z => z.ZoneId == zoneId) ?? new ZoneView(zoneId);

    public ViewState With(ZoneView view) => this with { Zones = [.. Zones.Where(z => z.ZoneId != view.ZoneId), view] };
}
