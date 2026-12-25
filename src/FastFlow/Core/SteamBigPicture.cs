using System.Diagnostics;
using Microsoft.Win32;

namespace FastFlow.Core;

/// <summary>Opens Steam in Big Picture Mode, starting Steam first if it isn't running, and exits Steam again.</summary>
internal static class SteamBigPicture
{
    private const string Url = "steam://open/bigpicture";
    private const string SteamKey = @"Software\Valve\Steam";
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(30);

    /// <returns>False when Steam isn't installed or could not be started.</returns>
    public static bool Open(Action<string> log)
    {
        // Without Steam, opening the link would make Windows offer to look for an app in the Store.
        using (var key = Registry.ClassesRoot.OpenSubKey(@"steam\shell\open\command"))
        {
            if (key == null)
            {
                log("Steam is not installed, so Big Picture Mode can't be opened.");
                return false;
            }
        }

        try
        {
            Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception ex)
        {
            log($"Could not open Steam Big Picture: {ex.Message}");
            return false;
        }
    }

    /// <summary>Whether a game started from Steam is running now.</summary>
    public static bool IsGameRunning()
    {
        if (!IsSteamRunning())
            return false; // the value can be left over from a crash
        using var key = Registry.CurrentUser.OpenSubKey(SteamKey);
        return key?.GetValue("RunningAppID") is int id && id != 0;
    }

    /// <summary>Exits Steam the way Steam > Exit does, and waits until it is gone.</summary>
    public static async Task CloseAsync(Action<string> log)
    {
        if (!IsSteamRunning())
            return;
        using (var key = Registry.CurrentUser.OpenSubKey(SteamKey))
        {
            if (key?.GetValue("SteamExe") is not string exe)
            {
                log("Could not find Steam to close it.");
                return;
            }
            Process.Start(new ProcessStartInfo(Path.GetFullPath(exe), "-shutdown") { UseShellExecute = true })?.Dispose();
        }

        var timer = Stopwatch.StartNew();
        while (IsSteamRunning() && timer.Elapsed < ExitTimeout)
            await Task.Delay(500);
        log(IsSteamRunning() ? "  Steam is still open (it may be finishing something)." : "  Steam: closed.");
    }

    private static bool IsSteamRunning()
    {
        var processes = Process.GetProcessesByName("steam");
        foreach (var process in processes)
            process.Dispose();
        return processes.Length > 0;
    }
}
