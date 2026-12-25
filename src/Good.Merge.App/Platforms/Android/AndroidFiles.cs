using Android.App;
using Android.Content;
using Android.Provider;

namespace Good.Merge.App.Services;

public sealed class AndroidFiles : IPlatformFiles
{
    public const int CreateDocumentRequest = 4711;
    private static TaskCompletionSource<Android.Net.Uri?>? _pendingCreate;

    public static IPlatformFiles Instance { get; } = new AndroidFiles();

    public async Task<FileOpResult> ExportAsync(string sourcePath, string suggestedName, string mimeType)
    {
        var activity = Platform.CurrentActivity;
        if (activity is null)
        {
            return FileOpResult.Failed;
        }

        var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("application/octet-stream");
        intent.PutExtra(Intent.ExtraTitle, suggestedName);
        _pendingCreate?.TrySetResult(null);
        var tcs = new TaskCompletionSource<Android.Net.Uri?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingCreate = tcs;
        activity.StartActivityForResult(intent, CreateDocumentRequest);
        var uri = await tcs.Task;
        if (uri is null)
        {
            return FileOpResult.Cancelled;
        }

        try
        {
            await using var dest = activity.ContentResolver!.OpenOutputStream(uri, "wt") ?? throw new IOException("No output stream");
            await using var src = File.OpenRead(sourcePath);
            await src.CopyToAsync(dest);
            return FileOpResult.Done;
        }
        catch (Exception ex) when (ex is IOException or Java.Lang.Exception or UnauthorizedAccessException)
        {
            try
            {
                DocumentsContract.DeleteDocument(activity.ContentResolver!, uri);
            }
            catch (Java.Lang.Exception)
            {
            }

            return FileOpResult.Failed;
        }
    }

    internal static void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode == CreateDocumentRequest)
        {
            var tcs = _pendingCreate;
            _pendingCreate = null;
            tcs?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
        }
    }
}

public static partial class PlatformFilesFactory
{
    public static IPlatformFiles Create() => AndroidFiles.Instance;
}
