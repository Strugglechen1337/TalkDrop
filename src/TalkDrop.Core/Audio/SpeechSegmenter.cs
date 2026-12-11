namespace TalkDrop.Core.Audio;

/// <summary>
/// Streaming utterance segmentation for the hands-free ("open") mode.
/// Feed PCM as it arrives; a segment is emitted after a pause of <see cref="SilenceMs"/>
/// or when it reaches <see cref="MaxSegmentMs"/>. Uses an adaptive noise floor with hysteresis.
/// </summary>
public sealed class SpeechSegmenter
{
    private const int FrameSamples = SpeechDetector.FrameSamples;
    private const int FrameMs = 30;
    private const int StartFrames = 3;
    private const int PreRollFrames = 10;

    private readonly float _minThreshold;
    private readonly List<short> _carry = new();
    private readonly Queue<short[]> _preRoll = new();
    private readonly List<short> _current = new();

    private float _noiseFloor;
    private bool _inSpeech;
    private int _aboveRun;
    private int _silenceFrames;
    private int _speechFrames;

    public SpeechSegmenter(int silenceMs, int minSpeechMs, int maxSegmentMs, float minThreshold)
    {
        SilenceMs = Math.Max(200, silenceMs);
        MinSpeechMs = Math.Max(100, minSpeechMs);
        MaxSegmentMs = Math.Clamp(maxSegmentMs, 2000, 29000);
        _minThreshold = minThreshold;
        _noiseFloor = minThreshold / 3f;
    }

    public int SilenceMs { get; }

    public int MinSpeechMs { get; }

    public int MaxSegmentMs { get; }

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
    }

    private short[]? ProcessFrame(short[] frame)
    {
        var rms = SpeechDetector.Rms(frame);
        var threshold = Math.Max(_noiseFloor * 3.0f, _minThreshold);

        if (!_inSpeech)
        {
            _preRoll.Enqueue(frame);
            while (_preRoll.Count > PreRollFrames)
            {
                _preRoll.Dequeue();
            }

            if (rms >= threshold)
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
                // Track background noise slowly so the threshold follows the room.
                _noiseFloor = _noiseFloor * 0.97f + rms * 0.03f;
            }

            return null;
        }

        _current.AddRange(frame);
        if (rms >= threshold * 0.7f)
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
