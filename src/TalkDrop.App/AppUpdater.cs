using System.Diagnostics;
using System.Security.Cryptography;
using TalkDrop.Core;
using TalkDrop.Core.Net;

namespace TalkDrop.App;

/// <summary>
/// Admin-free self-updater for single-file TalkDrop EXEs:
/// downloads the matching release binary, verifies its SHA-256 hash against SHA256SUMS.txt,
/// swaps the running EXE via NTFS rename (no shell scripts required), and restarts.
/// </summary>
internal static class AppUpdater
{
    public const string UpdatedArg = "--updated";

    public static void WaitForPreviousProcess(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == UpdatedArg && int.TryParse(args[i + 1], out var pid))
            {
                try
                {
                    using var old = Process.GetProcessById(pid);
                    old.WaitForExit(10_000);
                }
                catch
                {
                    // Process already exited.
                }

                break;
            }
        }
    }

    public static void CleanupOldFiles()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe))
        {
            return;
        }

        var dir = Path.GetDirectoryName(exe);
        var name = Path.GetFileName(exe);
        if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            foreach (var leftover in Directory.EnumerateFiles(dir, name + ".old*"))
            {
                TryDelete(leftover);
            }

            TryDelete(exe + ".new");
        }
        catch
        {
            // Non-fatal cleanup.
        }
    }

    public static async Task<string> DownloadAndVerifyAsync(
        UpdateRelease release,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(release.DownloadUrl))
        {
            throw new InvalidOperationException($"Kein direkter Download für {release.AssetName} im Release {release.Version} gefunden.");
        }

        if (string.IsNullOrWhiteSpace(release.ChecksumsUrl))
        {
            throw new InvalidOperationException($"Release {release.Version} enthält keine Prüfsummen – Update abgebrochen.");
        }

        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe)
            || !currentExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(currentExe), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Selbst-Update funktioniert nur bei der gepackten TalkDrop.exe.");
        }

        var stagedPath = currentExe + ".new";
        TryDelete(stagedPath);

        try
        {
            progress?.Report($"Lädt v{release.Version} herunter …");
            using (var response = await Http.Shared.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength;

                await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var output = new FileStream(stagedPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                var buffer = new byte[81920];
                long readTotal = 0;
                var lastPct = -1;
                int read;
                while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    readTotal += read;

                    if (total > 0)
                    {
                        var pct = (int)(readTotal * 100 / total.Value);
                        if (pct != lastPct)
                        {
                            lastPct = pct;
                            progress?.Report($"Lädt v{release.Version} herunter … {pct} %");
                        }
                    }
                }
            }

            if (!IsPeExecutable(stagedPath))
            {
                throw new InvalidOperationException("Heruntergeladene Datei ist keine gültige Windows-EXE.");
            }

            progress?.Report("Prüft SHA-256-Prüfsumme …");
            var sums = await Http.Shared.GetStringAsync(release.ChecksumsUrl, ct).ConfigureAwait(false);
            RequireMatchingChecksum(stagedPath, sums, release.AssetName);

            Log.Info($"Downloaded and verified update {release.Version} -> {stagedPath}");
            return stagedPath;
        }
        catch
        {
            TryDelete(stagedPath);
            throw;
        }
    }

    public static void ApplyAndRestart(string stagedPath)
    {
        var currentExe = Environment.ProcessPath
            ?? throw new InvalidOperationException("Pfad der laufenden EXE konnte nicht ermittelt werden.");

        var backupExe = currentExe + ".old";
        if (File.Exists(backupExe))
        {
            try
            {
                File.Delete(backupExe);
            }
            catch
            {
                backupExe = $"{currentExe}.old.{Environment.ProcessId}";
            }
        }

        // Windows/NTFS allows renaming a running EXE while it cannot be overwritten in place.
        File.Move(currentExe, backupExe, overwrite: true);
        try
        {
            File.Move(stagedPath, currentExe, overwrite: false);
        }
        catch
        {
            // Roll back so the user is never left without an EXE.
            if (!File.Exists(currentExe) && File.Exists(backupExe))
            {
                File.Move(backupExe, currentExe, overwrite: false);
            }

            throw;
        }

        Log.Info($"Swapped EXE and launching updated instance: {currentExe}");
        Process.Start(new ProcessStartInfo(currentExe)
        {
            Arguments = $"{UpdatedArg} {Environment.ProcessId}",
            UseShellExecute = false,
        });
    }

    /// <summary>Throws unless the checksum file lists the asset and the hash matches.</summary>
    internal static void RequireMatchingChecksum(string filePath, string sha256Sums, string assetName)
    {
        var expected = UpdateChecker.ParseExpectedSha256(sha256Sums, assetName)
            ?? throw new InvalidOperationException($"Keine Prüfsumme für {assetName} gefunden – Update abgebrochen.");
        if (!VerifySha256(filePath, expected))
        {
            throw new InvalidOperationException("SHA-256-Prüfsumme stimmt nicht überein – Update abgebrochen.");
        }
    }

    internal static bool VerifySha256(string filePath, string expectedHex)
    {
        using var stream = File.OpenRead(filePath);
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        return string.Equals(actual, expectedHex, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPeExecutable(string filePath)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists || info.Length < 1024 * 1024)
        {
            return false;
        }

        Span<byte> header = stackalloc byte[2];
        using var fs = File.OpenRead(filePath);
        return fs.Read(header) == 2 && header[0] == (byte)'M' && header[1] == (byte)'Z';
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
