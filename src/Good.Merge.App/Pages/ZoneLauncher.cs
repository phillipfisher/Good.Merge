using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Client;
using Good.Merge.Content;

namespace Good.Merge.App.Pages;

/// <summary>Opens a zone from any page and explains what to do when that is not possible.</summary>
public static class ZoneLauncher
{
    public static async Task PlayAsync(AppPage page, string zoneId)
    {
        try
        {
            var session = await GameHost.Current.OpenZoneAsync(zoneId);
            await Nav.PushAsync(new PlayPage(session));
        }
        catch (Exception ex) when (ex is DamagedSaveException or PackageException or IOException or UnauthorizedAccessException or KeyNotFoundException)
        {
            await ExplainAsync(page, zoneId, ex);
        }
    }

    public static async Task ExplainAsync(AppPage page, string zoneId, Exception error)
    {
        ArgumentNullException.ThrowIfNull(page);
        var host = GameHost.Current;
        switch (error)
        {
            case DamagedSaveException:
                // Nothing is erased: the unreadable files are renamed and stay on the device.
                if (await page.AskAsync(S.DamagedSaveTitle, S.DamagedSaveText, S.Cancel, S.StartAgain))
                {
                    host.Player.SetAsideDamaged(zoneId);
                    await PlayAsync(page, zoneId);
                }

                break;
            case PackageException { Error: PackageError.Incompatible or PackageError.NeedsNewerApp }:
                await page.TellAsync(S.ZoneOlderTitle, S.ZoneOlderText);
                break;
            case KeyNotFoundException:
                if (await page.AskAsync(S.ZoneMissingTitle, S.ZoneMissingText, S.Close, S.ExploreZones))
                {
                    await Nav.PushAsync(new ZonesPage());
                }

                break;
            default:
                await page.TellAsync(S.ZoneOpenFailedTitle, S.ZoneOpenFailedText);
                break;
        }
    }
}
