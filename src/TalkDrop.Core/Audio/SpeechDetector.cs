namespace TalkDrop.Core.Audio;

/// <summary>
/// Lightweight energy-based voice activity detection on 16 kHz mono PCM16.
/// Used to skip silent recordings (prevents Whisper "phantom" text and saves cloud calls)
/// and to trim leading/trailing silence.
/// </summary>
public static class SpeechDetector
{
    public const int FrameSamples = 480; // 30 ms
    private const int MarginFrames = 10; // 300 ms kept around speech

    public static float Rms(ReadOnlySpan<short> frame)
    {
        if (frame.IsEmpty)
        {
            return 0f;
        }

        double sum = 0;
        foreach (var s in frame)
        {
            var v = s / 32768.0;
            sum += v * v;
        }

        return (float)Math.Sqrt(sum / frame.Length);
    }

    /// <summary>
    /// Returns the speech part of the recording (with 300 ms margin), or an empty array if no speech was found.
    /// </summary>
    public static short[] TrimSilence(short[] pcm, float minThreshold, out float peakRms)
    {
        var frames = pcm.Length / FrameSamples;
        peakRms = 0f;
        if (frames == 0)
        {
            return [];
        }

        var rms = new float[frames];
        for (var f = 0; f < frames; f++)
        {
            rms[f] = Rms(pcm.AsSpan(f * FrameSamples, FrameSamples));
            peakRms = Math.Max(peakRms, rms[f]);
        }

        var sorted = (float[])rms.Clone();
        Array.Sort(sorted);
        var noiseFloor = sorted[(int)(sorted.Length * 0.2)];
        var threshold = Math.Max(noiseFloor * 3.0f, minThreshold);

        int first = -1, last = -1, speechFrames = 0;
        for (var f = 0; f < frames; f++)
        {
            if (rms[f] >= threshold)
            {
                speechFrames++;
                if (first < 0)
                {
                    first = f;
                }

                last = f;
            }
        }

        // At least ~90 ms of speech energy, otherwise treat as silence/click.
        if (first < 0 || speechFrames < 3)
        {
            return [];
        }

        var start = Math.Max(0, first - MarginFrames) * FrameSamples;
        var end = Math.Min(pcm.Length, (last + 1 + MarginFrames) * FrameSamples);
        return pcm[start..end];
    }

    public static short[] ToShorts(ReadOnlySpan<byte> pcmBytes)
    {
        var result = new short[pcmBytes.Length / 2];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = (short)(pcmBytes[2 * i] | (pcmBytes[2 * i + 1] << 8));
        }

        return result;
    }

    public static byte[] ToBytes(ReadOnlySpan<short> pcm)
    {
        var result = new byte[pcm.Length * 2];
        for (var i = 0; i < pcm.Length; i++)
        {
            result[2 * i] = (byte)pcm[i];
            result[2 * i + 1] = (byte)(pcm[i] >> 8);
        }

        return result;
    }
}
