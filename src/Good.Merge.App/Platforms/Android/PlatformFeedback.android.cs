using Android.Content;
using Android.Media;
using Android.OS;
using Good.Merge.Client;

namespace Good.Merge.App.Services;

public static class PlatformFeedback
{
    public static IAudioOutput CreateAudio() => new AndroidAudio();

    public static IHapticOutput CreateHaptics() => new AndroidHaptics();
}

/// <summary>Game usage without audio focus, so podcasts and music from other apps keep playing.</summary>
internal sealed class AndroidAudio : IAudioOutput
{
    private readonly Dictionary<SoundKind, int> _ids = [];
    private SoundPool? _pool;
    private MediaPlayer? _music;

    private static AudioManager? Manager => (AudioManager?)Platform.AppContext.GetSystemService(Context.AudioService);

    public void Prepare(IReadOnlyDictionary<SoundKind, string> effects, string music)
    {
        _pool = new SoundPool.Builder()!.SetMaxStreams(4)!.SetAudioAttributes(Attributes(AudioContentType.Sonification))!.Build()!;
        foreach (var (kind, path) in effects)
        {
            _ids[kind] = _pool.Load(path, 1);
        }

        var player = new MediaPlayer();
        player.SetAudioAttributes(Attributes(AudioContentType.Music));
        player.SetDataSource(music);
        player.Looping = true;
        player.Prepare();
        _music = player;
    }

    public void Play(SoundKind kind, double volume)
    {
        if (_pool is not null && _ids.TryGetValue(kind, out var id) && Manager?.RingerMode is null or RingerMode.Normal)
        {
            _pool.Play(id, (float)volume, (float)volume, 1, 0, 1f);
        }
    }

    public void SetMusic(bool playing, double volume)
    {
        if (_music is not { } music)
        {
            return;
        }

        // Perceived loudness is closer to the square of the slider.
        var level = (float)(volume * volume);
        music.SetVolume(level, level);
        if (!playing)
        {
            if (music.IsPlaying)
            {
                music.Pause();
            }
        }
        else if (!music.IsPlaying && Manager is not { IsMusicActive: true } && Manager?.RingerMode is null or RingerMode.Normal)
        {
            music.Start();
        }
    }

    private static AudioAttributes Attributes(AudioContentType type) => new AudioAttributes.Builder()!.SetUsage(AudioUsageKind.Game)!.SetContentType(type)!.Build()!;
}

internal sealed class AndroidHaptics : IHapticOutput
{
    private readonly Vibrator? _vibrator;

    public AndroidHaptics()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            _vibrator = ((VibratorManager?)Platform.AppContext.GetSystemService(Context.VibratorManagerService))?.DefaultVibrator;
        }
        else
        {
#pragma warning disable CA1422
            _vibrator = (Vibrator?)Platform.AppContext.GetSystemService(Context.VibratorService);
#pragma warning restore CA1422
        }
    }

    public void Play(SoundKind kind)
    {
        if (_vibrator is not { HasVibrator: true } vibrator)
        {
            return;
        }

        var effect = kind switch
        {
            SoundKind.Pick or SoundKind.Move or SoundKind.Generate => Light(),
            SoundKind.Merge or SoundKind.Place or SoundKind.Deliver or SoundKind.Recycle => OperatingSystem.IsAndroidVersionAtLeast(29) ? VibrationEffect.CreatePredefined(VibrationEffect.EffectClick) : VibrationEffect.CreateOneShot(18, 90),
            SoundKind.Invalid => VibrationEffect.CreateWaveform([0, 24, 60, 24], [0, 60, 0, 60], -1),
            SoundKind.Complete => VibrationEffect.CreateWaveform([0, 30, 60, 30, 60, 60], [0, 80, 0, 120, 0, 180], -1),
            _ => null,
        };
        if (effect is null)
        {
            return;
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            vibrator.Vibrate(effect, VibrationAttributes.CreateForUsage((int)VibrationAttributesUsageType.Touch));
        }
        else
        {
            vibrator.Vibrate(effect);
        }
    }

    private static VibrationEffect? Light() => OperatingSystem.IsAndroidVersionAtLeast(29) ? VibrationEffect.CreatePredefined(VibrationEffect.EffectTick) : VibrationEffect.CreateOneShot(10, 50);
}
