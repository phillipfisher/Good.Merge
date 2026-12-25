using Good.Merge.Client;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Good.Merge.App.Services;

public static class PlatformFeedback
{
    public static IAudioOutput CreateAudio() => new WindowsAudio();

    public static IHapticOutput CreateHaptics() => new NoHaptics();
}

/// <summary>Desktops have nothing that vibrates.</summary>
internal sealed class NoHaptics : IHapticOutput
{
    public void Play(SoundKind kind)
    {
    }
}

internal sealed class WindowsAudio : IAudioOutput
{
    private readonly Dictionary<SoundKind, MediaPlayer> _players = [];
    private MediaPlayer? _music;

    public void Prepare(IReadOnlyDictionary<SoundKind, string> effects, string music)
    {
        foreach (var (kind, path) in effects)
        {
            _players[kind] = Create(path, MediaPlayerAudioCategory.GameEffects);
        }

        _music = Create(music, MediaPlayerAudioCategory.GameMedia);
        _music.IsLoopingEnabled = true;
    }

    public void Play(SoundKind kind, double volume)
    {
        if (_players.TryGetValue(kind, out var player))
        {
            player.Volume = volume;
            player.PlaybackSession.Position = TimeSpan.Zero;
            player.Play();
        }
    }

    public void SetMusic(bool playing, double volume)
    {
        if (_music is not { } music)
        {
            return;
        }

        music.Volume = volume * volume;
        if (playing)
        {
            music.Play();
        }
        else
        {
            music.Pause();
        }
    }

    private static MediaPlayer Create(string path, MediaPlayerAudioCategory category)
    {
        var player = new MediaPlayer { AudioCategory = category, AutoPlay = false, Source = MediaSource.CreateFromUri(new Uri(path)) };

        // Without this the game would answer the keyboard's media keys.
        player.CommandManager.IsEnabled = false;
        return player;
    }
}
