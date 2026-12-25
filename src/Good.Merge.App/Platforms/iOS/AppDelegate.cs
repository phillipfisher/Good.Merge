using Foundation;
using Good.Merge.App.Services;
using UIKit;

namespace Good.Merge.App;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    /// <summary>Copies a document opened with Good Merge (security-scoped when "open in place") into app temp storage.</summary>
    internal static void Receive(NSUrl url)
    {
        var name = url.LastPathComponent ?? "file";
        var scoped = url.StartAccessingSecurityScopedResource();
        _ = Task.Run(async () =>
        {
            try
            {
                await using var s = File.OpenRead(url.Path!);
                var path = await FileHelpers.CopyBoundedAsync(s, name);
                if (path is not null)
                {
                    IncomingSaves.Add(name, path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                if (scoped)
                {
                    url.StopAccessingSecurityScopedResource();
                }
            }
        });
    }
}
