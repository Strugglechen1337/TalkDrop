using System.Runtime.InteropServices;
using TalkDrop.Core.Audio;

namespace TalkDrop.Tests;

public class SpeechSplitterTests
{
    private const int Rate = 16000;

    /// <summary>Loud everywhere except in the given pauses (seconds).</summary>
    private static short[] Speech(double seconds, params (double From, double To)[] pauses)
    {
        var audio = new short[(int)(seconds * Rate)];
        for (var i = 0; i < audio.Length; i++)
        {
            var t = i / (double)Rate;
            audio[i] = pauses.Any(p => t >= p.From && t < p.To) ? (short)0 : (short)(i % 2 == 0 ? 4000 : -4000);
        }

        return audio;
    }

    [Fact]
    public void ShortAudio_StaysInOnePiece() =>
        Assert.Equal([(0, 5 * Rate)], SpeechSplitter.Split<short>(Speech(5), 30 * Rate));

    [Fact]
    public void Empty_GivesNothing() => Assert.Empty(SpeechSplitter.Split<short>([], 30 * Rate));

    [Fact]
    public void CutsInThePause_AndLosesNothing()
    {
        var audio = Speech(70, (24, 24.5), (50, 50.5));
        var pieces = SpeechSplitter.Split<short>(audio, 30 * Rate);

        Assert.Equal(3, pieces.Count);
        Assert.InRange(pieces[1].Start / (double)Rate, 24, 24.5);
        Assert.InRange(pieces[2].Start / (double)Rate, 50, 50.5);
        Assert.All(pieces, p => Assert.InRange(p.Length, 1, 30 * Rate));
        Assert.Equal(audio.Length, pieces.Sum(p => p.Length));
        for (var i = 1; i < pieces.Count; i++)
        {
            Assert.Equal(pieces[i - 1].Start + pieces[i - 1].Length, pieces[i].Start);
        }
    }

    [Fact]
    public void WithoutAnyPause_StillEnds()
    {
        var pieces = SpeechSplitter.Split<short>(Speech(100), 30 * Rate);
        Assert.Equal(100 * Rate, pieces.Sum(p => p.Length));
        Assert.All(pieces, p => Assert.InRange(p.Length, 1, 30 * Rate));
    }

    [Fact]
    public void PieceWithTooManyWords_IsHalvedAndTriedAgain()
    {
        var lengths = new List<int>();
        var text = SpeechSplitter.TranscribeAll(new float[28 * Rate], 30 * Rate, piece =>
        {
            lengths.Add(piece.Length);
            return ($"t{lengths.Count}", piece.Length <= 20 * Rate);
        });

        Assert.Equal("t2 t3", text); // the cut-off first attempt is not used
        Assert.Equal(28 * Rate, lengths[1] + lengths[2]);
    }

    [Fact]
    public void EngineThatNeverFinishes_IsNotAskedForever()
    {
        var calls = 0;
        SpeechSplitter.TranscribeAll(new float[30 * Rate], 30 * Rate, _ => ($"{++calls}", false));
        Assert.Equal(7, calls); // 1 + 2 + 4
    }
}

public class RecorderTests
{
    // Windows hands the buffers back in the order they were queued; after a wrap-around that is 6, 7, 0.
    [Fact]
    public void Buffers_AreReadInRecordingOrder()
    {
        using var recorder = new FakeBuffers(first: 6, done: [6, 7, 0]);
        Assert.Equal(new short[] { 6, 7, 0 }, recorder.Drain());
    }

    /// <summary>Puts finished buffers into the recorder without opening a microphone.</summary>
    private sealed class FakeBuffers : IDisposable
    {
        private const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        private readonly WaveInRecorder _recorder = new();
        private readonly List<IntPtr> _memory = [];
        private readonly IntPtr[] _headers;

        public FakeBuffers(int first, int[] done)
        {
            var type = typeof(WaveInRecorder);
            var header = type.GetNestedType("WaveHdr", System.Reflection.BindingFlags.NonPublic)!;
            _headers = (IntPtr[])type.GetField("_headers", Private)!.GetValue(_recorder)!;
            for (var i = 0; i < _headers.Length; i++)
            {
                var data = Allocate(2);
                Marshal.WriteInt16(data, (short)i);
                var value = Activator.CreateInstance(header)!;
                header.GetField("lpData")!.SetValue(value, data);
                header.GetField("dwBufferLength")!.SetValue(value, 2u);
                if (done.Contains(i))
                {
                    header.GetField("dwBytesRecorded")!.SetValue(value, 2u);
                    header.GetField("dwFlags")!.SetValue(value, 1u);
                }

                _headers[i] = Allocate(Marshal.SizeOf(header));
                Marshal.StructureToPtr(value, _headers[i], false);
            }

            type.GetField("_next", Private)!.SetValue(_recorder, first);
        }

        public short[] Drain()
        {
            typeof(WaveInRecorder).GetMethod("Drain", Private)!.Invoke(_recorder, [false]);
            return SpeechDetector.ToShorts(_recorder.PeekPcm());
        }

        private IntPtr Allocate(int size)
        {
            var memory = Marshal.AllocHGlobal(size);
            _memory.Add(memory);
            return memory;
        }

        public void Dispose()
        {
            Array.Clear(_headers);
            _recorder.Dispose();
            _memory.ForEach(Marshal.FreeHGlobal);
        }
    }
}

public class AudioFileReaderTests
{
    [Fact]
    public void Wav_IsReadCompletely()
    {
        var pcm = Enumerable.Range(0, 16000).Select(i => (short)(8000 * Math.Sin(i * 0.17))).ToArray();
        var path = Path.GetTempFileName();
        var wav = Path.ChangeExtension(path, ".wav");
        try
        {
            File.WriteAllBytes(wav, WavWriter.FromPcm16(SpeechDetector.ToBytes(pcm), 16000, 1));
            Assert.Equal(pcm, AudioFileReader.Read(wav, CancellationToken.None));
        }
        finally
        {
            File.Delete(path);
            File.Delete(wav);
        }
    }

    [Fact]
    public void BrokenFile_GivesAnError()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "not audio");
            Assert.ThrowsAny<Exception>(() => AudioFileReader.Read(path, CancellationToken.None));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
