using TalkDrop.App;
using TalkDrop.Core.Config;
using TalkDrop.Core.Text;
using TalkDrop.Engines;

namespace TalkDrop.Tests;

public class ReplacementTests
{
    [Theory]
    [InlineData("Der Netz Skaler läuft.", "Der NetScaler läuft.")]
    [InlineData("Der netz-skaler läuft.", "Der NetScaler läuft.")]
    [InlineData("Der Netzskaler läuft.", "Der NetScaler läuft.")]
    [InlineData("Netz Skaler Gateway neu starten", "NetScaler Gateway VPX neu starten")] // longest entry wins
    [InlineData("Die Netzskalerin bleibt.", "Die Netzskalerin bleibt.")] // whole words only
    [InlineData("Baustein Gruß.", "Viele Grüße\nAlex")] // no full stop behind a text block
    [InlineData("Das ist ähm gut.", "Das ist gut.")]
    [InlineData("Gut ähm.", "Gut.")]
    public void Apply(string input, string expected) => Assert.Equal(expected, Replacements.Apply(input,
        ["Netz Skaler = NetScaler", "Netz Skaler Gateway = NetScaler Gateway VPX", @"Baustein Gruß = Viele Grüße\nAlex", "ähm =", "ohne Gleichheitszeichen"]));

    [Fact]
    public void SpecialCharacters_AreTakenLiterally() =>
        Assert.Equal("Preis: $1 (netto)", Replacements.Apply("Preis: Betrag (netto)", ["Betrag = $1", "a.*b = nie", "( = nie"]));

    [Fact]
    public void EmptyList_ChangesNothing() => Assert.Equal("a  b", Replacements.Apply("a  b", []));
}

public class AppStyleTests
{
    private static readonly string[] Rules = ["outlook = E-Mail", "Notepad.exe = ticket", "falsch = gibt es nicht"];

    [Theory]
    [InlineData("OUTLOOK", DictationStyles.Mail)]
    [InlineData("notepad", DictationStyles.Ticket)]
    [InlineData("falsch", null)]
    [InlineData("winword", null)]
    [InlineData(null, null)]
    public void Find(string? process, string? expected) => Assert.Equal(expected, AppStyles.Find(Rules, process));

    [Fact]
    public void Format_CanBeReadAgain()
    {
        foreach (var style in DictationStyles.All)
        {
            Assert.True(AppStyles.TryParse(AppStyles.Format("app", style), out var process, out var parsed));
            Assert.Equal(("app", style), (process, parsed));
        }
    }

    [Fact]
    public void WithStyle_LeavesTheSettingsAlone()
    {
        var settings = new PostProcessSettings { Style = DictationStyles.Normal, ClaudeModel = "x" };
        var copy = settings.WithStyle(DictationStyles.Mail);
        Assert.Equal((DictationStyles.Mail, "x"), (copy.Style, copy.ClaudeModel));
        Assert.Equal(DictationStyles.Normal, settings.Style);
    }
}

public class CallDetectorTests
{
    private static string? Find(string name, long stopped, params string[] running) => CallDetector.FindCall(
        [new CallDetector.MicrophoneUse(name, 1, stopped)], new OpenModeSettings().CallApps, app => running.Contains(app, StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void Teams_InACall() => Assert.NotNull(Find("MSTeams_8wekyb3d8bbwe", 0, "ms-teams"));

    [Fact]
    public void Zoom_InACall() => Assert.NotNull(Find("C:#Program Files#Zoom#bin#Zoom.exe", 0, "zoom"));

    [Fact]
    public void Teams_OpenButNotInACall() => Assert.Null(Find("MSTeams_8wekyb3d8bbwe", 5, "ms-teams"));

    [Fact]
    public void LeftOverEntryAfterACrash() => Assert.Null(Find("MSTeams_8wekyb3d8bbwe", 0));

    [Fact]
    public void OtherProgramsAndTalkDropItself()
    {
        Assert.Null(Find("C:#Tools#TalkDrop.exe", 0, "TalkDrop", "ms-teams"));
        Assert.Null(Find("Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe", 0, "ms-teams"));
    }
}

public sealed class ConfigFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("talkdrop-test").FullName;

    private string ConfigPath => Path.Combine(_folder, "config.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void BrokenFile_FallsBackToTheLastGoodOne()
    {
        ConfigStore.Save(new AppConfig { Hotkey = "Ctrl+F9" }, ConfigPath);
        ConfigStore.Save(new AppConfig { Hotkey = "Ctrl+F10" }, ConfigPath);
        File.WriteAllText(ConfigPath, "{ \"hotkey\": ");

        Assert.Equal("Ctrl+F9", ConfigStore.Load(ConfigPath).Hotkey);
        Assert.NotNull(ConfigStore.LoadProblem);
        Assert.Equal("{ \"hotkey\": ", File.ReadAllText(Path.Combine(_folder, "config.broken.json")));

        Assert.Equal("Ctrl+F9", ConfigStore.Load(ConfigPath).Hotkey); // repaired for the next start
        Assert.Null(ConfigStore.LoadProblem);
    }

    [Fact]
    public void BrokenFileWithoutBackup_StartsWithDefaults()
    {
        File.WriteAllText(ConfigPath, "broken");
        Assert.Equal(new AppConfig().Hotkey, ConfigStore.Load(ConfigPath).Hotkey);
        Assert.NotNull(ConfigStore.LoadProblem);
    }

    [Fact]
    public void MissingSections_AreFilledIn()
    {
        File.WriteAllText(ConfigPath, """{ "ui": null, "openMode": { "callApps": null }, "postProcess": null, "replacements": null }""");
        var config = ConfigStore.Load(ConfigPath);
        Assert.NotNull(config.Ui);
        Assert.NotNull(config.OpenMode.CallApps);
        Assert.NotNull(config.PostProcess.AppStyles);
        Assert.NotNull(config.Replacements);
        Assert.Null(ConfigStore.LoadProblem);
    }

    [Theory]
    [InlineData("""{ "name": "some-package", "version": "1.0" }""")]
    [InlineData("[1, 2]")]
    public void Import_RejectsOtherJsonFiles(string json)
    {
        File.WriteAllText(ConfigPath, json);
        Assert.Throws<InvalidOperationException>(() => ConfigStore.ImportFrom(ConfigPath));
    }

    [Fact]
    public void NewSettings_SurviveSaving()
    {
        var config = new AppConfig { Replacements = ["a = b"] };
        config.PostProcess.AppStyles = ["outlook = E-Mail"];
        config.OpenMode.PauseInCalls = false;
        ConfigStore.Save(config, ConfigPath);

        var loaded = ConfigStore.Load(ConfigPath);
        Assert.Equal(["a = b"], loaded.Replacements);
        Assert.Equal(["outlook = E-Mail"], loaded.PostProcess.AppStyles);
        Assert.False(loaded.OpenMode.PauseInCalls);
    }
}

public class GeminiAnswerTests
{
    private static string Answer(string reason) =>
        $$"""{ "candidates": [ { "content": { "parts": [ { "text": "Hallo" } ] }, "finishReason": "{{reason}}" } ] }""";

    [Fact]
    public void CompleteAnswer() => Assert.Equal("Hallo", GeminiTranscriber.ExtractText(Answer("STOP")).Trim());

    [Fact]
    public void CutOffAnswer_IsAnError_NotHalfAText() =>
        Assert.ThrowsAny<Exception>(() => GeminiTranscriber.ExtractText(Answer("MAX_TOKENS")));
}
