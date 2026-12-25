using Good.Merge.App.Services;
using Microsoft.UI.Xaml;

namespace Good.Merge.App.WinUI;

public partial class App : MauiWinUIApplication
{
    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => WindowsActivation.LogCrash(e.Exception);
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        base.OnLaunched(args);
        WindowsActivation.HandleLaunch();
    }
}
