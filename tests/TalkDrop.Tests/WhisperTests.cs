using TalkDrop.Engines.Npu;

namespace TalkDrop.Tests;

public class WhisperTokenizerTests
{
    // Reference ids from tiktoken with openai/whisper multilingual.tiktoken.
    [Fact]
    public void Encode_MatchesTiktoken()
    {
        var ids = WhisperTokenizer.Shared.Encode(" Fachbegriffe: Citrix, NetScaler, StoreFront, FSLogix, PVS, VDA, Active Directory.");
        Assert.Equal(31, ids.Count);
        Assert.Equal(new[] { 38213, 650, 861, 31387, 25, 18435, 6579, 11, 6188, 50, 9895, 260 }, ids.Take(12));
    }

    [Fact]
    public void Encode_GermanUmlauts_MatchesTiktoken()
    {
        var ids = WhisperTokenizer.Shared.Encode(" Größe Übergabe ß 123 Straße – äöü!  test");
        Assert.Equal(16, ids.Count);
        Assert.Equal(new[] { 45778, 11451, 10713, 6873, 4488, 690, 253, 34466, 43817, 1662, 3078, 973 }, ids.Take(12));
    }

    [Theory]
    [InlineData("Der VDA registriert sich am Delivery Controller.")]
    [InlineData(" Größe Übergabe ß 123 Straße – äöü!")]
    public void Decode_RoundTrips(string text)
    {
        var tokenizer = WhisperTokenizer.Shared;
        Assert.Equal(text, tokenizer.Decode(tokenizer.Encode(text)));
    }

    [Fact]
    public void Decode_SkipsSpecialTokens()
    {
        var tokenizer = WhisperTokenizer.Shared;
        var ids = new List<int> { WhisperTokenizer.StartOfTranscript, WhisperTokenizer.LanguageToken("de") };
        ids.AddRange(tokenizer.Encode(" Hallo"));
        ids.Add(WhisperTokenizer.EndOfText);
        Assert.Equal(" Hallo", tokenizer.Decode(ids));
    }

    [Theory]
    [InlineData("en", 50259)]
    [InlineData("de", 50261)]
    [InlineData("fr", 50265)]
    [InlineData("xx", 50261)]
    public void LanguageToken_FollowsWhisperOrder(string code, int expected) =>
        Assert.Equal(expected, WhisperTokenizer.LanguageToken(code));
}

public class LogMelSpectrogramTests
{
    // Reference values from transformers.WhisperFeatureExtractor for the same synthetic signal.
    [Fact]
    public void Compute_MatchesHuggingFace()
    {
        const int sr = 16000;
        var audio = new float[sr * 3];
        for (var n = 0; n < audio.Length; n++)
        {
            audio[n] = (float)(0.3 * Math.Sin(2 * Math.PI * 440 * n / sr) + 0.1 * Math.Sin(2 * Math.PI * 1234 * n / sr));
        }

        var mel = LogMelSpectrogram.Compute(audio);
        Assert.Equal(80 * 3000, mel.Length);

        float At(int m, int t) => mel[m * 3000 + t];
        const double tol = 2e-3;
        Assert.InRange(mel.Average(), -0.649853527545929 - tol, -0.649853527545929 + tol);
        Assert.InRange(mel.Max(), 1.3272807598114014 - tol, 1.3272807598114014 + tol);
        Assert.InRange(At(0, 0), 0.8960079550743103 - tol, 0.8960079550743103 + tol);
        Assert.InRange(At(10, 50), 1.2378132343292236 - tol, 1.2378132343292236 + tol);
        Assert.InRange(At(25, 120), -0.544184684753418 - tol, -0.544184684753418 + tol);
        Assert.InRange(At(40, 150), -0.6727192401885986 - tol, -0.6727192401885986 + tol);
        Assert.InRange(At(5, 2999), -0.6727192401885986 - tol, -0.6727192401885986 + tol);
    }
}
