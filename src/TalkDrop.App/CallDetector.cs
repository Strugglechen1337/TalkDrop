using System.Diagnostics;
using Microsoft.Win32;
using TalkDrop.Core;

namespace TalkDrop.App;

/// <summary>
/// Tells whether a meeting app is using the microphone right now. Windows keeps that per app for its
/// privacy page (HKCU, readable without admin rights); a stop time of 0 means "still in use".
/// </summary>
internal static class CallDetector
{
    private const string MicrophoneKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";

    /// <param name="Name">Package name or full path of the program, as Windows stores it.</param>
    internal sealed record MicrophoneUse(string Name, long Started, long Stopped);

    public static bool IsCallActive(IReadOnlyCollection<string> callApps)
    {
        try
        {
            return FindCall(ReadMicrophoneUse(), callApps, IsRunning) is not null;
        }
        catch (Exception ex)
        {
            Log.Warn($"Call detection failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>The call app that holds the microphone, or null.</summary>
    internal static string? FindCall(IEnumerable<MicrophoneUse> uses, IReadOnlyCollection<string> callApps, Func<string, bool> isRunning)
    {
        foreach (var use in uses)
        {
            if (use.Started == 0 || use.Stopped != 0)
            {
                continue;
            }

            // Packaged: "MSTeams_8wekyb3d8bbwe". Classic: "C:#Program Files#Zoom#bin#Zoom.exe".
            var packaged = !use.Name.Contains('#');
            var name = packaged ? use.Name.Split('_')[0] : Path.GetFileNameWithoutExtension(use.Name[(use.Name.LastIndexOf('#') + 1)..]);
            var app = callApps.FirstOrDefault(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

            // After a crash the entry stays "in use" forever, so the program has to be running as well.
            if (app is not null && (isRunning(name) || (packaged && callApps.Any(isRunning))))
            {
                return app;
            }
        }

        return null;
    }

    private static List<MicrophoneUse> ReadMicrophoneUse()
    {
        var result = new List<MicrophoneUse>();
        using var root = Registry.CurrentUser.OpenSubKey(MicrophoneKey);
        using var classic = root?.OpenSubKey("NonPackaged");
        foreach (var parent in new[] { root, classic })
        {
            foreach (var name in parent?.GetSubKeyNames() ?? [])
            {
                using var key = parent!.OpenSubKey(name);
                if (key?.GetValue("LastUsedTimeStart") is long started && key.GetValue("LastUsedTimeStop") is long stopped)
                {
                    result.Add(new MicrophoneUse(name, started, stopped));
                }
            }
        }

        return result;
    }

    private static bool IsRunning(string name)
    {
        var processes = Process.GetProcessesByName(name);
        foreach (var process in processes)
        {
            process.Dispose();
        }

        return processes.Length > 0;
    }
}
