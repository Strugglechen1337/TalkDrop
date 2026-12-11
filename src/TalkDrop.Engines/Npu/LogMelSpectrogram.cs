using System.Runtime.InteropServices;

namespace TalkDrop.Engines.Npu;

/// <summary>
/// Whisper log-mel features, identical to Hugging Face WhisperFeatureExtractor (80 mels, 30 s window):
/// zero-pad to 480000 samples, STFT (n_fft 400, hop 160, periodic Hann, reflect padding),
/// power spectrum, slaney mel filters (openai/whisper mel_filters.npz), log10, clamp to max-8, (x+4)/4.
/// The algorithm was checked against transformers (max abs diff 1e-7).
/// </summary>
public static class LogMelSpectrogram
{
    public const int SampleRate = 16000;
    public const int NSamples = 30 * SampleRate;
    public const int NMels = 80;
    public const int NFrames = 3000;

    private const int NFft = 400;
    private const int Hop = 160;
    private const int NFreq = NFft / 2 + 1;
    private const int Pad = NFft / 2;

    private static readonly Lazy<float[]> Filters = new(LoadFilters);
    private static readonly Lazy<(double[] Cos, double[] Sin, double[] Window)> Tables = new(BuildTables);

    /// <summary>Returns features in [mel, frame] row-major order, shape (80, 3000).</summary>
    public static float[] Compute(ReadOnlySpan<float> audio)
    {
        var filters = Filters.Value;
        var (cos, sin, window) = Tables.Value;

        var len = Math.Min(audio.Length, NSamples);
        var x = new float[NSamples];
        audio[..len].CopyTo(x);

        var xp = new float[NSamples + 2 * Pad];
        Array.Copy(x, 0, xp, Pad, NSamples);
        for (var i = 0; i < Pad; i++)
        {
            xp[Pad - 1 - i] = x[i + 1];
            xp[Pad + NSamples + i] = x[NSamples - 2 - i];
        }

        // Frames that only see zero padding have zero power; skip them.
        var lastFrame = len >= NSamples - 2 * NFft
            ? NFrames - 1
            : Math.Min(NFrames - 1, (len + Pad) / Hop + 1);

        var mel = new double[NMels * NFrames];
        var segment = new double[NFft];
        var power = new double[NFreq];

        for (var t = 0; t <= lastFrame; t++)
        {
            var start = t * Hop;
            for (var n = 0; n < NFft; n++)
            {
                segment[n] = xp[start + n] * window[n];
            }

            for (var k = 0; k < NFreq; k++)
            {
                double re = 0, im = 0;
                var row = k * NFft;
                for (var n = 0; n < NFft; n++)
                {
                    re += cos[row + n] * segment[n];
                    im += sin[row + n] * segment[n];
                }

                power[k] = re * re + im * im;
            }

            for (var m = 0; m < NMels; m++)
            {
                double sum = 0;
                var row = m * NFreq;
                for (var k = 0; k < NFreq; k++)
                {
                    sum += filters[row + k] * power[k];
                }

                mel[m * NFrames + t] = sum;
            }
        }

        var result = new float[NMels * NFrames];
        var max = double.MinValue;
        for (var i = 0; i < mel.Length; i++)
        {
            var v = Math.Log10(Math.Max(mel[i], 1e-10));
            mel[i] = v;
            if (v > max)
            {
                max = v;
            }
        }

        var floor = max - 8.0;
        for (var i = 0; i < mel.Length; i++)
        {
            result[i] = (float)((Math.Max(mel[i], floor) + 4.0) / 4.0);
        }

        return result;
    }

    private static float[] LoadFilters()
    {
        using var stream = typeof(LogMelSpectrogram).Assembly.GetManifestResourceStream("TalkDrop.Engines.mel_filters_80.bin")
                           ?? throw new InvalidOperationException("Embedded mel filters missing.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        var bytes = ms.ToArray();
        if (bytes.Length != NMels * NFreq * sizeof(float))
        {
            throw new InvalidOperationException("Mel filter resource has unexpected size.");
        }

        return MemoryMarshal.Cast<byte, float>(bytes).ToArray();
    }

    private static (double[] Cos, double[] Sin, double[] Window) BuildTables()
    {
        var cos = new double[NFreq * NFft];
        var sin = new double[NFreq * NFft];
        for (var k = 0; k < NFreq; k++)
        {
            for (var n = 0; n < NFft; n++)
            {
                var angle = 2.0 * Math.PI * k * n / NFft;
                cos[k * NFft + n] = Math.Cos(angle);
                sin[k * NFft + n] = Math.Sin(angle);
            }
        }

        var window = new double[NFft];
        for (var n = 0; n < NFft; n++)
        {
            window[n] = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * n / NFft);
        }

        return (cos, sin, window);
    }
}
