using Foundation;
using UIKit;

namespace Good.Merge.App.Services;

public sealed class IosFiles : IPlatformFiles
{
    public static IPlatformFiles Instance { get; } = new IosFiles();

    public async Task<FileOpResult> ExportAsync(string sourcePath, string suggestedName, string mimeType)
    {
        var named = Path.Combine(FileHelpers.ShareDir, FileHelpers.SafeName(suggestedName));
        if (!string.Equals(named, sourcePath, StringComparison.Ordinal))
        {
            File.Copy(sourcePath, named, overwrite: true);
        }

        var tcs = new TaskCompletionSource<FileOpResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            var picker = new UIDocumentPickerViewController([NSUrl.FromFilename(named)], asCopy: true);
            picker.DidPickDocumentAtUrls += (_, _) => tcs.TrySetResult(FileOpResult.Done);
            picker.WasCancelled += (_, _) => tcs.TrySetResult(FileOpResult.Cancelled);
            var vc = Platform.GetCurrentUIViewController();
            if (vc is null)
            {
                tcs.TrySetResult(FileOpResult.Failed);
                return;
            }

            vc.PresentViewController(picker, true, null);
        });
        return await tcs.Task;
    }
}

public static partial class PlatformFilesFactory
{
    public static IPlatformFiles Create() => IosFiles.Instance;
}
