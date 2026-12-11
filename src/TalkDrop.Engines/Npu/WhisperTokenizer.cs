using System.Text;
using System.Text.RegularExpressions;

namespace TalkDrop.Engines.Npu;

/// <summary>
/// Whisper multilingual tokenizer (GPT-2 style byte-level BPE, tiktoken vocabulary from openai/whisper, MIT).
/// Decode and encode were verified against tiktoken; special token ids follow whisper/tokenizer.py.
/// </summary>
public sealed class WhisperTokenizer
{
    public const int EndOfText = 50257;
    public const int StartOfTranscript = 50258;
    public const int FirstLanguage = 50259;
    public const int Translate = 50358;
    public const int Transcribe = 50359;
    public const int StartOfLm = 50360;
    public const int StartOfPrev = 50361;
    public const int NoSpeech = 50362;
    public const int NoTimestamps = 50363;

    private static readonly string[] Languages =
    [
        "en", "zh", "de", "es", "ru", "ko", "fr", "ja", "pt", "tr", "pl", "ca", "nl", "ar", "sv",
        "it", "id", "hi", "fi", "vi", "he", "uk", "el", "ms", "cs", "ro", "da", "hu", "ta", "no",
        "th", "ur", "hr", "bg", "lt", "la", "mi", "ml", "cy", "sk", "te", "fa", "lv", "bn", "sr",
        "az", "sl", "kn", "et", "mk", "br", "eu", "is", "hy", "ne", "mn", "bs", "kk", "sq", "sw",
        "gl", "mr", "pa", "si", "km", "sn", "yo", "so", "af", "oc", "ka", "be", "tg", "sd", "gu",
        "am", "yi", "lo", "uz", "fo", "ht", "ps", "tk", "nn", "mt", "sa", "lb", "my", "bo", "tl",
        "mg", "as", "tt", "haw", "ln", "ha", "ba", "jw", "su", "yue",
    ];

    private static readonly Regex PreTokenizer = new(
        @"'s|'t|'re|'ve|'m|'ll|'d| ?\p{L}+| ?\p{N}+| ?[^\s\p{L}\p{N}]+|\s+(?!\S)|\s+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Lazy<WhisperTokenizer> SharedLazy = new(Load);

    // Byte sequences are keyed as Latin-1 strings (1 char per byte) for cheap dictionary lookups.
    private readonly Dictionary<string, int> _ranks;
    private readonly byte[][] _idToBytes;

    private WhisperTokenizer(Dictionary<string, int> ranks, byte[][] idToBytes)
    {
        _ranks = ranks;
        _idToBytes = idToBytes;
    }

    public static WhisperTokenizer Shared => SharedLazy.Value;

    /// <summary>Language token for Whisper v1/v2 vocabularies (99 languages).</summary>
    public static int LanguageToken(string? code) => SpecialTokens.V2.Language(code);

    /// <summary>
    /// Special token ids. Whisper large-v3 / v3-turbo add a 100th language ("yue"), which shifts every
    /// special token after the language block by one. The decoder's vocabulary size tells them apart.
    /// </summary>
    public sealed record SpecialTokens(int NumLanguages)
    {
        public static readonly SpecialTokens V2 = new(99);
        public static readonly SpecialTokens V3 = new(100);

        public static SpecialTokens ForVocabulary(long vocabularySize) => vocabularySize >= 51866 ? V3 : V2;

        public int EndOfText => WhisperTokenizer.EndOfText;

        public int StartOfTranscript => WhisperTokenizer.StartOfTranscript;

        public int Translate => FirstLanguage + NumLanguages;

        public int Transcribe => Translate + 1;

        public int StartOfLm => Translate + 2;

        public int StartOfPrev => Translate + 3;

        public int NoSpeech => Translate + 4;

        public int NoTimestamps => Translate + 5;

        public int Language(string? code)
        {
            var index = Array.IndexOf(Languages, (code ?? "de").Trim().ToLowerInvariant());
            if (index < 0 || index >= NumLanguages)
            {
                index = Array.IndexOf(Languages, "de");
            }

            return FirstLanguage + index;
        }
    }

    public string Decode(IEnumerable<int> ids)
    {
        var bytes = new List<byte>();
        foreach (var id in ids)
        {
            if (id >= 0 && id < EndOfText)
            {
                bytes.AddRange(_idToBytes[id]);
            }
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    public List<int> Encode(string text)
    {
        var result = new List<int>();
        foreach (Match match in PreTokenizer.Matches(text))
        {
            var piece = Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(match.Value));
            if (_ranks.TryGetValue(piece, out var whole))
            {
                result.Add(whole);
                continue;
            }

            result.AddRange(BytePairEncode(piece));
        }

        return result;
    }

    private IEnumerable<int> BytePairEncode(string piece)
    {
        var parts = new List<string>(piece.Length);
        foreach (var c in piece)
        {
            parts.Add(c.ToString());
        }

        while (parts.Count > 1)
        {
            var bestRank = int.MaxValue;
            var bestIndex = -1;
            for (var i = 0; i < parts.Count - 1; i++)
            {
                if (_ranks.TryGetValue(parts[i] + parts[i + 1], out var rank) && rank < bestRank)
                {
                    bestRank = rank;
                    bestIndex = i;
                }
            }

            if (bestIndex < 0)
            {
                break;
            }

            parts[bestIndex] += parts[bestIndex + 1];
            parts.RemoveAt(bestIndex + 1);
        }

        foreach (var part in parts)
        {
            if (_ranks.TryGetValue(part, out var id))
            {
                yield return id;
            }
        }
    }

    private static WhisperTokenizer Load()
    {
        using var stream = typeof(WhisperTokenizer).Assembly.GetManifestResourceStream("TalkDrop.Engines.multilingual.tiktoken")
                           ?? throw new InvalidOperationException("Embedded tokenizer vocabulary missing.");
        using var reader = new StreamReader(stream, Encoding.ASCII);

        var ranks = new Dictionary<string, int>(EndOfText, StringComparer.Ordinal);
        var idToBytes = new byte[EndOfText][];
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var space = line.IndexOf(' ');
            if (space <= 0)
            {
                continue;
            }

            // The vocabulary contains one placeholder entry ("=") that decodes to no bytes.
            var b64 = line[..space];
            var bytes = b64.TrimStart('=').Length == 0 ? Array.Empty<byte>() : Convert.FromBase64String(b64);
            var rank = int.Parse(line.AsSpan(space + 1));
            if (bytes.Length > 0)
            {
                ranks[Encoding.Latin1.GetString(bytes)] = rank;
            }

            if (rank < idToBytes.Length)
            {
                idToBytes[rank] = bytes;
            }
        }

        for (var i = 0; i < idToBytes.Length; i++)
        {
            idToBytes[i] ??= [];
        }

        return new WhisperTokenizer(ranks, idToBytes);
    }
}
