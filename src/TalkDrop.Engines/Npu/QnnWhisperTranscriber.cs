using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using TalkDrop.Core;
using TalkDrop.Core.Abstractions;
using TalkDrop.Core.Audio;
using TalkDrop.Core.Config;

namespace TalkDrop.Engines.Npu;

/// <summary>
/// Whisper on the Snapdragon Hexagon NPU via ONNX Runtime + QNN EP, using Qualcomm AI Hub
/// precompiled encoder/decoder models (HfWhisperEncoder / HfWhisperDecoder I/O contract):
/// encoder: input_features (1,80,3000) -> k/v_cache_cross_i;
/// decoder: input_ids, attention_mask (1,1,1,200), k/v_cache_self_i_in, k/v_cache_cross_i, position_ids
///          -> logits, k/v_cache_self_i_out.
///
/// Performance design:
/// - all decoder buffers are OrtValues allocated once and reused; self-attention caches ping-pong
///   between two buffer sets, so no tensor is allocated or copied per token in managed code;
/// - the encoder writes its cross-attention caches straight into the decoder input buffers;
/// - buffers come from the QNN HTP shared-memory allocator when available (zero-copy CPU/NPU);
/// - a warm-up pass at load time initialises the NPU graphs so the first dictation is fast.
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
    private readonly RunOptions _runOptions = new();
    private readonly OrtAllocator? _sharedAllocator;
    private readonly OrtMemoryInfo? _sharedMemoryInfo;

    private readonly string _encoderInput;
    private readonly NodeMetadata _encoderInputMeta;
    private readonly string[] _encoderOutputNames;
    private readonly bool _encoderWritesCrossDirectly;
    private readonly int _maxPositions;
    private readonly int _melBands;
    private readonly WhisperTokenizer.SpecialTokens _tokens;

    private readonly string[] _decoderInputNames;
    private readonly string[] _decoderOutputNames;
    private readonly List<OrtValue>[] _decoderInputs = new List<OrtValue>[2];
    private readonly List<OrtValue>[] _decoderOutputs = new List<OrtValue>[2];
    private readonly OrtValue[] _selfA;
    private readonly OrtValue[] _selfB;
    private readonly OrtValue[] _cross;
    private readonly OrtValue _logits;
    private readonly OrtValue _ids;
    private readonly OrtValue _mask;
    private readonly OrtValue _position;
    private readonly int[] _idsI32 = new int[1];
    private readonly long[] _idsI64 = new long[1];
    private readonly int[] _posI32 = new int[1];
    private readonly long[] _posI64 = new long[1];
    private readonly float[] _maskF32;
    private readonly Float16[] _maskF16;
    private readonly bool _logitsIsF16;
    private readonly List<OrtValue> _owned = new();
    private bool _disposed;

    public string ModelDirectory { get; }

    public bool UsesSharedMemory => _sharedAllocator is not null;

    private QnnWhisperTranscriber(string modelDirectory, InferenceSession encoder, InferenceSession decoder, NpuSettings settings, bool trySharedMemory)
    {
        ModelDirectory = modelDirectory;
        _encoder = encoder;
        _decoder = decoder;
        _settings = settings;

        if (trySharedMemory)
        {
            try
            {
                _sharedMemoryInfo = new OrtMemoryInfo("QnnHtpShared", OrtAllocatorType.DeviceAllocator, 0, OrtMemType.Default);
                _sharedAllocator = new OrtAllocator(decoder, _sharedMemoryInfo);
            }
            catch (Exception ex)
            {
                Log.Warn($"QNN HTP shared memory allocator unavailable, using CPU buffers: {ex.Message}");
                _sharedAllocator?.Dispose();
                _sharedAllocator = null;
                _sharedMemoryInfo?.Dispose();
                _sharedMemoryInfo = null;
            }
        }

        // ---- encoder ----
        _encoderInput = encoder.InputMetadata.Keys.First();
        _encoderInputMeta = encoder.InputMetadata[_encoderInput];
        var encShape = Shape(_encoderInputMeta);
        _melBands = encShape.Length >= 2 && encShape[1] == 128 ? 128 : 80;

        // ---- decoder I/O names ----
        var inputs = decoder.InputMetadata.Keys.ToList();
        var inputIds = inputs.FirstOrDefault(n => n.Contains("input_ids", StringComparison.OrdinalIgnoreCase)) ?? inputs[0];
        var attentionMask = inputs.FirstOrDefault(n => n.Contains("attention_mask", StringComparison.OrdinalIgnoreCase)) ?? inputs[1];
        var positionIds = inputs.FirstOrDefault(n => n.Contains("position", StringComparison.OrdinalIgnoreCase)) ?? inputs[^1];
        var selfInputs = inputs.Where(n => n.Contains("cache_self", StringComparison.OrdinalIgnoreCase)).ToArray();
        var crossInputs = inputs.Where(n => n.Contains("cache_cross", StringComparison.OrdinalIgnoreCase)).ToArray();

        var outputs = decoder.OutputMetadata.Keys.ToList();
        var logitsName = outputs.FirstOrDefault(n => n.Contains("logits", StringComparison.OrdinalIgnoreCase)) ?? outputs[0];
        var selfOutputs = outputs.Where(n => n.Contains("cache_self", StringComparison.OrdinalIgnoreCase)).ToArray();

        if (selfInputs.Length == 0 || crossInputs.Length == 0 || selfOutputs.Length != selfInputs.Length)
        {
            throw new TranscriptionException("Decoder-Modell hat nicht das erwartete Qualcomm-Whisper-Format.");
        }

        // self output -> matching self input (by name, else by order)
        var selfOutputForInput = new string[selfInputs.Length];
        for (var j = 0; j < selfInputs.Length; j++)
        {
            var guess = selfInputs[j].Replace("_in", "_out", StringComparison.OrdinalIgnoreCase);
            selfOutputForInput[j] = selfOutputs.Contains(guess) ? guess : selfOutputs[j];
        }

        // cross input -> encoder output (by name, else by order)
        var encoderOutputs = encoder.OutputMetadata.Keys.ToList();
        _encoderOutputNames = new string[crossInputs.Length];
        for (var i = 0; i < crossInputs.Length; i++)
        {
            _encoderOutputNames[i] = encoderOutputs.Contains(crossInputs[i])
                ? crossInputs[i]
                : i < encoderOutputs.Count ? encoderOutputs[i] : throw new TranscriptionException($"Encoder liefert keinen Ausgang für {crossInputs[i]}.");
        }

        _encoderWritesCrossDirectly = crossInputs
            .Select((name, i) => SameLayout(decoder.InputMetadata[name], encoder.OutputMetadata[_encoderOutputNames[i]]))
            .All(x => x);

        var maskShape = Shape(decoder.InputMetadata[attentionMask]);
        _maxPositions = maskShape[^1] > 1 ? (int)maskShape[^1] : 200;

        // ---- allocate reusable buffers ----
        _cross = crossInputs.Select(n => Allocate(decoder.InputMetadata[n])).ToArray();
        _selfA = selfInputs.Select(n => Allocate(decoder.InputMetadata[n])).ToArray();
        _selfB = selfInputs.Select(n => Allocate(decoder.InputMetadata[n])).ToArray();
        _logits = Allocate(decoder.OutputMetadata[logitsName], shared: false);
        _tokens = WhisperTokenizer.SpecialTokens.ForVocabulary(Shape(decoder.OutputMetadata[logitsName]).Max());
        _logitsIsF16 = decoder.OutputMetadata[logitsName].ElementDataType == TensorElementType.Float16;

        var idsMeta = decoder.InputMetadata[inputIds];
        var idsIs64 = idsMeta.ElementDataType == TensorElementType.Int64;
        _ids = Own(idsIs64
            ? OrtValue.CreateTensorValueFromMemory(_idsI64, Shape(idsMeta))
            : OrtValue.CreateTensorValueFromMemory(_idsI32, Shape(idsMeta)));

        var posMeta = decoder.InputMetadata[positionIds];
        var posIs64 = posMeta.ElementDataType == TensorElementType.Int64;
        _position = Own(posIs64
            ? OrtValue.CreateTensorValueFromMemory(_posI64, Shape(posMeta))
            : OrtValue.CreateTensorValueFromMemory(_posI32, Shape(posMeta)));

        var maskMeta = decoder.InputMetadata[attentionMask];
        var maskIsF16 = maskMeta.ElementDataType == TensorElementType.Float16;
        _maskF32 = new float[_maxPositions];
        _maskF16 = new Float16[_maxPositions];
        _mask = Own(maskIsF16
            ? OrtValue.CreateTensorValueFromMemory(_maskF16, Shape(maskMeta))
            : OrtValue.CreateTensorValueFromMemory(_maskF32, Shape(maskMeta)));

        _decoderInputNames = new[] { inputIds, attentionMask, positionIds }.Concat(selfInputs).Concat(crossInputs).ToArray();
        _decoderOutputNames = new[] { logitsName }.Concat(selfOutputForInput).ToArray();

        // Parity 0 reads A and writes B, parity 1 the other way round.
        _decoderInputs[0] = new List<OrtValue> { _ids, _mask, _position };
        _decoderInputs[0].AddRange(_selfA);
        _decoderInputs[0].AddRange(_cross);
        _decoderOutputs[0] = new List<OrtValue> { _logits };
        _decoderOutputs[0].AddRange(_selfB);

        _decoderInputs[1] = new List<OrtValue> { _ids, _mask, _position };
        _decoderInputs[1].AddRange(_selfB);
        _decoderInputs[1].AddRange(_cross);
        _decoderOutputs[1] = new List<OrtValue> { _logits };
        _decoderOutputs[1].AddRange(_selfA);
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

        var backend = FindBackendPath("QnnHtp.dll")
                      ?? throw new TranscriptionException($"QnnHtp.dll wurde nicht gefunden (gesucht in {AppContext.BaseDirectory} und Single-File-Entpackverzeichnis).");

        if (settings.SharedMemory)
        {
            try
            {
                return LoadCore(modelDirectory, files, backend, settings, sharedMemory: true);
            }
            catch (Exception ex)
            {
                Log.Warn($"NPU load with shared memory failed, retrying with CPU buffers: {ex.Message}");
            }
        }

        return LoadCore(modelDirectory, files, backend, settings, sharedMemory: false);
    }

    internal static string? FindBackendPath(string fileName)
    {
        var dirs = new List<string>();
        if (!string.IsNullOrWhiteSpace(AppContext.BaseDirectory))
        {
            dirs.Add(AppContext.BaseDirectory);
        }

        if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string nativeDirs)
        {
            foreach (var dir in nativeDirs.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                dirs.Add(dir);
            }
        }

        var exeDir = Path.GetDirectoryName(Environment.ProcessPath);
        if (!string.IsNullOrWhiteSpace(exeDir))
        {
            dirs.Add(exeDir);
        }

        foreach (var dir in dirs)
        {
            var candidate = Path.Combine(dir, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static QnnWhisperTranscriber LoadCore(string modelDirectory, NpuModelStore.ModelFiles files, string backend, NpuSettings settings, bool sharedMemory)
    {
        var sw = Stopwatch.StartNew();
        InferenceSession? encoder = null;
        InferenceSession? decoder = null;
        QnnWhisperTranscriber? transcriber = null;
        try
        {
            encoder = new InferenceSession(files.Encoder, CreateOptions(backend, settings, sharedMemory));
            decoder = new InferenceSession(files.Decoder, CreateOptions(backend, settings, sharedMemory));
            var loadMs = sw.ElapsedMilliseconds;

            transcriber = new QnnWhisperTranscriber(modelDirectory, encoder, decoder, settings, sharedMemory);
            LogMetadata("encoder", encoder);
            LogMetadata("decoder", decoder);

            sw.Restart();
            transcriber.WarmUp();
            Log.Info($"NPU model ready: load {loadMs} ms, warm-up {sw.ElapsedMilliseconds} ms, shared memory {transcriber.UsesSharedMemory}, " +
                     $"mels {transcriber._melBands}, languages {transcriber._tokens.NumLanguages}, positions {transcriber._maxPositions}, " +
                     $"encoder->cross direct {transcriber._encoderWritesCrossDirectly}. {files.Encoder} | {files.Decoder}");
            return transcriber;
        }
        catch
        {
            if (transcriber is not null)
            {
                transcriber.Dispose();
            }
            else
            {
                encoder?.Dispose();
                decoder?.Dispose();
            }

            throw;
        }
    }

    public Task<TranscriptionResult> TranscribeAsync(TranscriptionRequest request, CancellationToken cancellationToken) =>
        Task.Run(() => Transcribe(request, cancellationToken), cancellationToken);

    private TranscriptionResult Transcribe(TranscriptionRequest request, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var audio = WavReader.ReadPcm16MonoAsFloat(request.WavPcm16kMono.Span);
        var prompt = BuildPrompt(request.Language, request.Vocabulary);

        var tokenCount = 0;
        var text = SpeechSplitter.TranscribeAll(audio, LogMelSpectrogram.NSamples, piece =>
        {
            ct.ThrowIfCancellationRequested();
            lock (_runLock)
            {
                if (_disposed)
                {
                    throw new TranscriptionException("Das NPU-Modell wurde gerade gewechselt.");
                }

                var tokens = TranscribeChunk(piece, prompt, int.MaxValue, ct, out var complete);
                tokenCount += tokens.Count;
                return (_tokenizer.Decode(tokens), complete);
            }
        });

        Log.Info($"NPU: {audio.Length / 16000.0:F1}s audio, {tokenCount} tokens in {sw.ElapsedMilliseconds} ms");
        return new TranscriptionResult(text, sw.Elapsed, Id);
    }

    /// <summary>Fast preview of an in-progress recording (only the last 30 s, limited tokens). Returns null if the engine is busy
    /// or the preview was cancelled because the final text is needed now.</summary>
    public string? TryPreview(ReadOnlySpan<float> audio, string language, CancellationToken ct, int maxTokens = 60)
    {
        if (!Monitor.TryEnter(_runLock))
        {
            return null;
        }

        try
        {
            if (_disposed)
            {
                return null;
            }

            var start = Math.Max(0, audio.Length - LogMelSpectrogram.NSamples);
            var tokens = TranscribeChunk(audio[start..], BuildPrompt(language, []), maxTokens + 4, ct, out _);
            return _tokenizer.Decode(tokens).Trim();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            Monitor.Exit(_runLock);
        }
    }

    private void WarmUp()
    {
        lock (_runLock)
        {
            var silence = new float[LogMelSpectrogram.SampleRate];
            TranscribeChunk(silence, BuildPrompt("de", []), maxSteps: 2, CancellationToken.None, out _);
        }
    }

    private List<int> BuildPrompt(string language, IReadOnlyList<string> vocabulary)
    {
        var prompt = new List<int>();
        if (_settings.UseVocabularyPrompt && vocabulary.Count > 0)
        {
            var words = _tokenizer.Encode(" " + string.Join(", ", vocabulary) + ".");
            prompt.Add(_tokens.StartOfPrev);
            prompt.AddRange(words.Count > MaxPromptTokens ? words.GetRange(words.Count - MaxPromptTokens, MaxPromptTokens) : words);
        }

        prompt.Add(_tokens.StartOfTranscript);
        prompt.Add(_tokens.Language(language));
        prompt.Add(_tokens.Transcribe);
        prompt.Add(_tokens.NoTimestamps);
        return prompt;
    }

    /// <param name="complete">False if the decoder ran out of positions before the speech ended.</param>
    private List<int> TranscribeChunk(ReadOnlySpan<float> audio, List<int> prompt, int maxSteps, CancellationToken ct, out bool complete)
    {
        complete = false;
        RunEncoder(LogMelSpectrogram.Compute(audio, _melBands));

        foreach (var value in _selfA)
        {
            value.GetTensorMutableRawData().Clear();
        }

        Array.Fill(_maskF32, MaskNeg);
        Array.Fill(_maskF16, (Float16)MaskNeg);

        var sequence = new List<int>(prompt);
        var generated = new List<int>();
        var parity = 0;
        var steps = 0;

        for (var n = 0; n < _maxPositions - 1 && n < sequence.Count && steps < maxSteps; n++, steps++)
        {
            ct.ThrowIfCancellationRequested();

            var token = sequence[n];
            _idsI32[0] = token;
            _idsI64[0] = token;
            _posI32[0] = n;
            _posI64[0] = n;
            _maskF32[_maxPositions - n - 1] = 0f;
            _maskF16[_maxPositions - n - 1] = (Float16)0f;

            _decoder.Run(_runOptions, _decoderInputNames, _decoderInputs[parity], _decoderOutputNames, _decoderOutputs[parity]);
            parity ^= 1;

            if (n < prompt.Count - 1)
            {
                continue; // still feeding forced prompt tokens
            }

            var next = ArgMax();
            if (next == WhisperTokenizer.EndOfText || IsLooping(generated, next))
            {
                complete = true;
                break;
            }

            generated.Add(next);
            sequence.Add(next);
        }

        return generated;
    }

    private void RunEncoder(float[] features)
    {
        using var input = _encoderInputMeta.ElementDataType == TensorElementType.Float16
            ? OrtValue.CreateTensorValueFromMemory(ToHalf(features), Shape(_encoderInputMeta))
            : OrtValue.CreateTensorValueFromMemory(features, Shape(_encoderInputMeta));

        var inputNames = new[] { _encoderInput };
        var inputValues = new[] { input };

        if (_encoderWritesCrossDirectly)
        {
            _encoder.Run(_runOptions, inputNames, inputValues, _encoderOutputNames, _cross);
            return;
        }

        // Encoder output types differ from the decoder inputs: convert once per audio chunk.
        using var outputs = _encoder.Run(_runOptions, inputNames, inputValues, _encoderOutputNames);
        for (var i = 0; i < _cross.Length; i++)
        {
            CopyConvert(outputs.ElementAt(i), _cross[i]);
        }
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
    private int ArgMax()
    {
        var best = WhisperTokenizer.EndOfText;
        var bestValue = float.MinValue;

        if (_logitsIsF16)
        {
            var span = _logits.GetTensorDataAsSpan<Float16>();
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
            var span = _logits.GetTensorDataAsSpan<float>();
            var limit = Math.Min(span.Length, WhisperTokenizer.EndOfText + 1);
            for (var i = 0; i < limit; i++)
            {
                if (span[i] > bestValue)
                {
                    bestValue = span[i];
                    best = i;
                }
            }
        }

        return best;
    }

    // ---- helpers ----

    private static SessionOptions CreateOptions(string backendPath, NpuSettings settings, bool sharedMemory)
    {
        var options = new SessionOptions
        {
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_WARNING,
        };

        var qnn = new Dictionary<string, string>
        {
            ["backend_path"] = backendPath,
            ["htp_performance_mode"] = string.IsNullOrWhiteSpace(settings.PerformanceMode) ? "burst" : settings.PerformanceMode,
        };
        if (sharedMemory)
        {
            qnn["enable_htp_shared_memory_allocator"] = "1";
        }

        options.AppendExecutionProvider("QNN", qnn);
        options.AddSessionConfigEntry("session.disable_cpu_ep_fallback", "1");
        return options;
    }

    private OrtValue Allocate(NodeMetadata meta, bool shared = true)
    {
        var allocator = shared && _sharedAllocator is not null ? _sharedAllocator : OrtAllocator.DefaultInstance;
        return Own(OrtValue.CreateAllocatedTensorValue(allocator, meta.ElementDataType, Shape(meta)));
    }

    private OrtValue Own(OrtValue value)
    {
        _owned.Add(value);
        return value;
    }

    private static long[] Shape(NodeMetadata meta) => meta.Dimensions.Select(d => d <= 0 ? 1L : d).ToArray();

    private static bool SameLayout(NodeMetadata a, NodeMetadata b) =>
        a.ElementDataType == b.ElementDataType && Shape(a).SequenceEqual(Shape(b));

    private static Float16[] ToHalf(float[] data)
    {
        var half = new Float16[data.Length];
        for (var i = 0; i < data.Length; i++)
        {
            half[i] = (Float16)data[i];
        }

        return half;
    }

    private static void CopyConvert(OrtValue source, OrtValue target)
    {
        var sourceType = source.GetTensorTypeAndShape().ElementDataType;
        var targetType = target.GetTensorTypeAndShape().ElementDataType;

        if (sourceType == targetType)
        {
            source.GetTensorMutableRawData().CopyTo(target.GetTensorMutableRawData());
            return;
        }

        if (sourceType == TensorElementType.Float16 && targetType == TensorElementType.Float)
        {
            var src = source.GetTensorDataAsSpan<Float16>();
            var dst = target.GetTensorMutableDataAsSpan<float>();
            for (var i = 0; i < Math.Min(src.Length, dst.Length); i++)
            {
                dst[i] = (float)src[i];
            }

            return;
        }

        if (sourceType == TensorElementType.Float && targetType == TensorElementType.Float16)
        {
            var src = source.GetTensorDataAsSpan<float>();
            var dst = target.GetTensorMutableDataAsSpan<Float16>();
            for (var i = 0; i < Math.Min(src.Length, dst.Length); i++)
            {
                dst[i] = (Float16)src[i];
            }

            return;
        }

        throw new TranscriptionException($"Nicht unterstützte Tensor-Konvertierung {sourceType} → {targetType}.");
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

    /// <summary>Waits for a running piece (about a second): freeing buffers the NPU still uses would crash the app.</summary>
    public void Dispose()
    {
        lock (_runLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var value in _owned)
            {
                value.Dispose();
            }

            _owned.Clear();
            _sharedAllocator?.Dispose();
            _sharedMemoryInfo?.Dispose();
            _runOptions.Dispose();
            _encoder.Dispose();
            _decoder.Dispose();
        }
    }
}
