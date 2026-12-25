using Windows.Storage;
using Windows.Storage.Pickers;

namespace Good.Merge.App.Services;

/// <summary>Native Windows save dialogs (FileSavePicker).</summary>
public sealed class WindowsFiles : IPlatformFiles
{
    public static IPlatformFiles Instance { get; } = new WindowsFiles();

    public async Task<FileOpResult> ExportAsync(string sourcePath, string suggestedName, string mimeType)
    {
        try
        {
            var window = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as MauiWinUIWindow;
            if (window is null)
            {
                return FileOpResult.Failed;
            }

            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedName),
            };
            picker.FileTypeChoices.Add("Good Merge save", [Path.GetExtension(suggestedName)]);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, window.WindowHandle);

            var target = await picker.PickSaveFileAsync();
            if (target is null)
            {
                return FileOpResult.Cancelled;
            }

            // Writing through the StorageFile keeps this working for picker-granted locations in packaged builds.
            await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            await using var dest = (await target.OpenAsync(FileAccessMode.ReadWrite)).AsStreamForWrite();
            dest.SetLength(0);
            await source.CopyToAsync(dest);
            await dest.FlushAsync();
            return FileOpResult.Done;
        }
        catch (UnauthorizedAccessException)
        {
            return FileOpResult.PermissionDenied;
        }
        catch (Exception ex) when (ex is IOException or System.Runtime.InteropServices.COMException)
        {
            return FileOpResult.Failed;
        }
    }

}

public static partial class PlatformFilesFactory
{
    public static IPlatformFiles Create() => WindowsFiles.Instance;
}
