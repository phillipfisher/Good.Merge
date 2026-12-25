using AVFoundation;
using Foundation;
using Good.Merge.Client;
using UIKit;

namespace Good.Merge.App.Services;

public static class PlatformFeedback
{
    public static IAudioOutput CreateAudio() => new IosAudio();

    public static IHapticOutput CreateHaptics() => new IosHaptics();
}

/// <summary>Ambient session: mixes with other audio and follows the silent switch.</summary>
internal sealed class IosAudio : IAudioOutput
{
    private readonly Dictionary<SoundKind, AVAudioPlayer> _players = [];
    private AVAudioPlayer? _music;

    public void Prepare(IReadOnlyDictionary<SoundKind, string> effects, string music)
    {
        AVAudioSession.SharedInstance().SetCategory(AVAudioSessionCategory.Ambient, AVAudioSessionCategoryOptions.MixWithOthers, out _);
        foreach (var (kind, path) in effects)
        {
            if (AVAudioPlayer.FromUrl(NSUrl.FromFilename(path), out _) is { } player)
            {
                player.PrepareToPlay();
                _players[kind] = player;
            }
        }

        _music = AVAudioPlayer.FromUrl(NSUrl.FromFilename(music), out _);
        if (_music is not null)
        {
            _music.NumberOfLoops = -1;
        }
    }

    public void Play(SoundKind kind, double volume)
    {
        if (_players.TryGetValue(kind, out var player))
        {
            player.Volume = (float)volume;
            player.CurrentTime = 0;
            player.Play();
        }
    }

    public void SetMusic(bool playing, double volume)
    {
        if (_music is not { } music)
        {
            return;
        }

        music.Volume = (float)(volume * volume);
        if (!playing)
        {
            music.Pause();
        }
        else if (!music.Playing && !AVAudioSession.SharedInstance().SecondaryAudioShouldBeSilencedHint)
        {
            music.Play();
        }
    }
}

internal sealed class IosHaptics : IHapticOutput
{
    // The style-based constructor is the only option before iOS 17.5.
#pragma warning disable CA1422
    private readonly UIImpactFeedbackGenerator _light = new(UIImpactFeedbackStyle.Light);
    private readonly UIImpactFeedbackGenerator _soft = new(UIImpactFeedbackStyle.Soft);
#pragma warning restore CA1422
    private readonly UISelectionFeedbackGenerator _selection = new();
    private readonly UINotificationFeedbackGenerator _notify = new();

    public void Play(SoundKind kind) => MainThread.BeginInvokeOnMainThread(() =>
    {
        switch (kind)
        {
            case SoundKind.Pick or SoundKind.Move:
                _selection.SelectionChanged();
                break;
            case SoundKind.Generate:
                _light.ImpactOccurred(0.5f);
                break;
            case SoundKind.Merge or SoundKind.Place or SoundKind.Deliver or SoundKind.Recycle:
                _light.ImpactOccurred(0.9f);
                break;
            case SoundKind.Invalid:
                _soft.ImpactOccurred(0.7f);
                break;
            case SoundKind.Complete:
                _notify.NotificationOccurred(UINotificationFeedbackType.Success);
                break;
        }
    });
}
