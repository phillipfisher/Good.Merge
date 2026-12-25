using Good.Merge.App.Services;

namespace Good.Merge.App.Infrastructure;

/// <summary>Stack navigation that ignores a second tap while a page is still moving.</summary>
public static class Nav
{
    private static bool _busy;

    public static INavigation? Navigation => (Application.Current?.Windows.FirstOrDefault()?.Page as NavigationPage)?.Navigation;

    public static AppPage? Top => Navigation?.NavigationStack.LastOrDefault() as AppPage;

    public static Task PushAsync(Page page) => RunAsync(nav => nav.PushAsync(page, !GameHost.Current.ReduceMotion));

    public static Task PopAsync() => RunAsync(nav => nav.NavigationStack.Count > 1 ? nav.PopAsync(!GameHost.Current.ReduceMotion) : Task.CompletedTask);

    public static Task HomeAsync() => RunAsync(nav => nav.PopToRootAsync(!GameHost.Current.ReduceMotion));

    private static async Task RunAsync(Func<INavigation, Task> move)
    {
        if (_busy || Navigation is not { } nav)
        {
            return;
        }

        _busy = true;
        try
        {
            await move(nav);
        }
        finally
        {
            _busy = false;
        }
    }
}
