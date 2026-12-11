using System.Numerics;
using System.Runtime.InteropServices;

namespace TalkDrop.Engines.Npu;

/// <summary>
/// Whisper log-mel features, identical to Hugging Face WhisperFeatureExtractor (80 mels, 30 s window):
/// zero-pad to 480000 samples, STFT (n_fft 400, hop 160, periodic Hann, reflect padding),
/// power spectrum, slaney mel filters (openai/whisper mel_filters.npz), log10, clamp to max-8, (x+4)/4.
/// Performance: frames that only cover zero padding are skipped, frames run in parallel,
/// DFT rows use SIMD dot products and the sparse mel filters only touch their non-zero bins.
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

    private static readonly Lazy<Tables> Shared80 = new(() => Tables.Build(80));
    private static readonly Lazy<Tables> Shared128 = new(() => Tables.Build(128));

    /// <summary>Returns features in [mel, frame] row-major order, shape (nMels, 3000). nMels: 80 or 128 (large-v3).</summary>
    public static float[] Compute(ReadOnlySpan<float> audio, int nMels = NMels)
    {
        var tables = nMels == 128 ? Shared128.Value : Shared80.Value;
        var bands = tables.Mels;
        var len = Math.Min(audio.Length, NSamples);

        var xp = new float[NSamples + 2 * Pad];
        audio[..len].CopyTo(xp.AsSpan(Pad));
        for (var i = 0; i < Pad; i++)
        {
            xp[Pad - 1 - i] = xp[Pad + i + 1];
            xp[Pad + NSamples + i] = xp[Pad + NSamples - 2 - i];
        }

        // Frames that only see zero padding have zero power and are skipped.
        var lastFrame = len >= NSamples - 2 * NFft
            ? NFrames - 1
            : Math.Min(NFrames - 1, (len + Pad) / Hop + 1);

        var mel = new float[bands * NFrames];

        Parallel.For(
            0,
            lastFrame + 1,
            () => (Segment: new float[NFft], Power: new float[NFreq]),
            (t, _, buffers) =>
            {
                ComputeFrame(t, xp, tables, buffers.Segment, buffers.Power, mel);
                return buffers;
            },
            _ => { });

        var result = new float[bands * NFrames];
        var max = float.MinValue;
        for (var i = 0; i < mel.Length; i++)
        {
            var v = MathF.Log10(MathF.Max(mel[i], 1e-10f));
            result[i] = v;
            if (v > max)
            {
                max = v;
            }
        }

        var floor = max - 8f;
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = (MathF.Max(result[i], floor) + 4f) / 4f;
        }

        return result;
    }

    private static void ComputeFrame(int t, float[] xp, Tables tables, float[] segment, float[] power, float[] mel)
    {
        var start = t * Hop;
        for (var n = 0; n < NFft; n++)
        {
            segment[n] = xp[start + n] * tables.Window[n];
        }

        var seg = segment.AsSpan();
        for (var k = 0; k < NFreq; k++)
        {
            var re = Dot(tables.Cos.AsSpan(k * NFft, NFft), seg);
            var im = Dot(tables.Sin.AsSpan(k * NFft, NFft), seg);
            power[k] = re * re + im * im;
        }

        for (var m = 0; m < tables.Mels; m++)
        {
            var row = m * NFreq;
            var sum = 0f;
            for (var k = tables.FilterStart[m]; k < tables.FilterEnd[m]; k++)
            {
                sum += tables.Filters[row + k] * power[k];
            }

            mel[m * NFrames + t] = sum;
        }
    }

    private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var width = Vector<float>.Count;
        var acc = Vector<float>.Zero;
        var i = 0;
        var va = MemoryMarshal.Cast<float, Vector<float>>(a);
        var vb = MemoryMarshal.Cast<float, Vector<float>>(b);
        for (var v = 0; v < va.Length; v++)
        {
            acc += va[v] * vb[v];
        }

        i = va.Length * width;
        var sum = Vector.Dot(acc, Vector<float>.One);
        for (; i < a.Length; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }

    private sealed class Tables
    {
        public required int Mels { get; init; }
        public required float[] Cos { get; init; }
        public required float[] Sin { get; init; }
        public required float[] Window { get; init; }
        public required float[] Filters { get; init; }
        public required int[] FilterStart { get; init; }
        public required int[] FilterEnd { get; init; }

        public static Tables Build(int mels)
        {
            var cos = new float[NFreq * NFft];
            var sin = new float[NFreq * NFft];
            for (var k = 0; k < NFreq; k++)
            {
                for (var n = 0; n < NFft; n++)
                {
                    // (k*n) mod NFft keeps the angle small, so float tables stay exact enough.
                    var angle = 2.0 * Math.PI * ((long)k * n % NFft) / NFft;
                    cos[k * NFft + n] = (float)Math.Cos(angle);
                    sin[k * NFft + n] = (float)Math.Sin(angle);
                }
            }

            var window = new float[NFft];
            for (var n = 0; n < NFft; n++)
            {
                window[n] = (float)(0.5 - 0.5 * Math.Cos(2.0 * Math.PI * n / NFft));
            }

            var filters = LoadFilters(mels);
            var startIdx = new int[mels];
            var endIdx = new int[mels];
            for (var m = 0; m < mels; m++)
            {
                var s = 0;
                var e = 0;
                for (var k = 0; k < NFreq; k++)
                {
                    if (filters[m * NFreq + k] != 0f)
                    {
                        if (e == 0)
                        {
                            s = k;
                        }

                        e = k + 1;
                    }
                }

                startIdx[m] = s;
                endIdx[m] = e;
            }

            return new Tables
            {
                Mels = mels,
                Cos = cos,
                Sin = sin,
                Window = window,
                Filters = filters,
                FilterStart = startIdx,
                FilterEnd = endIdx,
            };
        }

        private static float[] LoadFilters(int mels)
        {
            using var stream = typeof(LogMelSpectrogram).Assembly.GetManifestResourceStream($"TalkDrop.Engines.mel_filters_{mels}.bin")
                               ?? throw new InvalidOperationException("Embedded mel filters missing.");
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            var bytes = ms.ToArray();
            if (bytes.Length != mels * NFreq * sizeof(float))
            {
                throw new InvalidOperationException("Mel filter resource has unexpected size.");
            }

            return MemoryMarshal.Cast<byte, float>(bytes).ToArray();
        }
    }
}
