using System.Diagnostics;
using Microsoft.Win32;

namespace FastFlow.Core;

/// <summary>Opens Steam in Big Picture Mode, starting Steam first if it isn't running, and exits Steam again.</summary>
internal static class SteamBigPicture
{
    private const string Url = "steam://open/bigpicture";
    private const string SteamKey = @"Software\Valve\Steam";
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);
    private const int MaxAttempts = 5;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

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

    /// <summary>
    /// Like <see cref="Open"/>, and makes sure Steam really starts: one that is still shutting down can swallow the
    /// request, so it is sent again every second until Steam runs (which normally shows within a fraction of a second).
    /// </summary>
    public static async Task<bool> OpenAndConfirmAsync(Action<string> log)
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            if (!Open(log))
                return false;
            var timer = Stopwatch.StartNew();
            while (timer.Elapsed < RetryDelay)
            {
                if (IsSteamRunning())
                    return true;
                await Task.Delay(PollInterval);
            }
        }
        return true; // asked for, but slow to start, e.g. because it is updating itself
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
            await Task.Delay(PollInterval);
        log(IsSteamRunning() ? "  Steam is still open (it may be finishing something)." : "  Steam: closed.");
    }

    /// <summary>
    /// Goes by the process id Steam registers while it runs, not by whether there is a steam.exe: after exiting, an
    /// empty steam.exe can linger for half a minute, which doesn't keep Steam from starting again.
    /// </summary>
    private static bool IsSteamRunning()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SteamKey + @"\ActiveProcess");
        if (key?.GetValue("pid") is not int pid || pid == 0)
            return false;
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false; // left over from a crash
        }
    }
}
