using Good.Frame;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Pages;
using Good.Merge.App.Services;

namespace Good.Merge.App;

public sealed class App : Application
{
    private readonly GoodFrameShell _shell;

    public App(GoodFrameShell shell)
    {
        _shell = shell;
        FileHelpers.CleanTempFolders();
        RequestedThemeChanged += (_, _) => Theme.RaiseChanged();
    }

    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
    {
        var window = _shell.CreateWindow("Good Merge");
        window.Stopped += (_, _) => GameHost.IfReady?.OnBackground();
        window.Resumed += (_, _) => GameHost.IfReady?.OnForeground();
        return window;
    }

    /// <summary>The main menu of the player whose data was just loaded.</summary>
    public static Page CreateRoot()
    {
        var nav = new NavigationPage(new HomePage());
        nav.Themed(NavigationPage.BarBackgroundColorProperty, Theme.Background).Themed(VisualElement.BackgroundColorProperty, Theme.Background);
#if IOS
        // Dragging items must never turn into a swipe back. Back is always the button.
        nav.HandlerChanged += (_, _) => DisableSwipeBack(nav);
        nav.Pushed += (_, _) => nav.Dispatcher.Dispatch(() => DisableSwipeBack(nav));
#endif
        return nav;
    }

#if IOS
    private static void DisableSwipeBack(NavigationPage nav)
    {
        var controller = nav.Handler as UIKit.UINavigationController
            ?? (nav.Handler as IPlatformViewHandler)?.ViewController as UIKit.UINavigationController
            ?? (nav.CurrentPage?.Handler as IPlatformViewHandler)?.ViewController?.NavigationController;
        if (controller?.InteractivePopGestureRecognizer is { } edge)
        {
            edge.Enabled = false;
        }

        // iOS 26 also goes back on a swipe that starts anywhere.
        if (OperatingSystem.IsIOSVersionAtLeast(26) && controller?.InteractiveContentPopGestureRecognizer is { } content)
        {
            content.Enabled = false;
        }
    }
#endif
}
