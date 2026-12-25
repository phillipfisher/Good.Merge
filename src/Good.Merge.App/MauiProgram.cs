using Good.Frame;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using SkiaSharp.Views.Maui.Controls.Hosting;
#if WINDOWS
using Microsoft.Maui.LifecycleEvents;
#endif

namespace Good.Merge.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
#if WINDOWS && DEBUG
        if (Environment.GetEnvironmentVariable("GOODFAMILY_TEST_STORE") is { Length: > 0 } store)
        {
            Good.Family.Client.FamilyClientServices.UseTestStore(store);
        }
#endif
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseSkiaSharp()
            .UseGoodFrame<MergeGame>("good-merge", Theme.Family);

#if WINDOWS
        builder.ConfigureLifecycleEvents(events => events.AddWindows(windows => windows.OnWindowCreated(WindowsWindowing.Configure)));
#endif

        // Entries sit inside a rounded border of their own.
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("GoodMergePlain", (handler, _) =>
        {
#if ANDROID
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
#elif IOS
            handler.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None;
#elif WINDOWS
            handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
#endif
        });
        return builder.Build();
    }
}
