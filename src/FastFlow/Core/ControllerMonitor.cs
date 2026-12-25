using static FastFlow.Native.NativeMethods;

namespace FastFlow.Core;

/// <summary>
/// Notices when a game controller is connected or disconnected. Xbox-compatible controllers are looked up through XInput, everything
/// else (PlayStation, generic gamepads) among the HID devices. Polls on the UI thread, which works the same for USB,
/// Bluetooth and wireless dongles that stay plugged in while the controller is off.
/// </summary>
internal sealed class ControllerMonitor : IDisposable
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1500 };
    private readonly ControllerTracker _tracker = new();
    private bool _xinputAvailable = true;

    public ControllerMonitor() => _timer.Tick += (_, _) => Poll();

    /// <summary>A controller was connected while no other one was in use.</summary>
    public event Action? Connected;

    /// <summary>The last controller in use has been gone for about 10 seconds.</summary>
    public event Action? Disconnected;

    /// <summary>Starts or stops watching. A controller that is already connected when it starts doesn't count.</summary>
    public bool Enabled
    {
        get => _timer.Enabled;
        set
        {
            if (_timer.Enabled == value)
                return;
            _tracker.Reset();
            _timer.Enabled = value;
            if (value)
                Poll();
        }
    }

    private void Poll()
    {
        switch (_tracker.Update(GetConnected()))
        {
            case ControllerChange.Connected:
                Connected?.Invoke();
                break;
            case ControllerChange.Disconnected:
                Disconnected?.Invoke();
                break;
        }
    }

    /// <summary>Ids of the connected controllers; all XInput ones share <see cref="ControllerTracker.XInputId"/>.</summary>
    public HashSet<string> GetConnected()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_xinputAvailable)
        {
            try
            {
                for (uint slot = 0; slot < 4; slot++)
                {
                    if (XInputGetState(slot, out _) == 0)
                    {
                        result.Add(ControllerTracker.XInputId);
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                _xinputAvailable = false;
                FileLog.Error("XInput is not available", ex);
            }
        }

        foreach (var name in GetHidGamepads())
        {
            // "IG_" marks the HID side of an XInput controller. It can stay listed while the controller is off.
            if (!_xinputAvailable || !name.Contains("IG_", StringComparison.OrdinalIgnoreCase))
                result.Add(name);
        }
        return result;
    }

    private static IEnumerable<string> GetHidGamepads()
    {
        var size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<RAWINPUTDEVICELIST>();
        uint count = 0;
        if (GetRawInputDeviceList(null, ref count, size) != 0 || count == 0)
            yield break;
        var devices = new RAWINPUTDEVICELIST[count];
        var found = GetRawInputDeviceList(devices, ref count, size);
        if (found == uint.MaxValue)
            yield break; // the list grew in between; the next poll gets it

        for (var i = 0; i < found; i++)
        {
            if (devices[i].dwType != RIM_TYPEHID)
                continue;

            // RID_DEVICE_INFO: size, type, then vendor, product, version (4 bytes each), usage page and usage (2 each).
            var info = new byte[32];
            info[0] = (byte)info.Length;
            var length = (uint)info.Length;
            if (GetRawInputDeviceInfo(devices[i].hDevice, RIDI_DEVICEINFO, info, ref length) is 0 or uint.MaxValue)
                continue;
            var usagePage = BitConverter.ToUInt16(info, 20);
            var usage = BitConverter.ToUInt16(info, 22);
            if (usagePage != 1 || usage is not (4 or 5)) // generic desktop: joystick or gamepad
                continue;

            var name = new char[512];
            length = (uint)name.Length;
            var chars = GetRawInputDeviceInfo(devices[i].hDevice, RIDI_DEVICENAME, name, ref length);
            if (chars is not (0 or uint.MaxValue))
                yield return new string(name, 0, (int)Math.Min(chars, length)).TrimEnd('\0');
        }
    }

    public void Dispose() => _timer.Dispose();
}

internal enum ControllerChange
{
    None,
    Connected,
    Disconnected,
}

/// <summary>Decides from successive lists of connected controllers when one has newly been connected or has gone.</summary>
internal sealed class ControllerTracker
{
    public const string XInputId = "XInput";

    /// <summary>
    /// A controller has to be missing for this many polls (about 10 seconds) to count as disconnected, so that a
    /// wireless dropout in the middle of a game doesn't close and reopen everything.
    /// </summary>
    private const int PollsUntilGone = 7;

    /// <summary>Known controllers, with the number of polls each has been missing.</summary>
    private readonly Dictionary<string, int> _known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// HID gamepads that were there from the start. Some keyboards and virtual drivers permanently present themselves
    /// as one, so these don't stop a real controller from being noticed.
    /// </summary>
    private readonly HashSet<string> _alwaysThere = new(StringComparer.OrdinalIgnoreCase);

    private bool _started;

    public void Reset()
    {
        _known.Clear();
        _alwaysThere.Clear();
        _started = false;
    }

    /// <returns>
    /// Connected when a controller arrived and none was in use before, Disconnected when none is in use any more. (Steam and DS4Windows can add a virtual
    /// controller next to the real one; that must not count as a second connection.)
    /// </returns>
    public ControllerChange Update(IReadOnlySet<string> present)
    {
        bool InUse() => _known.Keys.Any(id => !_alwaysThere.Contains(id));
        var wasInUse = InUse();
        foreach (var id in _known.Keys.Where(id => !present.Contains(id)).ToList())
        {
            if (++_known[id] < PollsUntilGone)
                continue;
            _known.Remove(id);
            _alwaysThere.Remove(id);
        }

        var inUse = InUse();
        var arrived = present.Any(id => !_known.ContainsKey(id));
        foreach (var id in present)
            _known[id] = 0;

        if (_started)
        {
            return inUse ? ControllerChange.None
                : arrived ? ControllerChange.Connected
                : wasInUse ? ControllerChange.Disconnected
                : ControllerChange.None;
        }
        _started = true;
        _alwaysThere.UnionWith(present.Where(id => id != XInputId));
        return ControllerChange.None;
    }
}
