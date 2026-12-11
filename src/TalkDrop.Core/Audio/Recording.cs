namespace TalkDrop.Core.Audio;

/// <param name="Wav">Complete WAV file, 16 kHz, mono, 16-bit PCM.</param>
public sealed record Recording(byte[] Wav, TimeSpan Duration);

public static class WavWriter
{
    public static byte[] FromPcm16(byte[] pcm, int sampleRate, short channels)
    {
        const short bitsPerSample = 16;
        var blockAlign = (short)(channels * bitsPerSample / 8);
        var byteRate = sampleRate * blockAlign;

        using var ms = new MemoryStream(44 + pcm.Length);
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + pcm.Length);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1); // PCM
        w.Write(channels);
        w.Write(sampleRate);
        w.Write(byteRate);
        w.Write(blockAlign);
        w.Write(bitsPerSample);
        w.Write("data"u8);
        w.Write(pcm.Length);
        w.Write(pcm);
        w.Flush();
        return ms.ToArray();
    }
}
