namespace FastFlow.Models;

/// <summary>Options that apply to every workflow run, stored in %APPDATA%\FastFlow\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>Close every open app window on every virtual desktop before a workflow is launched.</summary>
    public bool CloseOtherApps { get; set; } = true;

    /// <summary>
    /// With <see cref="CloseOtherApps"/>: minimize the other apps instead of closing them, and bring back the
    /// windows a workflow used last time, so switching between workflows doesn't relaunch anything.
    /// </summary>
    public bool MinimizeInsteadOfClose { get; set; }

    /// <summary>Global shortcut that switches <see cref="MinimizeInsteadOfClose"/> on and off, e.g. "Ctrl+Alt+M" (empty = none).</summary>
    public string ModeShortcut { get; set; } = "";

    /// <summary>Global shortcut that opens the quick switcher (type a workflow's name, press Enter); empty = none.</summary>
    public string SwitcherShortcut { get; set; } = "Ctrl+Alt+Space";

    /// <summary>
    /// Apps that are left running when <see cref="CloseOtherApps"/> closes everything else,
    /// by executable name (e.g. "MEmu" or "MEmu.exe"; case-insensitive).
    /// </summary>
    public List<string> KeepOpenApps { get; set; } = new();

    /// <summary>Use a matching window that is already open instead of launching a new instance.</summary>
    public bool ReuseOpenWindows { get; set; } = true;

    /// <summary>Open Steam in Big Picture Mode (and <see cref="ControllerApp"/>) when a game controller is connected.</summary>
    public bool OpenOnController { get; set; }

    /// <summary>
    /// App that opens along with Steam when a controller is connected (null = only Steam). Its
    /// <see cref="WindowEntry.State"/> says whether it opens maximized or minimized; the bounds aren't used.
    /// </summary>
    public WindowEntry? ControllerApp { get; set; }

    /// <summary>Name of the colour theme, or "Automatic" to follow the Windows light / dark mode.</summary>
    public string Theme { get; set; } = "Automatic";
}
