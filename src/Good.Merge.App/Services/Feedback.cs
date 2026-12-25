using Good.Merge.Client;

namespace Good.Merge.App.Services;

public interface IAudioOutput
{
    /// <summary>Loads the WAV files; called once off the UI thread.</summary>
    void Prepare(IReadOnlyDictionary<SoundKind, string> effects, string music);

    /// <summary>Plays without taking audio focus from other apps.</summary>
    void Play(SoundKind kind, double volume);

    /// <summary>Loops the music, or pauses it. Never starts while the player listens to something else.</summary>
    void SetMusic(bool playing, double volume);
}

public interface IHapticOutput
{
    void Play(SoundKind kind);
}

/// <summary>Sound, music and vibration according to the current player's preferences. Best effort: it can never disturb play.</summary>
public sealed class Feedback(IAudioOutput audio, IHapticOutput haptics)
{
    private bool _ready;
    private bool _foreground = true;
    private PlayerSettings? _settings;

    public async Task PrepareAsync()
    {
        if (_ready)
        {
            return;
        }

        try
        {
            await Task.Run(() =>
            {
                var folder = Path.Combine(FileSystem.Current.CacheDirectory, "sounds-1");
                Directory.CreateDirectory(folder);
                audio.Prepare(Enum.GetValues<SoundKind>().ToDictionary(k => k, k => Write(folder, k.ToString(), () => SoundSynth.Effect(k))), Write(folder, "Music", SoundSynth.Music));
            });
            _ready = true;
            UpdateMusic();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    public void Use(PlayerSettings? settings)
    {
        _settings = settings;
        UpdateMusic();
    }

    public void SetForeground(bool foreground)
    {
        _foreground = foreground;
        UpdateMusic();
    }

    public void Play(SoundKind kind)
    {
        if (_settings is not { } settings)
        {
            return;
        }

        if (_ready && settings.Sound)
        {
            Safely(() => audio.Play(kind, settings.SoundVolume));
        }

        if (settings.Haptics)
        {
            Safely(() => haptics.Play(kind));
        }
    }

    private void UpdateMusic()
    {
        if (_ready)
        {
            Safely(() => audio.SetMusic(_foreground && _settings is { Music: true, MusicVolume: > 0 }, _settings?.MusicVolume ?? 0));
        }
    }

    private static string Write(string folder, string name, Func<byte[]> create)
    {
        var path = Path.Combine(folder, name + ".wav");
        if (!File.Exists(path))
        {
            File.WriteAllBytes(path + ".tmp", create());
            File.Move(path + ".tmp", path);
        }

        return path;
    }

    private static void Safely(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }
}
