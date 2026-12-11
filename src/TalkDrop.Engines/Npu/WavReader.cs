using System.Buffers.Binary;

namespace TalkDrop.Engines.Npu;

internal static class WavReader
{
    /// <summary>Reads the data chunk of a 16-bit PCM mono WAV into floats in [-1, 1].</summary>
    public static float[] ReadPcm16MonoAsFloat(ReadOnlySpan<byte> wav)
    {
        if (wav.Length < 12 || !wav[..4].SequenceEqual("RIFF"u8) || !wav.Slice(8, 4).SequenceEqual("WAVE"u8))
        {
            throw new InvalidDataException("Kein gültiges WAV.");
        }

        var pos = 12;
        while (pos + 8 <= wav.Length)
        {
            var id = wav.Slice(pos, 4);
            var size = BinaryPrimitives.ReadInt32LittleEndian(wav.Slice(pos + 4, 4));
            pos += 8;
            if (id.SequenceEqual("data"u8))
            {
                var length = Math.Min(size, wav.Length - pos) / 2;
                var result = new float[length];
                for (var i = 0; i < length; i++)
                {
                    result[i] = BinaryPrimitives.ReadInt16LittleEndian(wav.Slice(pos + i * 2, 2)) / 32768f;
                }

                return result;
            }

            pos += size + (size & 1);
        }

        throw new InvalidDataException("WAV ohne data-Chunk.");
    }
}
