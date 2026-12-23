using System.Numerics;

namespace TalkDrop.Core.Audio;

/// <summary>
/// Cuts long audio into pieces an engine can handle. The cut is placed in the quietest moment,
/// so words are not torn apart. All lengths are in samples at 16 kHz.
/// </summary>
public static class SpeechSplitter
{
    private const int Hop = 480; // 30 ms
    private const int WindowHops = 8; // 240 ms, about the length of a short pause

    /// <summary>
    /// Splits into consecutive pieces of at most <paramref name="maxSamples"/>. Nothing is dropped:
    /// the pieces together are the whole input.
    /// </summary>
    public static List<(int Start, int Length)> Split<T>(ReadOnlySpan<T> audio, int maxSamples)
        where T : INumber<T>
    {
        var pieces = new List<(int, int)>();
        var start = 0;
        while (audio.Length - start > maxSamples)
        {
            // Look at the last 40 % of the window, so pieces do not get needlessly short.
            var cut = FindPause(audio, start + maxSamples * 3 / 5, start + maxSamples);
            pieces.Add((start, cut - start));
            start = cut;
        }

        if (audio.Length > start)
        {
            pieces.Add((start, audio.Length - start));
        }

        return pieces;
    }

    /// <summary>Middle of the quietest 240 ms between <paramref name="from"/> and <paramref name="to"/>.</summary>
    public static int FindPause<T>(ReadOnlySpan<T> audio, int from, int to)
        where T : INumber<T>
    {
        var hops = (to - from) / Hop;
        if (hops <= WindowHops)
        {
            return to;
        }

        var energy = new double[hops];
        for (var h = 0; h < hops; h++)
        {
            foreach (var sample in audio.Slice(from + h * Hop, Hop))
            {
                var value = double.CreateTruncating(sample);
                energy[h] += value * value;
            }
        }

        var best = double.MaxValue;
        var bestHop = 0;
        var sum = 0.0;
        for (var h = 0; h < hops; h++)
        {
            sum += energy[h];
            if (h >= WindowHops)
            {
                sum -= energy[h - WindowHops];
            }

            // "<=": of several equally quiet pauses the last one gives the longest piece.
            if (h >= WindowHops - 1 && sum <= best)
            {
                best = sum;
                bestHop = h - WindowHops + 1;
            }
        }

        return from + (bestHop + WindowHops / 2) * Hop;
    }

    /// <summary>One attempt to transcribe a piece. Complete = false: the engine ran out of room before the end.</summary>
    public delegate (string Text, bool Complete) TranscribePiece(ReadOnlySpan<float> piece);

    /// <summary>
    /// Transcribes audio of any length. If a piece holds more words than the engine can return, it is
    /// halved in a pause and tried again, so fast speech does not lose its end.
    /// </summary>
    public static string TranscribeAll(ReadOnlySpan<float> audio, int maxSamples, TranscribePiece transcribe)
    {
        var texts = new List<string>();
        foreach (var (start, length) in Split(audio, maxSamples))
        {
            TranscribeInto(texts, audio.Slice(start, length), depth: 0, transcribe);
        }

        return string.Join(" ", texts);
    }

    private static void TranscribeInto(List<string> texts, ReadOnlySpan<float> piece, int depth, TranscribePiece transcribe)
    {
        const int minimum = 16000 / 4; // shorter remains hold no word
        const int maxDepth = 2; // 30 s -> 7.5 s, no speaker is faster than that
        if (piece.Length < minimum)
        {
            return;
        }

        var (text, complete) = transcribe(piece);
        if (!complete && depth < maxDepth)
        {
            Log.Info($"Piece of {piece.Length / 16000.0:F1}s holds too many words, splitting it");
            var cut = FindPause(piece, piece.Length * 7 / 20, piece.Length * 13 / 20);
            TranscribeInto(texts, piece[..cut], depth + 1, transcribe);
            TranscribeInto(texts, piece[cut..], depth + 1, transcribe);
            return;
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            texts.Add(text.Trim());
        }
    }
}
