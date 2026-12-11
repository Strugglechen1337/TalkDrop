using System.Runtime.InteropServices;

namespace TalkDrop.Core.Audio;

/// <summary>
/// Records the default microphone via the classic winmm waveIn API (16 kHz, mono, 16-bit).
/// No NuGet dependency, works natively on ARM64. Windows resamples to 16 kHz for us.
/// Audio stays in memory only.
/// </summary>
public sealed class WaveInRecorder : IDisposable
{
    public const int SampleRate = 16000;
    private const short Channels = 1;
    private const int BufferCount = 8;
    private const int BufferMilliseconds = 100;

    private readonly object _sync = new();
    private readonly IntPtr[] _headers = new IntPtr[BufferCount];
    private readonly IntPtr[] _buffers = new IntPtr[BufferCount];
    private readonly int _headerSize = Marshal.SizeOf<WaveHdr>();

    private IntPtr _handle;
    private Thread? _pollThread;
    private volatile bool _running;
    private MemoryStream _pcm = new();

    public bool IsRecording => _running;

    public void Start()
    {
        lock (_sync)
        {
            if (_running)
            {
                return;
            }

            var format = new WaveFormatEx
            {
                wFormatTag = 1,
                nChannels = Channels,
                nSamplesPerSec = SampleRate,
                nAvgBytesPerSec = SampleRate * Channels * 2,
                nBlockAlign = (short)(Channels * 2),
                wBitsPerSample = 16,
                cbSize = 0,
            };

            Check(waveInOpen(out _handle, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, CallbackNull), "waveInOpen");

            _pcm = new MemoryStream();
            var bufferBytes = SampleRate * Channels * 2 * BufferMilliseconds / 1000;
            for (var i = 0; i < BufferCount; i++)
            {
                _buffers[i] = Marshal.AllocHGlobal(bufferBytes);
                _headers[i] = Marshal.AllocHGlobal(_headerSize);
                var header = new WaveHdr { lpData = _buffers[i], dwBufferLength = (uint)bufferBytes };
                Marshal.StructureToPtr(header, _headers[i], false);
                Check(waveInPrepareHeader(_handle, _headers[i], (uint)_headerSize), "waveInPrepareHeader");
                Check(waveInAddBuffer(_handle, _headers[i], (uint)_headerSize), "waveInAddBuffer");
            }

            _running = true;
            Check(waveInStart(_handle), "waveInStart");

            _pollThread = new Thread(PollLoop) { IsBackground = true, Name = "TalkDrop.Recorder" };
            _pollThread.Start();
        }
    }

    public Recording Stop()
    {
        lock (_sync)
        {
            if (!_running)
            {
                return new Recording(WavWriter.FromPcm16([], SampleRate, Channels), TimeSpan.Zero);
            }

            _running = false;
            _pollThread?.Join(1000);
            _pollThread = null;

            waveInReset(_handle); // returns all queued buffers as done
            Drain(requeue: false);
            Release();

            var pcm = _pcm.ToArray();
            _pcm = new MemoryStream();
            var duration = TimeSpan.FromSeconds(pcm.Length / (double)(SampleRate * Channels * 2));
            return new Recording(WavWriter.FromPcm16(pcm, SampleRate, Channels), duration);
        }
    }

    private void PollLoop()
    {
        while (_running)
        {
            Drain(requeue: true);
            Thread.Sleep(20);
        }
    }

    private void Drain(bool requeue)
    {
        for (var i = 0; i < BufferCount; i++)
        {
            var ptr = _headers[i];
            if (ptr == IntPtr.Zero)
            {
                continue;
            }

            var header = Marshal.PtrToStructure<WaveHdr>(ptr);
            if ((header.dwFlags & WhdrDone) == 0)
            {
                continue;
            }

            if (header.dwBytesRecorded > 0)
            {
                var chunk = new byte[header.dwBytesRecorded];
                Marshal.Copy(header.lpData, chunk, 0, chunk.Length);
                _pcm.Write(chunk, 0, chunk.Length);
            }

            header.dwFlags &= ~WhdrDone;
            header.dwBytesRecorded = 0;
            Marshal.StructureToPtr(header, ptr, false);

            if (requeue && _running)
            {
                waveInAddBuffer(_handle, ptr, (uint)_headerSize);
            }
        }
    }

    private void Release()
    {
        for (var i = 0; i < BufferCount; i++)
        {
            if (_headers[i] != IntPtr.Zero)
            {
                waveInUnprepareHeader(_handle, _headers[i], (uint)_headerSize);
                Marshal.FreeHGlobal(_headers[i]);
                _headers[i] = IntPtr.Zero;
            }

            if (_buffers[i] != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_buffers[i]);
                _buffers[i] = IntPtr.Zero;
            }
        }

        if (_handle != IntPtr.Zero)
        {
            waveInClose(_handle);
            _handle = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (_running)
        {
            Stop();
        }
    }

    private static void Check(int result, string call)
    {
        if (result != 0)
        {
            throw new InvalidOperationException(
                result == 2
                    ? "Kein Mikrofon gefunden (waveIn: BADDEVICEID). Mikrofonzugriff in Windows-Datenschutz prüfen."
                    : $"{call} fehlgeschlagen (MMRESULT {result}).");
        }
    }

    // ---- winmm interop ----

    private const uint WaveMapper = unchecked((uint)-1);
    private const uint CallbackNull = 0;
    private const uint WhdrDone = 0x1;

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatEx
    {
        public short wFormatTag;
        public short nChannels;
        public int nSamplesPerSec;
        public int nAvgBytesPerSec;
        public short nBlockAlign;
        public short wBitsPerSample;
        public short cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveInOpen(out IntPtr phwi, uint uDeviceId, ref WaveFormatEx pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);

    [DllImport("winmm.dll")]
    private static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern int waveInStart(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern int waveInReset(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern int waveInClose(IntPtr hwi);
}
