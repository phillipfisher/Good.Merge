using System.Buffers.Binary;

namespace Good.Merge.Client;

public enum SoundKind
{
    Pick,
    Move,
    Generate,
    Merge,
    Discover,
    Invalid,
    Recycle,
    Deliver,
    Place,
    Complete,
}

/// <summary>
/// Original sounds and music, computed instead of recorded, so the app ships no third-party audio. 16-bit mono WAV.
/// </summary>
public static class SoundSynth
{
    public const int EffectRate = 44100;
    public const int MusicRate = 22050;
    private const double Beat = 60.0 / 66;
    private const int Beats = 64;

    public static byte[] Effect(SoundKind kind) => kind switch
    {
        SoundKind.Pick => Clip(0.05, t => Pluck(t, 880, 70) * 0.16),
        SoundKind.Move => Clip(0.09, t => Pluck(t, 440, 42) * 0.2),
        SoundKind.Generate => Clip(0.22, t => (Pluck(t, 587.33, 20) * 0.2) + (Pluck(t - 0.05, 880, 22) * 0.16)),
        SoundKind.Merge => Clip(0.42, t => (Pluck(t, 523.25, 12) * 0.2) + (Pluck(t - 0.06, 659.25, 11) * 0.18) + (Pluck(t - 0.12, 783.99, 10) * 0.18)),
        SoundKind.Discover => Clip(0.8, t => (Pluck(t, 783.99, 6) * 0.16) + (Pluck(t - 0.1, 987.77, 6) * 0.14) + (Pluck(t - 0.2, 1174.66, 5) * 0.14)),
        SoundKind.Invalid => Clip(0.2, t => (Pluck(t, 220, 24) * 0.22) + (Pluck(t - 0.08, 196, 24) * 0.2)),
        SoundKind.Recycle => Clip(0.3, t => (Pluck(t, 659.25, 16) * 0.16) + (Pluck(t - 0.07, 493.88, 14) * 0.16)),
        SoundKind.Deliver => Clip(0.35, t => (Pluck(t, 392, 14) * 0.2) + (Pluck(t - 0.08, 587.33, 12) * 0.2)),
        SoundKind.Place => Clip(0.2, t => (Pluck(t, 329.63, 26) * 0.24) + (Pluck(t - 0.03, 493.88, 28) * 0.12)),
        SoundKind.Complete => Clip(1.5, t => new[] { 392, 523.25, 659.25, 783.99, 1046.5 }.Select((f, i) => Pluck(t - (i * 0.12), f, 3.6) * 0.14).Sum()),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>A calm loop of about a minute: slow chords with a sparse pentatonic melody. Its end flows into its start.</summary>
    public static byte[] Music()
    {
        var length = (int)(Beats * Beat * MusicRate);
        var mix = new double[length];
        double[][] chords = [[130.81, 196.00, 329.63], [110.00, 164.81, 261.63], [87.31, 174.61, 261.63], [98.00, 146.83, 246.94]];
        for (var bar = 0; bar < Beats / 4; bar++)
        {
            foreach (var note in chords[bar / 2 % chords.Length])
            {
                Add(bar * 4, 5.2, t => Math.Sin(Math.Tau * note * t) * Math.Min(1, t / 1.2) * Math.Clamp((5.2 * Beat - t) / 1.4, 0, 1) * 0.045);
            }
        }

        // A fixed seed: the melody is the same everywhere and can be reviewed once.
        var random = new Random(20261224);
        double[] scale = [392.00, 440.00, 523.25, 587.33, 659.25, 783.99, 880.00];
        var step = 3;
        for (var beat = 0; beat < Beats; beat++)
        {
            if (beat % 8 >= 6 || random.NextDouble() > 0.62)
            {
                continue;
            }

            step = Math.Clamp(step + random.Next(-2, 3), 0, scale.Length - 1);
            var note = scale[step];
            var start = beat + (random.NextDouble() < 0.25 ? 0.5 : 0);
            Add(start, 4, t => Pluck(t, note, 2.2) * 0.075);
            Add(start + 0.75, 4, t => Pluck(t, note, 2.4) * 0.022);
        }

        return Wav(mix, MusicRate);

        void Add(double beat, double beats, Func<double, double> voice)
        {
            var from = (int)(beat * Beat * MusicRate);
            for (var i = 0; i < beats * Beat * MusicRate; i++)
            {
                mix[(from + i) % length] += voice(i / (double)MusicRate);
            }
        }
    }

    private static double Pluck(double t, double frequency, double decay) => t < 0 ? 0
        : (Math.Sin(Math.Tau * frequency * t) + (Math.Sin(Math.Tau * frequency * 2 * t) * 0.22 * Math.Exp(-decay * t)) + (Math.Sin(Math.Tau * frequency * 3 * t) * 0.08 * Math.Exp(-2 * decay * t)))
            * Math.Exp(-decay * t) * Math.Min(1, t / 0.005);

    private static byte[] Clip(double seconds, Func<double, double> voice)
    {
        var samples = new double[(int)(seconds * EffectRate)];
        var fade = samples.Length / 6;
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = voice(i / (double)EffectRate) * Math.Min(1, (samples.Length - 1 - i) / (double)fade);
        }

        return Wav(samples, EffectRate);
    }

    private static byte[] Wav(double[] samples, int rate)
    {
        var bytes = new byte[44 + (samples.Length * 2)];
        var s = bytes.AsSpan();
        "RIFF"u8.CopyTo(s);
        BinaryPrimitives.WriteInt32LittleEndian(s[4..], bytes.Length - 8);
        "WAVEfmt "u8.CopyTo(s[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(s[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(s[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(s[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(s[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(s[28..], rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(s[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(s[34..], 16);
        "data"u8.CopyTo(s[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(s[40..], samples.Length * 2);
        for (var i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(s[(44 + (i * 2))..], (short)Math.Round(Math.Clamp(samples[i], -1, 1) * short.MaxValue));
        }

        return bytes;
    }
}
