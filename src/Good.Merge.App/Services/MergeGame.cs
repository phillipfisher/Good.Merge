using Good.Family.Client;
using Good.Family.Core;
using Good.Frame;
using Good.Frame.Players;
using Good.Merge.Client;

namespace Good.Merge.App.Services;

/// <summary>Connects Good Merge to the shared players. Good Family owns the players; this game only keys its data by their ID.</summary>
public sealed class MergeGame : IGoodGame
{
    private readonly PlayerFolders _folders = new(Path.Combine(FileSystem.Current.AppDataDirectory, "players"));

    public Page CreateMainPage(ProfileSummary player) => App.CreateRoot();

    public Task<GameProfileInfo> GetInfoAsync(Guid profileId, CancellationToken cancellationToken) => Task.Run(
        () => _folders.Find(profileId) is { } folder && PlayerSession.Peek(folder) is { Total: > 0 } save
            ? new GameProfileInfo(string.Format(S.Culture, S.ProjectsProgress, save.Completed, save.Total))
            : new GameProfileInfo(),
        cancellationToken);

    public async Task LoadAsync(ProfileSummary profile, CancellationToken cancellationToken)
    {
        try
        {
            var host = await Task.Run(() => GameHost.Current, cancellationToken);
            await host.StartPlayerAsync(_folders.Open(profile.Id), profile.Name);
        }
        catch (Exception ex) when (LogFailure(ex))
        {
            throw;
        }
    }

    public Task SaveAsync(Guid profileId, CancellationToken cancellationToken) => GameHost.Current.FlushAsync();

    public async Task SaveAndCloseAsync(Guid profileId, SessionEndReason reason, CancellationToken cancellationToken)
    {
        await GameHost.Current.FlushAsync();
        GameHost.Current.StopPlayer();
    }

    public Task<bool> HasPreProfileDataAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<MigrationResult> MigrateAsync(MigrationRequest request, CancellationToken cancellationToken) => Task.FromResult(_folders.Migrate(request));

    /// <summary>Good.Frame tells the player; the reason goes to the device log, without any player detail.</summary>
    private static bool LogFailure(Exception ex)
    {
        Console.WriteLine("Good Merge could not load the player: " + ex);
        return false;
    }
}
