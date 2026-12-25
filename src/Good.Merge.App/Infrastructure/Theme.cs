using Good.Merge.Client;
using Good.Merge.Rendering;

namespace Good.Merge.App.Infrastructure;

/// <summary>The design tokens of docs/design. Every color is a light and dark pair; high contrast swaps the pairs.</summary>
public static class Theme
{
    public const double MinTouch = 48;
    public const double MaxContentWidth = 720;
    private static bool _contrast;

    /// <summary>Raised when pages have to be built again, for example for another text size.</summary>
    public static event Action? Changed;

    /// <summary>Grows with every change so that hidden pages notice it when they return.</summary>
    public static int Version { get; private set; }

    /// <summary>The player's own text size on top of the system's.</summary>
    public static double TextScale { get; private set; } = 1;

    public static (Color Light, Color Dark) Background { get; } = Pair("#FAF5E9", "#1B2D25");

    public static (Color Light, Color Dark) Surface { get; } = Pair("#FFFDF7", "#263B30");

    public static (Color Light, Color Dark) Text => _contrast ? Pair("#000000", "#FFFFFF") : Pair("#30483E", "#ECF2E6");

    public static (Color Light, Color Dark) TextSecondary => _contrast ? Pair("#1E2E27", "#F0F5EC") : Pair("#57685E", "#B9CBBD");

    public static (Color Light, Color Dark) Outline => _contrast ? Pair("#30483E", "#ECF2E6") : Pair("#DDDCD0", "#49604F");

    public static (Color Light, Color Dark) Primary => _contrast ? Pair("#1F4229", "#B6E3BC") : Pair("#426B4D", "#487B51");

    public static (Color Light, Color Dark) OnPrimary => _contrast ? Pair("#FFFFFF", "#0B1A11") : Pair("#FFFDF7", "#FFFFFF");

    /// <summary>Primary as a foreground, readable on surfaces.</summary>
    public static (Color Light, Color Dark) Accent => _contrast ? Pair("#1F4229", "#D2F3D6") : Pair("#426B4D", "#A9D3AC");

    public static (Color Light, Color Dark) Soft { get; } = Pair("#E9EFDF", "#334A39");

    public static (Color Light, Color Dark) Track { get; } = Pair("#E3E5DA", "#3A5042");

    /// <summary>The empty part of switches and sliders, which has to stand out from the card behind it.</summary>
    public static (Color Light, Color Dark) TrackOff { get; } = Pair("#A9B3A4", "#62796B");

    /// <summary>Dark enough in both modes for the white thumb.</summary>
    public static (Color Light, Color Dark) SwitchOn { get; } = Pair("#436B4D", "#4C8A5E");

    public static (Color Light, Color Dark) Bar { get; } = Pair("#72977B", "#91BC91");

    public static (Color Light, Color Dark) Gold { get; } = Pair("#FBEFCF", "#4E4226");

    public static (Color Light, Color Dark) GoldEdge { get; } = Pair("#E7B65C", "#C99B45");

    public static (Color Light, Color Dark) OnGold { get; } = Pair("#6B4A12", "#F7E3B4");

    public static (Color Light, Color Dark) Danger { get; } = Pair("#A03939", "#B94949");

    public static (Color Light, Color Dark) DangerText { get; } = Pair("#A03939", "#FFB4AE");

    public static (Color Light, Color Dark) World { get; } = Pair("#E5EFDF", "#284334");

    public static (Color Light, Color Dark) OnDanger { get; } = Pair("#FFFFFF", "#FFFFFF");

    /// <summary>Colors of the shared player, PIN and time screens.</summary>
    public static Good.Family.Client.FamilyTheme Family { get; } = new(
        new(Background.Light, Surface.Light, Color.FromArgb("#30483E"), Color.FromArgb("#57685E"), Color.FromArgb("#426B4D"), Color.FromArgb("#FFFDF7"), Color.FromArgb("#DDDCD0"), Danger.Light),
        new(Background.Dark, Surface.Dark, Color.FromArgb("#ECF2E6"), Color.FromArgb("#B9CBBD"), Color.FromArgb("#487B51"), Colors.White, Color.FromArgb("#49604F"), Color.FromArgb("#FFB4AE")));

    public static bool IsDark => Application.Current?.RequestedTheme == AppTheme.Dark;

    public static ScenePalette Palette => (IsDark ? ScenePalette.Dark : ScenePalette.Light) is var p && _contrast ? p.WithHighContrast(IsDark) : p;

    public static Color Resolve((Color Light, Color Dark) pair) => IsDark ? pair.Dark : pair.Light;

    public static T Themed<T>(this T element, BindableProperty property, (Color Light, Color Dark) pair)
        where T : BindableObject
    {
        element.SetAppThemeColor(property, pair.Light, pair.Dark);
        return element;
    }

    public static void Apply(PlayerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _contrast = settings.HighContrast;
        TextScale = settings.TextSize switch
        {
            TextSize.Large => 1.15,
            TextSize.ExtraLarge => 1.35,
            _ => 1,
        };
        if (Application.Current is { } app)
        {
            app.UserAppTheme = settings.Mode switch
            {
                InterfaceMode.Light => AppTheme.Light,
                InterfaceMode.Dark => AppTheme.Dark,
                _ => AppTheme.Unspecified,
            };
        }

        RaiseChanged();
    }

    public static void RaiseChanged()
    {
        Version++;
        Changed?.Invoke();
    }

    private static (Color Light, Color Dark) Pair(string light, string dark) => (Color.FromArgb(light), Color.FromArgb(dark));
}
