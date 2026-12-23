using System.Runtime.InteropServices;

namespace TalkDrop.Core.Audio;

/// <summary>
/// Reads the sound of an audio or video file (mp3, m4a, wav, wma, mp4 …) as 16 kHz mono PCM16.
/// Uses Media Foundation, which is part of Windows: no NuGet package, no codec files, works on ARM64.
/// </summary>
public static class AudioFileReader
{
    /// <summary>Longest recording that is accepted; the audio is held in memory (about 115 MB per hour).</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(4);

    private const int SampleRate = WaveInRecorder.SampleRate;
    private const uint FirstAudioStream = 0xFFFFFFFD;
    private const uint AllStreams = 0xFFFFFFFE;
    private const uint EndOfStream = 0x2;
    private const uint MfVersion = 0x20070;

    public static short[] Read(string path, CancellationToken ct = default)
    {
        IMFSourceReader? reader = null;
        IMFMediaType? type = null;
        Start();
        try
        {
            var hr = MFCreateSourceReaderFromURL(path, IntPtr.Zero, out reader);
            if (hr < 0 || reader is null)
            {
                throw new InvalidDataException($"Windows kann diese Datei nicht öffnen (0x{hr:X8}). Unterstützt werden z. B. MP3, M4A, WAV, WMA und MP4.");
            }

            reader.SetStreamSelection(AllStreams, false);
            if (reader.SetStreamSelection(FirstAudioStream, true) < 0)
            {
                throw new InvalidDataException("Die Datei enthält keine Tonspur.");
            }

            // Windows decodes, mixes down to mono and resamples.
            Marshal.ThrowExceptionForHR(MFCreateMediaType(out type));
            SetGuid(type, MtMajorType, MediaTypeAudio);
            SetGuid(type, MtSubtype, AudioFormatPcm);
            SetInt(type, MtChannels, 1);
            SetInt(type, MtSamplesPerSecond, SampleRate);
            SetInt(type, MtBitsPerSample, 16);
            SetInt(type, MtBlockAlignment, 2);
            SetInt(type, MtAvgBytesPerSecond, SampleRate * 2);
            hr = reader.SetCurrentMediaType(FirstAudioStream, IntPtr.Zero, type);
            if (hr < 0)
            {
                throw new InvalidDataException($"Das Tonformat dieser Datei wird von Windows nicht unterstützt (0x{hr:X8}).");
            }

            return ReadSamples(reader, ct);
        }
        finally
        {
            if (type is not null)
            {
                Marshal.ReleaseComObject(type);
            }

            if (reader is not null)
            {
                Marshal.ReleaseComObject(reader);
            }

            MFShutdown();
        }
    }

    private static void Start()
    {
        try
        {
            Marshal.ThrowExceptionForHR(MFStartup(MfVersion, 0));
        }
        catch (DllNotFoundException)
        {
            throw new InvalidOperationException("Auf diesem Windows fehlen die Medienfunktionen (Media Feature Pack).");
        }
    }

    private static short[] ReadSamples(IMFSourceReader reader, CancellationToken ct)
    {
        using var pcm = new MemoryStream();
        var limit = (long)MaxDuration.TotalSeconds * SampleRate * 2;
        var chunk = Array.Empty<byte>();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var hr = reader.ReadSample(FirstAudioStream, 0, out _, out var flags, out _, out var sample);
            if (hr < 0)
            {
                throw new InvalidDataException($"Die Datei ist beschädigt oder unvollständig (0x{hr:X8}).");
            }

            if (sample is not null)
            {
                Marshal.ThrowExceptionForHR(sample.ConvertToContiguousBuffer(out var buffer));
                Marshal.ThrowExceptionForHR(buffer.Lock(out var data, out _, out var length));
                if (chunk.Length < length)
                {
                    chunk = new byte[length];
                }

                Marshal.Copy(data, chunk, 0, length);
                buffer.Unlock();
                Marshal.ReleaseComObject(buffer);
                Marshal.ReleaseComObject(sample);
                pcm.Write(chunk, 0, length);
            }

            if (pcm.Length > limit)
            {
                throw new InvalidDataException($"Die Datei ist zu lang (höchstens {MaxDuration.TotalHours:F0} Stunden).");
            }

            if ((flags & EndOfStream) != 0)
            {
                return MemoryMarshal.Cast<byte, short>(pcm.GetBuffer().AsSpan(0, (int)pcm.Length & ~1)).ToArray();
            }
        }
    }

    private static void SetGuid(IMFMediaType type, Guid key, Guid value) => Marshal.ThrowExceptionForHR(type.SetGUID(ref key, ref value));

    private static void SetInt(IMFMediaType type, Guid key, int value) => Marshal.ThrowExceptionForHR(type.SetUINT32(ref key, value));

    // ---- Media Foundation interop (only the methods used here are typed, the others keep the vtable order) ----

    private static readonly Guid MtMajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid MtSubtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid MtChannels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    private static readonly Guid MtSamplesPerSecond = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    private static readonly Guid MtBitsPerSample = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    private static readonly Guid MtBlockAlignment = new("322de230-9eeb-43bd-ab7a-ff412251541d");
    private static readonly Guid MtAvgBytesPerSecond = new("1aab75c8-cfef-451c-ab95-ac034b8e1731");
    private static readonly Guid MediaTypeAudio = new("73647561-0000-0010-8000-00aa00389b71");
    private static readonly Guid AudioFormatPcm = new("00000001-0000-0010-8000-00aa00389b71");

    [DllImport("mfplat.dll")]
    private static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll")]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll")]
    private static extern int MFCreateMediaType(out IMFMediaType type);

    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
    private static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IMFSourceReader? reader);

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSourceReader
    {
        void GetStreamSelection();

        [PreserveSig]
        int SetStreamSelection(uint stream, [MarshalAs(UnmanagedType.Bool)] bool selected);

        void GetNativeMediaType();

        void GetCurrentMediaType();

        [PreserveSig]
        int SetCurrentMediaType(uint stream, IntPtr reserved, IMFMediaType type);

        void SetCurrentPosition();

        [PreserveSig]
        int ReadSample(uint stream, uint controlFlags, out uint actualStream, out uint flags, out long timestamp, out IMFSample? sample);
    }

    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFMediaType
    {
        void GetItem();
        void GetItemType();
        void CompareItem();
        void Compare();
        void GetUINT32();
        void GetUINT64();
        void GetDouble();
        void GetGUID();
        void GetStringLength();
        void GetString();
        void GetAllocatedString();
        void GetBlobSize();
        void GetBlob();
        void GetAllocatedBlob();
        void GetUnknown();
        void SetItem();
        void DeleteItem();
        void DeleteAllItems();

        [PreserveSig]
        int SetUINT32(ref Guid key, int value);

        void SetUINT64();
        void SetDouble();

        [PreserveSig]
        int SetGUID(ref Guid key, ref Guid value);
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSample
    {
        void GetItem();
        void GetItemType();
        void CompareItem();
        void Compare();
        void GetUINT32();
        void GetUINT64();
        void GetDouble();
        void GetGUID();
        void GetStringLength();
        void GetString();
        void GetAllocatedString();
        void GetBlobSize();
        void GetBlob();
        void GetAllocatedBlob();
        void GetUnknown();
        void SetItem();
        void DeleteItem();
        void DeleteAllItems();
        void SetUINT32();
        void SetUINT64();
        void SetDouble();
        void SetGUID();
        void SetString();
        void SetBlob();
        void SetUnknown();
        void LockStore();
        void UnlockStore();
        void GetCount();
        void GetItemByIndex();
        void CopyAllItems();
        void GetSampleFlags();
        void SetSampleFlags();
        void GetSampleTime();
        void SetSampleTime();
        void GetSampleDuration();
        void SetSampleDuration();
        void GetBufferCount();
        void GetBufferByIndex();

        [PreserveSig]
        int ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
    }

    [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFMediaBuffer
    {
        [PreserveSig]
        int Lock(out IntPtr data, out int maxLength, out int currentLength);

        [PreserveSig]
        int Unlock();
    }
}
