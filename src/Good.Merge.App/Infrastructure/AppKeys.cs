namespace Good.Merge.App.Infrastructure;

public enum AppKey
{
    Left,
    Right,
    Up,
    Down,
    Activate,
    Back,
    ZoomIn,
    ZoomOut,
    ResetCamera,
    SwitchView,
    Generate,
    Flip,
}

/// <summary>Hardware keyboard commands, sent to the visible page by the platform code.</summary>
public static class AppKeys
{
    /// <summary>True when the page used the key.</summary>
    public static bool Send(AppKey key) => Nav.Top?.HandleKey(key) == true;
}
