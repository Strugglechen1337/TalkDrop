using TalkDrop.App.Hotkeys;
using TalkDrop.Core.Audio;
using TalkDrop.Core.Text;
using TalkDrop.Engines.Npu;

namespace TalkDrop.Tests;

public class AudioTests
{
    private static short[] Tone(double seconds, double amplitude, int hz = 300)
    {
        var samples = new short[(int)(seconds * 16000)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(amplitude * 32767 * Math.Sin(2 * Math.PI * hz * i / 16000));
        }

        return samples;
    }

    private static short[] Concat(params short[][] parts) => parts.SelectMany(p => p).ToArray();

    [Fact]
    public void Wav_RoundTrip()
    {
        var pcm = Tone(0.5, 0.3);
        var wav = WavWriter.FromPcm16(SpeechDetector.ToBytes(pcm), 16000, 1);
        var floats = WavReader.ReadPcm16MonoAsFloat(wav);
        Assert.Equal(pcm.Length, floats.Length);
        Assert.Equal(pcm[100] / 32768f, floats[100], 5);
    }

    [Fact]
    public void TrimSilence_SkipsPureSilence()
    {
        var result = SpeechDetector.TrimSilence(new short[16000 * 2], 0.005f, out var peak);
        Assert.Empty(result);
        Assert.Equal(0f, peak);
    }

    [Fact]
    public void TrimSilence_KeepsSpeechWithMargin()
    {
        var pcm = Concat(new short[16000], Tone(1.0, 0.2), new short[16000]);
        var result = SpeechDetector.TrimSilence(pcm, 0.005f, out _);
        Assert.InRange(result.Length, 16000, 16000 + 2 * 4800 + 960);
    }

    [Fact]
    public void Segmenter_SplitsOnPauses()
    {
        var segmenter = new SpeechSegmenter(silenceMs: 600, minSpeechMs: 300, maxSegmentMs: 25000, minThreshold: 0.005f);
        var audio = Concat(new short[8000], Tone(1.0, 0.2), new short[16000], Tone(0.8, 0.2), new short[16000]);
        var segments = new List<short[]>();
        for (var offset = 0; offset < audio.Length; offset += 1600)
        {
            segments.AddRange(segmenter.Feed(audio.AsSpan(offset, Math.Min(1600, audio.Length - offset))));
        }

        Assert.Equal(2, segments.Count);
        Assert.False(segmenter.InSpeech);
    }

    [Fact]
    public void Segmenter_IgnoresShortClicks()
    {
        var segmenter = new SpeechSegmenter(600, 300, 25000, 0.005f);
        var audio = Concat(new short[8000], Tone(0.12, 0.3), new short[16000]);
        Assert.Empty(segmenter.Feed(audio));
    }

    [Fact]
    public void Segmenter_FlushReturnsPendingSpeech()
    {
        var segmenter = new SpeechSegmenter(600, 300, 25000, 0.005f);
        segmenter.Feed(Concat(new short[8000], Tone(1.0, 0.2)));
        Assert.True(segmenter.InSpeech);
        Assert.NotNull(segmenter.Flush());
    }
}

public class TranscriptCleanerTests
{
    [Theory]
    [InlineData("Untertitel im Auftrag des ZDF, 2017", "")]
    [InlineData("  Vielen Dank fürs Zuschauen!  ", "")]
    [InlineData("Untertitel der Amara.org-Community", "")]
    [InlineData("Der Server läuft wieder.  Untertitel im Auftrag des ZDF.", "Der Server läuft wieder.")]
    [InlineData("Bitte   prüfe den   VDA.", "Bitte prüfe den VDA.")]
    [InlineData("Danke für die schnelle Hilfe.", "Danke für die schnelle Hilfe.")]
    public void Clean_RemovesHallucinations(string input, string expected) =>
        Assert.Equal(expected, TranscriptCleaner.Clean(input));
}

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+Space", true, true, false, false, Keys.Space)]
    [InlineData("strg+umschalt+d", true, false, true, false, Keys.D)]
    [InlineData("Win+F9", false, false, false, true, Keys.F9)]
    [InlineData("Esc", false, false, false, false, Keys.Escape)]
    [InlineData("Ctrl+1", true, false, false, false, Keys.D1)]
    public void Parse_Valid(string text, bool ctrl, bool alt, bool shift, bool win, Keys key)
    {
        Assert.True(HotkeyDefinition.TryParse(text, out var hk, out _));
        Assert.Equal(new HotkeyDefinition(ctrl, alt, shift, win, key), hk);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+Foo")]
    public void Parse_Invalid(string text) => Assert.False(HotkeyDefinition.TryParse(text, out _, out _));

    [Fact]
    public void RoundTrip_And_Display()
    {
        Assert.True(HotkeyDefinition.TryParse("Ctrl+Alt+Space", out var hk, out _));
        Assert.Equal("Ctrl+Alt+Space", hk.ToString());
        Assert.Equal("Strg + Alt + Leertaste", hk.ToDisplayString());
    }

    [Fact]
    public void Optional_EmptyMeansDisabled()
    {
        Assert.True(HotkeyDefinition.TryParseOptional("  ", out var hk, out _));
        Assert.Null(hk);
    }
}
