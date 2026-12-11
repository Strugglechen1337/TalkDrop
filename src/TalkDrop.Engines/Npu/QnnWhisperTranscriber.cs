using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using TalkDrop.Core;
using TalkDrop.Core.Abstractions;
using TalkDrop.Core.Config;

namespace TalkDrop.Engines.Npu;

/// <summary>
/// Whisper on the Snapdragon Hexagon NPU via ONNX Runtime + QNN EP, using Qualcomm AI Hub
/// precompiled encoder/decoder models (HfWhisperEncoder / HfWhisperDecoder I/O contract):
/// encoder: input_features (1,80,3000) -> k/v_cache_cross_i;
/// decoder: input_ids, attention_mask (1,1,1,200), k/v_cache_self_i_in, k/v_cache_cross_i, position_ids
///          -> logits, k/v_cache_self_i_out.
/// Tensor element types (float32/float16) and shapes are read from the model at load time.
/// </summary>
public sealed class QnnWhisperTranscriber : ITranscriber, IDisposable
{
    private const float MaskNeg = -100f;
    private const int MaxPromptTokens = 64;

    private readonly InferenceSession _encoder;
    private readonly InferenceSession _decoder;
    private readonly NpuSettings _settings;
    private readonly WhisperTokenizer _tokenizer = WhisperTokenizer.Shared;
    private readonly object _runLock = new();

    private readonly string _encoderInput;
    private readonly string _inputIds;
    private readonly string _attentionMask;
    private readonly string _positionIds;
    private readonly string[] _selfInputs;
    private readonly string[] _crossInputs;
    private readonly string _logitsOutput;
    private readonly Dictionary<string, string> _selfOutToIn;
    private readonly int _maxPositions;

    public string ModelDirectory { get; }

    private QnnWhisperTranscriber(string modelDirectory, InferenceSession encoder, InferenceSession decoder, NpuSettings settings)
    {
        ModelDirectory = modelDirectory;
        _encoder = encoder;
        _decoder = decoder;
        _settings = settings;

        _encoderInput = encoder.InputMetadata.Keys.First();

        var inputs = decoder.InputMetadata.Keys.ToList();
        _inputIds = inputs.FirstOrDefault(n => n.Contains("input_ids", StringComparison.OrdinalIgnoreCase)) ?? inputs[0];
        _attentionMask = inputs.FirstOrDefault(n => n.Contains("attention_mask", StringComparison.OrdinalIgnoreCase)) ?? inputs[1];
        _positionIds = inputs.FirstOrDefault(n => n.Contains("position", StringComparison.OrdinalIgnoreCase)) ?? inputs[^1];
        _selfInputs = inputs.Where(n => n.Contains("cache_self", StringComparison.OrdinalIgnoreCase)).ToArray();
        _crossInputs = inputs.Where(n => n.Contains("cache_cross", StringComparison.OrdinalIgnoreCase)).ToArray();

        var outputs = decoder.OutputMetadata.Keys.ToList();
        _logitsOutput = outputs.FirstOrDefault(n => n.Contains("logits", StringComparison.OrdinalIgnoreCase)) ?? outputs[0];
        var selfOutputs = outputs.Where(n => n.Contains("cache_self", StringComparison.OrdinalIgnoreCase)).ToArray();

        _selfOutToIn = new Dictionary<string, string>();
        for (var i = 0; i < selfOutputs.Length; i++)
        {
            var guess = selfOutputs[i].Replace("_out", "_in", StringComparison.OrdinalIgnoreCase);
            _selfOutToIn[selfOutputs[i]] = _selfInputs.Contains(guess)
                ? guess
                : i < _selfInputs.Length ? _selfInputs[i] : throw new InvalidOperationException($"No decoder input for {selfOutputs[i]}");
        }

        _maxPositions = Dims(decoder.InputMetadata[_attentionMask]).Last();

        if (_selfInputs.Length == 0 || _crossInputs.Length == 0 || selfOutputs.Length != _selfInputs.Length)
        {
            throw new InvalidOperationException("Decoder-Modell hat nicht das erwartete Qualcomm-Whisper-Format.");
        }
    }

    public string Id => EngineIds.Npu;

    public bool IsCloud => false;

    public static QnnWhisperTranscriber Load(string modelDirectory, NpuSettings settings)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            throw new TranscriptionException("Die NPU-Engine benötigt den ARM64-Build auf einem Snapdragon-Gerät.");
        }

        var files = NpuModelStore.Find(modelDirectory)
                    ?? throw new TranscriptionException($"Kein NPU-Modell in {modelDirectory}. Tray-Menü → „NPU-Modell herunterladen“.");

        var backend = Path.Combine(AppContext.BaseDirectory, "QnnHtp.dll");
        if (!File.Exists(backend))
        {
            throw new TranscriptionException($"QnnHtp.dll fehlt neben TalkDrop.exe ({AppContext.BaseDirectory}).");
        }

        var sw = Stopwatch.StartNew();
        var encoder = new InferenceSession(files.Encoder, CreateOptions(backend, settings));
        InferenceSession decoder;
        try
        {
            decoder = new InferenceSession(files.Decoder, CreateOptions(backend, settings));
        }
        catch
        {
            encoder.Dispose();
            throw;
        }

        Log.Info($"NPU model loaded in {sw.ElapsedMilliseconds} ms: {files.Encoder} | {files.Decoder}");
        LogMetadata("encoder", encoder);
        LogMetadata("decoder", decoder);
        return new QnnWhisperTranscriber(modelDirectory, encoder, decoder, settings);
    }

    public Task<TranscriptionResult> TranscribeAsync(TranscriptionRequest request, CancellationToken cancellationToken) =>
        Task.Run(() => Transcribe(request, cancellationToken), cancellationToken);

    private TranscriptionResult Transcribe(TranscriptionRequest request, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var audio = WavReader.ReadPcm16MonoAsFloat(request.WavPcm16kMono.Span);
        var prompt = BuildPrompt(request);

        var texts = new List<string>();
        lock (_runLock)
        {
            for (var offset = 0; offset < audio.Length; offset += LogMelSpectrogram.NSamples)
            {
                ct.ThrowIfCancellationRequested();
                var length = Math.Min(LogMelSpectrogram.NSamples, audio.Length - offset);
                if (length < LogMelSpectrogram.SampleRate / 4)
                {
                    break;
                }

                var tokens = TranscribeChunk(audio.AsSpan(offset, length), prompt, ct);
                var text = _tokenizer.Decode(tokens).Trim();
                if (text.Length > 0)
                {
                    texts.Add(text);
                }
            }
        }

        return new TranscriptionResult(string.Join(" ", texts), sw.Elapsed, Id);
    }

    private List<int> BuildPrompt(TranscriptionRequest request)
    {
        var prompt = new List<int>();
        if (_settings.UseVocabularyPrompt && request.Vocabulary.Count > 0)
        {
            var words = _tokenizer.Encode(" " + string.Join(", ", request.Vocabulary) + ".");
            prompt.Add(WhisperTokenizer.StartOfPrev);
            prompt.AddRange(words.Count > MaxPromptTokens ? words.GetRange(words.Count - MaxPromptTokens, MaxPromptTokens) : words);
        }

        prompt.Add(WhisperTokenizer.StartOfTranscript);
        prompt.Add(WhisperTokenizer.LanguageToken(request.Language));
        prompt.Add(WhisperTokenizer.Transcribe);
        prompt.Add(WhisperTokenizer.NoTimestamps);
        return prompt;
    }

    private List<int> TranscribeChunk(ReadOnlySpan<float> audio, List<int> prompt, CancellationToken ct)
    {
        var features = LogMelSpectrogram.Compute(audio);
        var encMeta = _encoder.InputMetadata[_encoderInput];

        using var encOut = _encoder.Run(new List<NamedOnnxValue> { Tensor(_encoderInput, encMeta, features) });
        var crossValues = MapCross(encOut.ToList());

        var maskMeta = _decoder.InputMetadata[_attentionMask];
        var mask = new float[_maxPositions];
        Array.Fill(mask, MaskNeg);

        var selfValues = _selfInputs
            .Select(name => Zeros(name, _decoder.InputMetadata[name]))
            .ToDictionary(v => v.Name);

        var sequence = new List<int>(prompt);
        var generated = new List<int>();
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue>? previous = null;

        try
        {
            for (var n = 0; n < _maxPositions - 1 && n < sequence.Count; n++)
            {
                ct.ThrowIfCancellationRequested();
                mask[_maxPositions - n - 1] = 0f;

                var inputs = new List<NamedOnnxValue>(selfValues.Count + crossValues.Count + 3)
                {
                    IntTensor(_inputIds, _decoder.InputMetadata[_inputIds], sequence[n]),
                    Tensor(_attentionMask, maskMeta, mask),
                    IntTensor(_positionIds, _decoder.InputMetadata[_positionIds], n),
                };
                inputs.AddRange(selfValues.Values);
                inputs.AddRange(crossValues);

                var outputs = _decoder.Run(inputs);
                previous?.Dispose();
                previous = outputs;

                selfValues.Clear();
                foreach (var output in outputs)
                {
                    if (_selfOutToIn.TryGetValue(output.Name, out var inputName))
                    {
                        selfValues[inputName] = Rename(inputName, output, _decoder.InputMetadata[inputName]);
                    }
                }

                if (n < prompt.Count - 1)
                {
                    continue; // still feeding forced prompt tokens
                }

                var next = ArgMax(outputs.First(o => o.Name == _logitsOutput));
                if (next == WhisperTokenizer.EndOfText || IsLooping(generated, next))
                {
                    break;
                }

                generated.Add(next);
                sequence.Add(next);
            }
        }
        finally
        {
            previous?.Dispose();
        }

        return generated;
    }

    private List<NamedOnnxValue> MapCross(List<DisposableNamedOnnxValue> encoderOutputs)
    {
        var byName = encoderOutputs.ToDictionary(o => o.Name);
        var result = new List<NamedOnnxValue>(_crossInputs.Length);
        for (var i = 0; i < _crossInputs.Length; i++)
        {
            var name = _crossInputs[i];
            var source = byName.TryGetValue(name, out var match)
                ? match
                : i < encoderOutputs.Count ? encoderOutputs[i] : throw new InvalidOperationException($"No encoder output for {name}");
            result.Add(Rename(name, source, _decoder.InputMetadata[name]));
        }

        return result;
    }

    private static bool IsLooping(List<int> generated, int next)
    {
        const int window = 12;
        if (generated.Count < window)
        {
            return false;
        }

        for (var i = generated.Count - window; i < generated.Count; i++)
        {
            if (generated[i] != next)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Greedy pick over text tokens and end-of-text; other special tokens are suppressed.</summary>
    private static int ArgMax(DisposableNamedOnnxValue logits)
    {
        var best = WhisperTokenizer.EndOfText;
        var bestValue = float.MinValue;

        if (logits.ElementType == TensorElementType.Float16)
        {
            var span = logits.AsTensor<Float16>().ToArray();
            var limit = Math.Min(span.Length, WhisperTokenizer.EndOfText + 1);
            for (var i = 0; i < limit; i++)
            {
                var v = (float)span[i];
                if (v > bestValue)
                {
                    bestValue = v;
                    best = i;
                }
            }
        }
        else
        {
            var tensor = logits.AsTensor<float>();
            var limit = (int)Math.Min(tensor.Length, WhisperTokenizer.EndOfText + 1);
            var i = 0;
            foreach (var v in tensor)
            {
                if (i >= limit)
                {
                    break;
                }

                if (v > bestValue)
                {
                    bestValue = v;
                    best = i;
                }

                i++;
            }
        }

        return best;
    }

    // ---- tensor helpers ----

    private static SessionOptions CreateOptions(string backendPath, NpuSettings settings)
    {
        var options = new SessionOptions
        {
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_WARNING,
        };
        options.AppendExecutionProvider("QNN", new Dictionary<string, string>
        {
            ["backend_path"] = backendPath,
            ["htp_performance_mode"] = string.IsNullOrWhiteSpace(settings.PerformanceMode) ? "burst" : settings.PerformanceMode,
        });
        options.AddSessionConfigEntry("session.disable_cpu_ep_fallback", "1");
        return options;
    }

    private static int[] Dims(NodeMetadata meta) => meta.Dimensions.Select(d => d <= 0 ? 1 : d).ToArray();

    private static NamedOnnxValue Tensor(string name, NodeMetadata meta, float[] data)
    {
        var dims = Dims(meta);
        if (meta.ElementDataType == TensorElementType.Float16)
        {
            var half = new Float16[data.Length];
            for (var i = 0; i < data.Length; i++)
            {
                half[i] = (Float16)data[i];
            }

            return NamedOnnxValue.CreateFromTensor(name, new DenseTensor<Float16>(half, dims));
        }

        return NamedOnnxValue.CreateFromTensor(name, new DenseTensor<float>(data, dims));
    }

    private static NamedOnnxValue Zeros(string name, NodeMetadata meta)
    {
        var dims = Dims(meta);
        return meta.ElementDataType == TensorElementType.Float16
            ? NamedOnnxValue.CreateFromTensor(name, new DenseTensor<Float16>(dims))
            : NamedOnnxValue.CreateFromTensor(name, new DenseTensor<float>(dims));
    }

    private static NamedOnnxValue IntTensor(string name, NodeMetadata meta, int value)
    {
        var dims = Dims(meta);
        return meta.ElementDataType == TensorElementType.Int64
            ? NamedOnnxValue.CreateFromTensor(name, new DenseTensor<long>(new[] { (long)value }, dims))
            : NamedOnnxValue.CreateFromTensor(name, new DenseTensor<int>(new[] { value }, dims));
    }

    /// <summary>Re-labels an output tensor as a decoder input, converting float32/float16 if the types differ.</summary>
    private static NamedOnnxValue Rename(string name, DisposableNamedOnnxValue source, NodeMetadata target)
    {
        var want = target.ElementDataType;
        var have = source.ElementType;

        if (have == want)
        {
            return have == TensorElementType.Float16
                ? NamedOnnxValue.CreateFromTensor(name, source.AsTensor<Float16>())
                : NamedOnnxValue.CreateFromTensor(name, source.AsTensor<float>());
        }

        var dims = Dims(target);
        if (have == TensorElementType.Float16 && want == TensorElementType.Float)
        {
            var src = source.AsTensor<Float16>().ToArray();
            var dst = new float[src.Length];
            for (var i = 0; i < src.Length; i++)
            {
                dst[i] = (float)src[i];
            }

            return NamedOnnxValue.CreateFromTensor(name, new DenseTensor<float>(dst, dims));
        }

        if (have == TensorElementType.Float && want == TensorElementType.Float16)
        {
            var src = source.AsTensor<float>().ToArray();
            var dst = new Float16[src.Length];
            for (var i = 0; i < src.Length; i++)
            {
                dst[i] = (Float16)src[i];
            }

            return NamedOnnxValue.CreateFromTensor(name, new DenseTensor<Float16>(dst, dims));
        }

        throw new InvalidOperationException($"Unsupported tensor type conversion {have} -> {want} for {name}");
    }

    private static void LogMetadata(string label, InferenceSession session)
    {
        foreach (var (name, meta) in session.InputMetadata)
        {
            Log.Info($"  {label} in  {name} {meta.ElementDataType} [{string.Join(",", meta.Dimensions)}]");
        }

        foreach (var (name, meta) in session.OutputMetadata)
        {
            Log.Info($"  {label} out {name} {meta.ElementDataType} [{string.Join(",", meta.Dimensions)}]");
        }
    }

    public void Dispose()
    {
        _encoder.Dispose();
        _decoder.Dispose();
    }
}
