using System.IO.Compression;
using System.Net;
using TalkDrop.Core;
using TalkDrop.Core.Config;
using TalkDrop.Core.Net;

namespace TalkDrop.Engines.Npu;

/// <summary>
/// Locates, downloads and unpacks Qualcomm AI Hub precompiled Whisper models (PRECOMPILED_QNN_ONNX).
/// Models live under %LOCALAPPDATA%\TalkDrop\models\npu (or next to the EXE in portable mode).
/// A zip downloaded manually in the browser can simply be dropped into that folder.
/// </summary>
public static class NpuModelStore
{
    public sealed record ModelFiles(string Encoder, string Decoder);

    public sealed record Variant(string Id, string Label, string Size, string Description, string[] Urls);

    private const string AssetBase = "https://qaihub-public-assets.s3.us-west-2.amazonaws.com/qai-hub-models/models";

    // Release v0.48.0 was built with QAIRT 2.42 / ONNX Runtime 1.24.1 – the same QNN runtime we ship.
    public static readonly Variant[] Variants =
    [
        new("base", "Whisper Base", "≈ 300 MB", "am schnellsten, für kurze Diktate",
            [$"{AssetBase}/whisper_base/releases/v0.48.0/whisper_base-precompiled_qnn_onnx-float-qualcomm_snapdragon_x2_elite.zip"]),
        new("small", "Whisper Small", "≈ 950 MB", "empfohlen – guter Kompromiss",
            [$"{AssetBase}/whisper_small/releases/v0.48.0/whisper_small-precompiled_qnn_onnx-float-qualcomm_snapdragon_x2_elite.zip"]),
        new("turbo", "Whisper Large-V3-Turbo", "≈ 1,6–3 GB", "beste Qualität für Deutsch und Fachbegriffe",
            [$"{AssetBase}/whisper_large_v3_turbo/releases/v0.48.0/whisper_large_v3_turbo-precompiled_qnn_onnx-float-qualcomm_snapdragon_x2_elite.zip"]),
    ];

    public static Variant GetVariant(string? id) =>
        Variants.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Variants[1];

    public static string ResolveRoot(NpuSettings settings) =>
        Path.IsPathRooted(settings.ModelDir) ? settings.ModelDir : Path.Combine(AppPaths.BaseDir, settings.ModelDir);

    /// <summary>Folder of the selected model variant, e.g. %LOCALAPPDATA%\TalkDrop\models\npu\small.</summary>
    public static string ResolveDirectory(NpuSettings settings) =>
        Path.Combine(ResolveRoot(settings), GetVariant(settings.ModelVariant).Id);

    public static ModelFiles? Find(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        var found = Search(directory);
        if (found is not null)
        {
            return found;
        }

        foreach (var zip in Directory.EnumerateFiles(directory, "*.zip"))
        {
            Log.Info($"Extracting manually provided model archive {zip}");
            ZipFile.ExtractToDirectory(zip, directory, overwriteFiles: true);
            found = Search(directory);
            if (found is not null)
            {
                File.Delete(zip);
                return found;
            }
        }

        return null;
    }

    private static ModelFiles? Search(string directory)
    {
        var onnx = Directory.EnumerateFiles(directory, "*.onnx", SearchOption.AllDirectories).ToList();
        var encoder = onnx.FirstOrDefault(f => Path.GetFileName(f).Contains("encoder", StringComparison.OrdinalIgnoreCase));
        var decoder = onnx.FirstOrDefault(f => Path.GetFileName(f).Contains("decoder", StringComparison.OrdinalIgnoreCase));
        return encoder is not null && decoder is not null ? new ModelFiles(encoder, decoder) : null;
    }

    public static async Task<ModelFiles> DownloadAsync(NpuSettings settings, IProgress<string> progress, CancellationToken ct)
    {
        var directory = ResolveDirectory(settings);
        Directory.CreateDirectory(directory);

        var errors = new List<string>();
        var urls = settings.ModelUrls.Count > 0 ? settings.ModelUrls.ToArray() : GetVariant(settings.ModelVariant).Urls;
        foreach (var url in urls)
        {
            var part = Path.Combine(directory, "download.zip.part");
            try
            {
                progress.Report($"Lade {Path.GetFileName(new Uri(url).LocalPath)} …");
                using var response = await Http.Shared.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
                {
                    errors.Add($"{url}: HTTP {(int)response.StatusCode}");
                    continue;
                }

                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength;

                await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                await using (var target = File.Create(part))
                {
                    var buffer = new byte[1 << 20];
                    long done = 0;
                    var lastReport = DateTime.MinValue;
                    int read;
                    while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                    {
                        await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                        done += read;
                        if (DateTime.UtcNow - lastReport > TimeSpan.FromMilliseconds(500))
                        {
                            lastReport = DateTime.UtcNow;
                            progress.Report(total is > 0
                                ? $"NPU-Modell: {done * 100 / total.Value} % ({done / 1048576} MB)"
                                : $"NPU-Modell: {done / 1048576} MB");
                        }
                    }
                }

                progress.Report("Entpacke NPU-Modell …");
                ZipFile.ExtractToDirectory(part, directory, overwriteFiles: true);
                File.Delete(part);

                var files = Search(directory);
                if (files is not null)
                {
                    Log.Info($"NPU model installed from {url}");
                    return files;
                }

                errors.Add($"{url}: Archiv enthält kein encoder/decoder.onnx");
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException)
            {
                errors.Add($"{url}: {ex.Message}");
                Log.Error($"Model download failed: {url}", ex);
            }
            finally
            {
                if (File.Exists(part))
                {
                    File.Delete(part);
                }
            }
        }

        throw new TranscriptionException("NPU-Modell konnte nicht geladen werden. " + string.Join(" | ", errors));
    }
}
