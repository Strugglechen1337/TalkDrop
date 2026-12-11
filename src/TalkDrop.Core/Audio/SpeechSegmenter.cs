namespace TalkDrop.Core.Audio;

/// <summary>Optional neural speech detector (e.g. Silero VAD) used by <see cref="SpeechSegmenter"/>.</summary>
public interface ISpeechProbability
{
    /// <summary>Samples per call (512 at 16 kHz for Silero).</summary>
    int FrameSamples { get; }

    /// <summary>Returns the probability (0..1) that the frame contains speech.</summary>
    float Process(ReadOnlySpan<float> frame);

    void Reset();
}

/// <summary>
/// Streaming utterance segmentation for the hands-free ("open") mode.
/// Feed PCM as it arrives; a segment is emitted after a pause of <see cref="SilenceMs"/>
/// or when it reaches <see cref="MaxSegmentMs"/>. Uses a neural VAD when provided,
/// otherwise an adaptive energy threshold with hysteresis.
/// </summary>
public sealed class SpeechSegmenter
{
    private const int FrameSamples = 512; // 32 ms at 16 kHz (Silero window)
    private const int FrameMs = 32;
    private const int StartFrames = 3;
    private const int PreRollFrames = 10;
    private const float SpeechStart = 0.5f;
    private const float SpeechContinue = 0.35f;

    private readonly float _minThreshold;
    private readonly ISpeechProbability? _vad;
    private readonly List<short> _carry = new();
    private readonly Queue<short[]> _preRoll = new();
    private readonly List<short> _current = new();
    private readonly float[] _floatFrame = new float[FrameSamples];

    private float _noiseFloor;
    private bool _inSpeech;
    private int _aboveRun;
    private int _silenceFrames;
    private int _speechFrames;

    public SpeechSegmenter(int silenceMs, int minSpeechMs, int maxSegmentMs, float minThreshold, ISpeechProbability? vad = null)
    {
        SilenceMs = Math.Max(200, silenceMs);
        MinSpeechMs = Math.Max(100, minSpeechMs);
        MaxSegmentMs = Math.Clamp(maxSegmentMs, 2000, 29000);
        _minThreshold = minThreshold;
        _noiseFloor = minThreshold / 3f;
        _vad = vad?.FrameSamples == FrameSamples ? vad : null;
    }

    public int SilenceMs { get; }

    public int MinSpeechMs { get; }

    public int MaxSegmentMs { get; }

    public bool UsesNeuralVad => _vad is not null;

    /// <summary>True while an utterance is being collected.</summary>
    public bool InSpeech => _inSpeech;

    public List<short[]> Feed(ReadOnlySpan<short> pcm)
    {
        var segments = new List<short[]>();
        _carry.AddRange(pcm.ToArray());

        var offset = 0;
        while (_carry.Count - offset >= FrameSamples)
        {
            var frame = _carry.GetRange(offset, FrameSamples).ToArray();
            offset += FrameSamples;
            var segment = ProcessFrame(frame);
            if (segment is not null)
            {
                segments.Add(segment);
            }
        }

        _carry.RemoveRange(0, offset);
        return segments;
    }

    /// <summary>Emits the pending utterance (e.g. when the open mode is switched off).</summary>
    public short[]? Flush()
    {
        _carry.Clear();
        return _inSpeech ? Emit() : null;
    }

    public void Reset()
    {
        _carry.Clear();
        _preRoll.Clear();
        _current.Clear();
        _inSpeech = false;
        _aboveRun = 0;
        _silenceFrames = 0;
        _speechFrames = 0;
        _vad?.Reset();
    }

    private (bool Start, bool Continue) Classify(short[] frame)
    {
        if (_vad is not null)
        {
            for (var i = 0; i < FrameSamples; i++)
            {
                _floatFrame[i] = frame[i] / 32768f;
            }

            var p = _vad.Process(_floatFrame);
            return (p >= SpeechStart, p >= SpeechContinue);
        }

        var rms = SpeechDetector.Rms(frame);
        var threshold = Math.Max(_noiseFloor * 3.0f, _minThreshold);
        if (!_inSpeech && rms < threshold)
        {
            // Track background noise slowly so the threshold follows the room.
            _noiseFloor = _noiseFloor * 0.97f + rms * 0.03f;
        }

        return (rms >= threshold, rms >= threshold * 0.7f);
    }

    private short[]? ProcessFrame(short[] frame)
    {
        var (start, cont) = Classify(frame);

        if (!_inSpeech)
        {
            _preRoll.Enqueue(frame);
            while (_preRoll.Count > PreRollFrames)
            {
                _preRoll.Dequeue();
            }

            if (start)
            {
                _aboveRun++;
                if (_aboveRun >= StartFrames)
                {
                    _inSpeech = true;
                    _current.Clear();
                    foreach (var f in _preRoll)
                    {
                        _current.AddRange(f);
                    }

                    _preRoll.Clear();
                    _speechFrames = _aboveRun;
                    _silenceFrames = 0;
                }
            }
            else
            {
                _aboveRun = 0;
            }

            return null;
        }

        _current.AddRange(frame);
        if (cont)
        {
            _speechFrames++;
            _silenceFrames = 0;
        }
        else
        {
            _silenceFrames++;
        }

        if (_silenceFrames * FrameMs >= SilenceMs)
        {
            return Emit();
        }

        if (_current.Count >= MaxSegmentMs * 16)
        {
            var segment = _current.ToArray();
            _current.Clear();
            _speechFrames = 0;
            _silenceFrames = 0;
            return segment;
        }

        return null;
    }

    private short[]? Emit()
    {
        var enoughSpeech = _speechFrames * FrameMs >= MinSpeechMs;

        // Drop most of the trailing silence, keep ~300 ms.
        var trailing = Math.Max(0, _silenceFrames - PreRollFrames) * FrameSamples;
        var length = Math.Max(0, _current.Count - trailing);
        var segment = enoughSpeech ? _current.GetRange(0, length).ToArray() : null;

        _current.Clear();
        _inSpeech = false;
        _aboveRun = 0;
        _silenceFrames = 0;
        _speechFrames = 0;
        return segment;
    }
}
