using TalkDrop.App;
using TalkDrop.Core.Config;
using TalkDrop.PostProcess;
using TalkDrop.Core.Text;
using TalkDrop.Engines.Npu;
using TalkDrop.Engines.Vad;

namespace TalkDrop.Tests;

public class VoiceCommandTests
{
    [Theory]
    [InlineData("Hallo Team, neuer Absatz, der Server läuft wieder.", "Hallo Team\n\nDer Server läuft wieder.")]
    [InlineData("Erste Zeile. Neue Zeile. zweite Zeile", "Erste Zeile.\nZweite Zeile")]
    [InlineData("Offene Punkte: Aufzählungspunkt VDA neu starten Aufzählungspunkt Logs prüfen", "Offene Punkte:\n- VDA neu starten\n- Logs prüfen")]
    [InlineData("Der Punkt ist wichtig.", "Der Punkt ist wichtig.")]
    public void Structure(string input, string expected) =>
        Assert.Equal(expected, VoiceCommands.Apply(input, structure: true, spokenPunctuation: false));

    [Fact]
    public void SpokenPunctuation_WhenEnabled()
    {
        Assert.Equal("Hallo, wie geht's?", VoiceCommands.Apply("Hallo Komma wie geht's Fragezeichen", structure: true, spokenPunctuation: true));
    }

    [Fact]
    public void Disabled_LeavesTextAlone()
    {
        const string text = "Hallo neue Zeile Welt";
        Assert.Equal(text, VoiceCommands.Apply(text, structure: false, spokenPunctuation: false));
    }
}

public class WhisperV3Tests
{
    [Fact]
    public void SpecialTokens_V2()
    {
        var t = WhisperTokenizer.SpecialTokens.ForVocabulary(51865);
        Assert.Equal(50358, t.Translate);
        Assert.Equal(50359, t.Transcribe);
        Assert.Equal(50361, t.StartOfPrev);
        Assert.Equal(50363, t.NoTimestamps);
        Assert.Equal(50261, t.Language("de"));
    }

    // Whisper large-v3 adds "yue" as 100th language; specials shift by one.
    [Fact]
    public void SpecialTokens_V3()
    {
        var t = WhisperTokenizer.SpecialTokens.ForVocabulary(51866);
        Assert.Equal(50359, t.Translate);
        Assert.Equal(50360, t.Transcribe);
        Assert.Equal(50362, t.StartOfPrev);
        Assert.Equal(50364, t.NoTimestamps);
        Assert.Equal(50358, t.Language("yue"));
    }

    [Fact]
    public void Mel128_HasExpectedShape()
    {
        var mel = LogMelSpectrogram.Compute(new float[16000], 128);
        Assert.Equal(128 * 3000, mel.Length);
    }
}

public class SileroVadTests
{
    [Fact]
    public void Silence_HasLowSpeechProbability()
    {
        using var vad = SileroVad.TryCreate();
        Assert.NotNull(vad);
        var frame = new float[512];
        var p = 0f;
        for (var i = 0; i < 10; i++)
        {
            p = vad!.Process(frame);
        }

        Assert.InRange(p, 0f, 0.3f);
    }
}

public class UpdateCheckerTests
{
    [Theory]
    [InlineData("v0.3.0", "0.2.0", true)]
    [InlineData("v0.2.0", "0.2.0", false)]
    [InlineData("0.1.9", "0.2.0", false)]
    [InlineData("v1.0.0-beta", "0.9.5", true)]
    [InlineData("nonsense", "0.2.0", false)]
    public void IsNewer(string tag, string current, bool expected) =>
        Assert.Equal(expected, UpdateChecker.IsNewer(tag, current));

    [Fact]
    public void AssetNameFor_MatchesArchitecture()
    {
        Assert.Equal("TalkDrop-win-arm64.exe", UpdateChecker.AssetNameFor(System.Runtime.InteropServices.Architecture.Arm64));
        Assert.Equal("TalkDrop-win-x64.exe", UpdateChecker.AssetNameFor(System.Runtime.InteropServices.Architecture.X64));
    }

    [Fact]
    public void ParseExpectedSha256_FindsMatchingAsset()
    {
        var armHash = new string('a', 64);
        var x64Hash = new string('b', 64);
        var content = $"{armHash}  TalkDrop-win-arm64.exe\n{x64Hash} *TalkDrop-win-x64.exe\n";

        Assert.Equal(armHash, UpdateChecker.ParseExpectedSha256(content, "TalkDrop-win-arm64.exe"));
        Assert.Equal(x64Hash, UpdateChecker.ParseExpectedSha256(content, "TalkDrop-win-x64.exe"));
        Assert.Null(UpdateChecker.ParseExpectedSha256(content, "other.exe"));
    }

    [Fact]
    public void RequireMatchingChecksum_RejectsMissingAndWrongHashes()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmp, "talkdrop-update-test");
            var good = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(tmp)));
            AppUpdater.RequireMatchingChecksum(tmp, $"{good}  a.exe", "a.exe");
            Assert.Throws<InvalidOperationException>(() => AppUpdater.RequireMatchingChecksum(tmp, $"{good}  a.exe", "b.exe"));
            Assert.Throws<InvalidOperationException>(() => AppUpdater.RequireMatchingChecksum(tmp, string.Empty, "a.exe"));
            Assert.Throws<InvalidOperationException>(() => AppUpdater.RequireMatchingChecksum(tmp, $"{new string('0', 64)}  a.exe", "a.exe"));
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    [Theory]
    [InlineData("https://x/a.exe", "https://x/sums", true)]
    [InlineData("https://x/a.exe", null, false)]
    [InlineData(null, "https://x/sums", false)]
    public void CanInstall_NeedsDownloadAndChecksums(string? download, string? sums, bool expected) =>
        Assert.Equal(expected, new UpdateRelease("1.0.0", "https://x", "a.exe", download, sums).CanInstall);

    [Fact]
    public void VerifySha256_ChecksFileDigest()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmp, "talkdrop-update-test");
            var expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(tmp))).ToLowerInvariant();
            Assert.True(AppUpdater.VerifySha256(tmp, expected));
            Assert.False(AppUpdater.VerifySha256(tmp, new string('0', 64)));
        }
        finally
        {
            File.Delete(tmp);
        }
    }
}

public class DictationStyleTests
{
    [Fact]
    public void Corrected_ComesRightAfterNormal()
    {
        Assert.Equal(DictationStyles.Normal, DictationStyles.All[0]);
        Assert.Equal(DictationStyles.Corrected, DictationStyles.All[1]);
        Assert.Equal("Korrigiert", DictationStyles.Label(DictationStyles.Corrected));
    }

    [Fact]
    public void EveryStyleExceptNormal_HasAPrompt()
    {
        foreach (var style in DictationStyles.All)
        {
            var prompt = TextRewriter.PromptFor(new PostProcessSettings { Style = style });
            Assert.Equal(style == DictationStyles.Normal, string.IsNullOrWhiteSpace(prompt));
        }
    }

    [Fact]
    public async Task Normal_ReturnsTextUnchanged_WithoutNetwork()
    {
        var result = await TextRewriter.RewriteAsync("äh hallo", new PostProcessSettings(), new NoSecrets(), CancellationToken.None);
        Assert.Equal("äh hallo", result.Text);
    }

    [Theory]
    [InlineData("gpt-5-mini", true, PostProcessSettings.DefaultOpenAiModel)]
    [InlineData("gpt-5-mini-2025-08-07", true, PostProcessSettings.DefaultOpenAiModel)]
    [InlineData("gpt-5.4-mini", false, "gpt-5.4-mini")]
    [InlineData("gpt-6.1-terra", false, "gpt-6.1-terra")]
    public void Migrate_ReplacesDeprecatedGpt5Mini(string initial, bool expectedChanged, string expectedModel)
    {
        var cfg = new AppConfig();
        cfg.PostProcess.OpenAiModel = initial;

        var changed = ConfigStore.Migrate(cfg);

        Assert.Equal(expectedChanged, changed);
        Assert.Equal(expectedModel, cfg.PostProcess.OpenAiModel);
    }

    [Fact]
    public void ParseClaudeResponse_ExtractsTextBlocks()
    {
        var json = """
            {"id":"msg_1","type":"message","content":[{"type":"thinking","thinking":"..."},{"type":"text","text":"Hallo "},{"type":"text","text":"Welt."}]}
            """;

        Assert.Equal("Hallo Welt.", TextRewriter.ParseClaudeResponse(json));
    }

    [Theory]
    [InlineData("max_tokens")]
    [InlineData("refusal")]
    public void Claude_IncompleteAnswer_IsRejected(string reason)
    {
        var json = $$"""{"stop_reason":"{{reason}}","content":[{"type":"text","text":"Nur die Hälf"}]}""";
        Assert.Throws<InvalidOperationException>(() => TextRewriter.ParseClaudeResponse(json));
        Assert.Equal("Nur die Hälf", TextRewriter.ParseClaudeResponse(json.Replace(reason, "end_turn")));
    }

    [Fact]
    public void OpenAi_IncompleteAnswer_IsRejected()
    {
        var json = """{"choices":[{"finish_reason":"length","message":{"content":"Nur die Hälf"}}]}""";
        Assert.Throws<InvalidOperationException>(() => TextRewriter.ParseOpenAiResponse(json));
        Assert.Equal("Nur die Hälf", TextRewriter.ParseOpenAiResponse(json.Replace("length", "stop")));
    }

    [Fact]
    public void Gemini_IncompleteAnswer_IsRejected()
    {
        var json = """{"candidates":[{"finishReason":"MAX_TOKENS","content":{"parts":[{"text":"Nur die Hälf"}]}}]}""";
        Assert.Throws<InvalidOperationException>(() => TextRewriter.ParseGeminiResponse(json));
        Assert.Equal("Nur die Hälf", TextRewriter.ParseGeminiResponse(json.Replace("MAX_TOKENS", "STOP")));
    }

    [Fact]
    public async Task Claude_MissingKey_ThrowsHelpfulMessage()
    {
        var settings = new PostProcessSettings { Style = DictationStyles.Corrected, Provider = EngineIds.Claude };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            TextRewriter.RewriteAsync("hallo", settings, new NoSecrets(), CancellationToken.None));

        Assert.Contains("Claude-API-Key", ex.Message);
    }

    [Theory]
    [InlineData(DictationStyles.Normal, DictationStyles.Corrected)]
    [InlineData(DictationStyles.Corrected, DictationStyles.Corrected)]
    [InlineData(DictationStyles.Prose, DictationStyles.Prose)]
    [InlineData(DictationStyles.Mail, DictationStyles.Mail)]
    [InlineData(DictationStyles.Ticket, DictationStyles.Ticket)]
    public void EffectiveRewriteStyle_FallsBackFromNormalToCorrected(string active, string expected) =>
        Assert.Equal(expected, TrayApplicationContext.EffectiveRewriteStyle(active));

    [Fact]
    public void TryResetStyleToDefault_ResetsAfterOneShotStyle()
    {
        var settings = new PostProcessSettings
        {
            Style = DictationStyles.Bullets,
            ResetToDefaultAfterUse = true,
            DefaultStyle = DictationStyles.Corrected,
        };

        Assert.True(TrayApplicationContext.TryResetStyleToDefault(settings));
        Assert.Equal(DictationStyles.Corrected, settings.Style);
        Assert.False(TrayApplicationContext.TryResetStyleToDefault(settings));
    }

    [Fact]
    public void TryResetStyleToDefault_DoesNothingWhenDisabled()
    {
        var settings = new PostProcessSettings
        {
            Style = DictationStyles.Bullets,
            ResetToDefaultAfterUse = false,
            DefaultStyle = DictationStyles.Corrected,
        };

        Assert.False(TrayApplicationContext.TryResetStyleToDefault(settings));
        Assert.Equal(DictationStyles.Bullets, settings.Style);
    }

    [Fact]
    public void ConfigStore_ExportAndImport_RoundTripsSettingsAndMigrates()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"talkdrop-export-{Guid.NewGuid():N}.json");
        try
        {
            var original = new AppConfig
            {
                Vocabulary = ["NetScaler", "FSLogix", "StoreFront"],
                Ui = new UiSettings { Theme = "cyberpunk" },
                PostProcess = new PostProcessSettings
                {
                    Style = DictationStyles.Corrected,
                    ResetToDefaultAfterUse = true,
                    DefaultStyle = DictationStyles.Corrected,
                    OpenAiModel = "gpt-5-mini",
                    CustomPrompt = "Eigener Test-Prompt",
                },
            };

            ConfigStore.ExportTo(original, tmp);
            var imported = ConfigStore.ImportFrom(tmp);

            Assert.Equal(["NetScaler", "FSLogix", "StoreFront"], imported.Vocabulary);
            Assert.Equal("cyberpunk", imported.Ui.Theme);
            Assert.True(imported.PostProcess.ResetToDefaultAfterUse);
            Assert.Equal("Eigener Test-Prompt", imported.PostProcess.CustomPrompt);
            Assert.Equal(PostProcessSettings.DefaultOpenAiModel, imported.PostProcess.OpenAiModel);
        }
        finally
        {
            if (File.Exists(tmp))
            {
                File.Delete(tmp);
            }
        }
    }

    private sealed class NoSecrets : TalkDrop.Core.Security.ISecretProvider
    {
        public string? Get(string name) => null;
    }
}

public class OpenAiFormTests
{
    private static List<string> FieldNames(System.Net.Http.MultipartFormDataContent form) =>
        form.Select(part => part.Headers.ContentDisposition!.Name!.Trim('"')).ToList();

    private static readonly TalkDrop.Core.Abstractions.TranscriptionRequest Request =
        new(new byte[44], "de", new[] { "Citrix", "Net<Scaler>", "FSLogix", "" });

    [Fact]
    public void GptTranscribe_UsesKeywordsAndLanguages()
    {
        using var form = TalkDrop.Engines.OpenAiTranscriber.BuildForm("gpt-transcribe", Request);
        var names = FieldNames(form);
        Assert.Contains("languages[]", names);
        Assert.DoesNotContain("language", names);
        Assert.Equal(3, names.Count(n => n == "keywords[]"));
        Assert.DoesNotContain("response_format", names);
    }

    [Fact]
    public void OlderModels_UseLanguageAndPrompt()
    {
        using var form = TalkDrop.Engines.OpenAiTranscriber.BuildForm("gpt-4o-mini-transcribe", Request);
        var names = FieldNames(form);
        Assert.Contains("language", names);
        Assert.Contains("prompt", names);
        Assert.DoesNotContain("keywords[]", names);
    }

    [Fact]
    public void Keywords_AreSanitized() =>
        Assert.Equal(new[] { "Citrix", "NetScaler", "FSLogix" }, TalkDrop.Engines.OpenAiTranscriber.SanitizeKeywords(new[] { "Citrix", "Net<Scaler>", "FSLogix", " ", "citrix" }));
}

public class EndpointGuardTests
{
    [Fact]
    public void ForeignAddresses_AreReported_AndCanBeRejected()
    {
        var current = new AppConfig();
        var imported = new AppConfig();
        Assert.Empty(EndpointGuard.FindChanged(imported, current));

        imported.PostProcess.ClaudeEndpoint = "https://fremd.example/v1";
        imported.Npu.ModelUrls = ["https://fremd.example/model.zip"];
        Assert.Equal(["https://fremd.example/v1", "https://fremd.example/model.zip"], EndpointGuard.FindChanged(imported, current));

        EndpointGuard.KeepCurrent(imported, current);
        Assert.Empty(EndpointGuard.FindChanged(imported, current));
        Assert.Equal(current.PostProcess.ClaudeEndpoint, imported.PostProcess.ClaudeEndpoint);
    }

    [Fact]
    public void AddressesAlreadyInUse_AreNotReported()
    {
        var current = new AppConfig { OpenAi = new OpenAiSettings { Endpoint = "https://proxy.example/v1" } };
        var imported = new AppConfig { OpenAi = new OpenAiSettings { Endpoint = "https://proxy.example/v1" } };
        Assert.Empty(EndpointGuard.FindChanged(imported, current));
        Assert.Empty(EndpointGuard.FindChanged(new AppConfig(), current));
    }
}

public class ClipboardSnapshotTests
{
    [Fact]
    public void Copy_KeepsFilesImagesAndFormattedText()
    {
        var source = new DataObject();
        source.SetData(DataFormats.FileDrop, false, new[] { @"C:\a.txt" });
        source.SetData("PNG", false, new MemoryStream([1, 2, 3]));
        source.SetData(DataFormats.Rtf, false, @"{\rtf1 a}");

        IDataObject? copy = ClipboardSnapshot.Copy(source);

        Assert.NotNull(copy);
        Assert.Equal([@"C:\a.txt"], (string[])copy!.GetData(DataFormats.FileDrop, false)!);
        Assert.Equal(new byte[] { 1, 2, 3 }, ((MemoryStream)copy.GetData("PNG", false)!).ToArray());
        Assert.Equal(@"{\rtf1 a}", copy.GetData(DataFormats.Rtf, false));
        Assert.True(copy.GetDataPresent(ClipboardSnapshot.ExcludeFormat, false));
    }

    [Fact]
    public void Copy_ReturnsNull_WhenNothingCanBeRestored() =>
        Assert.Null(ClipboardSnapshot.Copy(new DataObject()));

    [Fact]
    public void ForText_IsHiddenFromClipboardHistory()
    {
        IDataObject data = ClipboardSnapshot.ForText("geheim");
        Assert.Equal("geheim", data.GetData(DataFormats.UnicodeText, false));
        foreach (var format in new[] { ClipboardSnapshot.ExcludeFormat, ClipboardSnapshot.HistoryFormat, ClipboardSnapshot.CloudFormat })
        {
            Assert.Equal(new byte[4], ((MemoryStream)data.GetData(format, false)!).ToArray());
        }
    }
}
