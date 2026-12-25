using System.Diagnostics;
using Microsoft.Win32;

namespace FastFlow.Core;

/// <summary>Opens Steam in Big Picture Mode, starting Steam first if it isn't running.</summary>
internal static class SteamBigPicture
{
    private const string Url = "steam://open/bigpicture";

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
}
