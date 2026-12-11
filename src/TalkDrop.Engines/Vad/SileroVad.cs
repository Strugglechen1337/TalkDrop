using Microsoft.ML.OnnxRuntime;
using TalkDrop.Core;
using TalkDrop.Core.Audio;

namespace TalkDrop.Engines.Vad;

/// <summary>
/// Silero VAD v5 (MIT, snakers4/silero-vad) on the CPU via ONNX Runtime.
/// 512-sample windows at 16 kHz plus 64 samples of context from the previous window, recurrent state [2,1,128].
/// Much better than a loudness threshold at telling speech from keyboard noise or background chatter.
/// </summary>
public sealed class SileroVad : ISpeechProbability, IDisposable
{
    private const int Window = 512;
    private const int Context = 64;

    private readonly InferenceSession _session;
    private readonly RunOptions _runOptions = new();
    private readonly float[] _input = new float[Context + Window];
    private readonly float[] _state = new float[2 * 1 * 128];
    private readonly long[] _sampleRate = [16000];
    private readonly OrtValue _inputValue;
    private readonly OrtValue _stateValue;
    private readonly OrtValue _srValue;
    private readonly string[] _inputNames = ["input", "state", "sr"];
    private readonly string[] _outputNames = ["output", "stateN"];

    private SileroVad(InferenceSession session)
    {
        _session = session;
        _inputValue = OrtValue.CreateTensorValueFromMemory(_input, new long[] { 1, Context + Window });
        _stateValue = OrtValue.CreateTensorValueFromMemory(_state, new long[] { 2, 1, 128 });
        _srValue = OrtValue.CreateTensorValueFromMemory(_sampleRate, Array.Empty<long>());
    }

    public int FrameSamples => Window;

    /// <summary>Loads the embedded model; returns null (energy VAD fallback) if anything fails.</summary>
    public static SileroVad? TryCreate()
    {
        try
        {
            using var stream = typeof(SileroVad).Assembly.GetManifestResourceStream("TalkDrop.Engines.silero_vad.onnx")
                               ?? throw new InvalidOperationException("Embedded Silero model missing.");
            using var ms = new MemoryStream();
            stream.CopyTo(ms);

            var options = new SessionOptions
            {
                IntraOpNumThreads = 1,
                InterOpNumThreads = 1,
                LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
            };
            return new SileroVad(new InferenceSession(ms.ToArray(), options));
        }
        catch (Exception ex)
        {
            Log.Warn($"Silero VAD unavailable, using energy detection: {ex.Message}");
            return null;
        }
    }

    public float Process(ReadOnlySpan<float> frame)
    {
        if (frame.Length != Window)
        {
            throw new ArgumentException($"Silero expects {Window} samples.", nameof(frame));
        }

        // Shift the last 64 samples of the previous window in as context.
        Array.Copy(_input, Window, _input, 0, Context);
        frame.CopyTo(_input.AsSpan(Context));

        using var outputs = _session.Run(_runOptions, _inputNames, new[] { _inputValue, _stateValue, _srValue }, _outputNames);
        var probability = outputs.ElementAt(0).GetTensorDataAsSpan<float>()[0];
        outputs.ElementAt(1).GetTensorDataAsSpan<float>().CopyTo(_state);
        return probability;
    }

    public void Reset()
    {
        Array.Clear(_input);
        Array.Clear(_state);
    }

    public void Dispose()
    {
        _inputValue.Dispose();
        _stateValue.Dispose();
        _srValue.Dispose();
        _runOptions.Dispose();
        _session.Dispose();
    }
}
