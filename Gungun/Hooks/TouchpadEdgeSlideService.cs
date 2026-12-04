using System.Runtime.InteropServices;
using Gungun.Interop;
using Gungun.Services;
using Gungun.Services.Hardware;

namespace Gungun.Hooks;

/// <summary>
/// Reads the precision touchpad's own HID reports through Raw Input and turns a one-finger slide
/// along the pad's left or right edge into a brightness or volume change.
/// </summary>
/// <remarks>
/// The listener lives on its own thread with a hidden top-level window and registers with
/// RIDEV_INPUTSINK, so it keeps working while Gungun is folded away, hidden, or not the foreground
/// window. Turning the feature off calls <see cref="Stop"/>, which unregisters the devices and
/// destroys the window: no thread, no registration, no CPU.
///
/// Everything that decides whether a touch is a slide lives in <see cref="TouchpadSlideGesture"/>,
/// which knows nothing about Windows; this class is the plumbing - device discovery, report parsing,
/// the typing cooldown, and pushing new levels onto the hardware off the input thread so a slow
/// display never delays a report.
/// </remarks>
internal sealed class TouchpadEdgeSlideService : IDisposable
{
    private const string ClassName = "GungunTouchpadEdgeSlide";

    /// <summary>
    /// No new slide may start for this long after a keystroke: palms rest on the pad while typing.
    /// A slide already under way is left alone - the finger is moving on purpose by then.
    /// </summary>
    private const int KeystrokeCooldownMs = 250;

    /// <summary>
    /// A gap this long between reports means the last touch ended. Pads are supposed to say so with a
    /// zero contact count, but not all of them do, and a gesture carried over would act on a stale
    /// reference point.
    /// </summary>
    private const int StaleTouchMs = 300;

    /// <summary>How often the report counters are written to the log, when there is anything to say.</summary>
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How many quiet heartbeats - a minute - before the log notes that no report has arrived yet.
    /// An untouched pad is silent, so this is a note rather than a fault.
    /// </summary>
    private const int QuietTicksBeforeWarning = 6;

    /// <summary>Ceiling on contact link collections walked per report (a 5-finger pad has 6 nodes).</summary>
    private const int MaxContactCollections = 12;

    private readonly ManualResetEventSlim _started = new(false);
    private readonly Func<TouchpadSlideOptions> _options;
    private readonly HardwareLevelMessenger _messenger;
    private readonly SystemHardwareController _hardware = new();
    private readonly Dictionary<IntPtr, HidDevice> _devices = new();
    private readonly object _devicesGate = new();

    private readonly object _writeGate = new();
    private (HardwareKind Kind, double Level)? _pendingWrite;
    private bool _pumping;

    private Thread? _thread;
    private uint _threadId;
    private IntPtr _window;
    private RawInputNative.WndProcDelegate? _wndProc;
    private IntPtr _reportBuffer;
    private uint _reportBufferSize;

    private TouchpadSlideGesture? _gesture;
    private bool _noContacts = true;
    private bool _levelLoaded;
    private double _level;
    private long _lastKeystroke;

    // Per-touch bookkeeping, used only to say in the log what a gesture did or why it was ignored.
    private long _lastReportAt;
    private bool _suppressed;
    private double _touchStartX;
    private double _touchZone;
    private int _touchReports;
    private int _touchDelta;
    private bool _engagedLogged;

    // Counters for the heartbeat, and the one-time warning when nothing ever arrives.
    private int _reportsSinceHeartbeat;
    private int _touchesSinceHeartbeat;
    private int _slidesSinceHeartbeat;
    private int _reportsEver;
    private bool _warnedQuiet;
    private int _quietTicks;
    private bool _warnedUnknownDevice;

    private bool _warnedShortReport;
    private Timer? _heartbeat;

    private string? _axisSummary;
    private volatile bool _running;
    private volatile bool _available;
    private volatile bool _disposed;
    private volatile string? _error;

    internal TouchpadEdgeSlideService(Func<TouchpadSlideOptions> options, HardwareLevelMessenger messenger)
    {
        _options = options;
        _messenger = messenger;
    }

    /// <summary>True once a HID collection reporting Touch Pad has been found on this machine.</summary>
    internal bool IsPrecisionTouchpadAvailable => _available;

    internal bool IsRunning => _running;

    /// <summary>Why the listener could not start, for the log and the settings notice.</summary>
    internal string? Error => _error;

    /// <summary>
    /// Whether this machine has a precision touchpad, asked without registering for anything.
    /// The settings page uses it to decide whether the switch can be offered at all, which has to
    /// work before the feature is on - the listener is only started once it is.
    /// </summary>
    internal static bool ProbePrecisionTouchpad()
    {
        var entrySize = (uint)Marshal.SizeOf<RawInputNative.RAWINPUTDEVICELIST>();
        uint count = 0;
        // A null list just asks how many devices there are; -1 means the query itself failed.
        if (RawInputNative.GetRawInputDeviceList(null, ref count, entrySize) == uint.MaxValue || count == 0)
        {
            return false;
        }

        var list = new RawInputNative.RAWINPUTDEVICELIST[count];
        var found = RawInputNative.GetRawInputDeviceList(list, ref count, entrySize);
        if (found == uint.MaxValue)
        {
            return false;
        }

        for (var index = 0u; index < found; index++)
        {
            if (list[index].Type != RawInputNative.RIM_TYPEHID)
            {
                continue;
            }

            if (OpenTouchpad(list[index].Device) is { } touchpad)
            {
                CloseDevice(touchpad);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Starts the listener. Idempotent, and safe to call when the machine has no precision touchpad:
    /// registration simply never reports a device and <see cref="IsPrecisionTouchpadAvailable"/>
    /// stays false.
    /// </summary>
    internal void Start()
    {
        if (_disposed || _running)
        {
            return;
        }

        _running = true;
        _error = null;
        _started.Reset();

        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "Gungun touchpad edge slide",
        };

        _thread.Start();
        _started.Wait(TimeSpan.FromSeconds(4));

        if (!_available)
        {
            AppLogger.Log(_error ?? "No precision touchpad found; the edge slide is idle.");
        }
    }

    /// <summary>
    /// Stops the listener and unregisters for raw input, which is what makes "off" cost nothing.
    /// </summary>
    internal void Stop()
    {
        if (!_running)
        {
            return;
        }

        _running = false;

        try
        {
            if (_threadId != 0)
            {
                NativeMethods.PostThreadMessage(_threadId, (uint)RawInputNative.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            }

            _thread?.Join(TimeSpan.FromSeconds(3));
        }
        catch (Exception)
        {
            // A background thread that outlives the join dies with the process.
        }

        _thread = null;
        _gesture = null;
        _noContacts = true;
        _levelLoaded = false;

        _heartbeat?.Dispose();
        _heartbeat = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();
        _disposed = true;
        _hardware.Dispose();
        _started.Dispose();
    }

    // ======================================================================================
    // Thread: message-only window and the report loop
    // ======================================================================================

    private void Run()
    {
        try
        {
            _threadId = NativeMethods.GetCurrentThreadId();
            _window = CreateMessageWindow();
            if (_window == IntPtr.Zero)
            {
                _error = "The raw input window could not be created.";
                return;
            }

            RescanDevices();

            if (!RegisterRawInput())
            {
                return;
            }

            _heartbeat = new Timer(OnHeartbeat, null, HeartbeatInterval, HeartbeatInterval);
            _started.Set();

            while (_running && NativeMethods.GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                NativeMethods.DispatchMessage(ref message);
            }
        }
        catch (Exception ex)
        {
            _error = $"The touchpad listener stopped: {ex.Message}";
            AppLogger.Log("The touchpad listener stopped", ex);
        }
        finally
        {
            _heartbeat?.Dispose();
            _heartbeat = null;

            UnregisterRawInput();
            ReleaseDevices();

            if (_reportBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_reportBuffer);
                _reportBuffer = IntPtr.Zero;
            }

            if (_window != IntPtr.Zero)
            {
                RawInputNative.DestroyWindow(_window);
                _window = IntPtr.Zero;
            }

            _wndProc = null;
            _threadId = 0;
            _running = false;
            _started.Set();
        }
    }

    /// <summary>Logs a condition once per process, so a bad report cannot fill the log.</summary>
    private static void WarnOnce(ref bool seen, string message)
    {
        if (seen)
        {
            return;
        }

        seen = true;
        AppLogger.Log(message);
    }

    private IntPtr CreateMessageWindow()
    {
        var instance = NativeMethods.GetModuleHandle(null);
        _wndProc = WindowProc;

        var windowClass = new RawInputNative.WNDCLASSEX
        {
            Size = (uint)Marshal.SizeOf<RawInputNative.WNDCLASSEX>(),
            Style = 0,
            WndProc = _wndProc,
            Instance = instance,
            ClassName = ClassName,
        };

        if (RawInputNative.RegisterClassEx(ref windowClass) == 0
            && Marshal.GetLastWin32Error() != 1410 /* ERROR_CLASS_ALREADY_EXISTS */)
        {
            return IntPtr.Zero;
        }

        // A hidden top-level popup, not HWND_MESSAGE. RegisterRawInputDevices accepts a message-only
        // window and returns success, and then Windows never posts a single WM_INPUT to it - the
        // listener reported itself armed and stayed deaf forever. A real window that is simply never
        // shown receives the sink reports as documented.
        var window = RawInputNative.CreateWindowEx(
            RawInputNative.WS_EX_TOOLWINDOW | RawInputNative.WS_EX_NOACTIVATE,
            ClassName,
            "Gungun touchpad edge slide",
            RawInputNative.WS_POPUP,
            0,
            0,
            0,
            0,
            IntPtr.Zero,
            IntPtr.Zero,
            instance,
            IntPtr.Zero);

        if (window == IntPtr.Zero)
        {
            AppLogger.Log($"The touchpad message window was refused (error {Marshal.GetLastWin32Error()}).");
        }

        return window;
    }

    private IntPtr WindowProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            switch (message)
            {
                case RawInputNative.WM_INPUT:
                    OnRawInput(lParam);
                    return IntPtr.Zero;

                case RawInputNative.WM_INPUT_DEVICE_CHANGE:
                    // A touchpad was plugged in or removed; the device table has to follow.
                    RescanDevices();
                    return IntPtr.Zero;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("A raw input report could not be read", ex);
        }

        return RawInputNative.DefWindowProc(hWnd, message, wParam, lParam);
    }

    private bool RegisterRawInput()
    {
        var devices = new[]
        {
            new RawInputNative.RAWINPUTDEVICE
            {
                UsagePage = RawInputNative.HID_USAGE_PAGE_DIGITIZER,
                Usage = RawInputNative.HID_USAGE_DIGITIZER_TOUCH_PAD,
                Flags = RawInputNative.RIDEV_INPUTSINK | RawInputNative.RIDEV_DEVNOTIFY,
                Target = _window,
            },
            new RawInputNative.RAWINPUTDEVICE
            {
                // Keystrokes only stamp a timestamp for the cooldown; nothing is logged or stored.
                UsagePage = RawInputNative.HID_USAGE_PAGE_GENERIC_DESKTOP,
                Usage = RawInputNative.HID_USAGE_GENERIC_KEYBOARD,
                Flags = RawInputNative.RIDEV_INPUTSINK,
                Target = _window,
            },
        };

        var registered = RawInputNative.RegisterRawInputDevices(
            devices,
            (uint)devices.Length,
            (uint)Marshal.SizeOf<RawInputNative.RAWINPUTDEVICE>());

        if (registered)
        {
            return true;
        }

        _error = $"Raw Input refused the touchpad registration (error {Marshal.GetLastWin32Error()}).";
        AppLogger.Log(_error);
        return false;
    }

    private static void UnregisterRawInput()
    {
        var devices = new[]
        {
            new RawInputNative.RAWINPUTDEVICE
            {
                UsagePage = RawInputNative.HID_USAGE_PAGE_DIGITIZER,
                Usage = RawInputNative.HID_USAGE_DIGITIZER_TOUCH_PAD,
                Flags = RawInputNative.RIDEV_REMOVE,
            },
            new RawInputNative.RAWINPUTDEVICE
            {
                UsagePage = RawInputNative.HID_USAGE_PAGE_GENERIC_DESKTOP,
                Usage = RawInputNative.HID_USAGE_GENERIC_KEYBOARD,
                Flags = RawInputNative.RIDEV_REMOVE,
            },
        };

        RawInputNative.RegisterRawInputDevices(
            devices,
            (uint)devices.Length,
            (uint)Marshal.SizeOf<RawInputNative.RAWINPUTDEVICE>());
    }

    // ======================================================================================
    // Reports
    // ======================================================================================

    private void OnRawInput(IntPtr rawInput)
    {
        var headerSize = (uint)Marshal.SizeOf<RawInputNative.RAWINPUTHEADER>();

        uint size = 0;
        if (RawInputNative.GetRawInputData(rawInput, RawInputNative.RID_INPUT, IntPtr.Zero, ref size, headerSize) != 0
            || size <= headerSize)
        {
            return;
        }

        EnsureReportBuffer(size);

        if (RawInputNative.GetRawInputData(rawInput, RawInputNative.RID_INPUT, _reportBuffer, ref size, headerSize) != size)
        {
            return;
        }

        var header = Marshal.PtrToStructure<RawInputNative.RAWINPUTHEADER>(_reportBuffer);

        switch (header.Type)
        {
            case RawInputNative.RIM_TYPEKEYBOARD:
                _lastKeystroke = Environment.TickCount64;
                return;

            case RawInputNative.RIM_TYPEHID:
                ReadHidReports(header, _reportBuffer + (int)headerSize, (int)size - (int)headerSize);
                return;
        }
    }

    /// <summary>
    /// Walks the HID reports in one raw-input message. <paramref name="available"/> is the number of
    /// payload bytes Windows actually copied, so a header that claims more than arrived is dropped
    /// rather than read past the buffer.
    /// </summary>
    private void ReadHidReports(RawInputNative.RAWINPUTHEADER header, IntPtr data, int available)
    {
        HidDevice? device;
        lock (_devicesGate)
        {
            _devices.TryGetValue(header.Device, out device);
        }

        if (device is null)
        {
            // Raw input we asked for, from a handle the device table does not know. Worth saying once:
            // it means reports are arriving but are not being matched to a touchpad.
            if (!_warnedUnknownDevice)
            {
                _warnedUnknownDevice = true;
                AppLogger.Log($"Raw input arrived from an unlisted HID device (handle 0x{header.Device.ToInt64():X}); it was skipped.");
            }

            return;
        }

        var hidHeaderSize = Marshal.SizeOf<RawInputNative.RAWHIDHEADER>();
        if (available < hidHeaderSize)
        {
            WarnOnce(ref _warnedShortReport, "A HID report was shorter than its header; it was skipped.");
            return;
        }

        var hid = Marshal.PtrToStructure<RawInputNative.RAWHIDHEADER>(data);
        var reportStart = data + hidHeaderSize;

        // A device that reports a size of zero, or a count larger than the message carries, would
        // otherwise walk off the end of the buffer: every read here is unmanaged.
        var needed = (long)hidHeaderSize + ((long)hid.Count * hid.SizeHid);
        if (hid.SizeHid == 0 || needed > available)
        {
            WarnOnce(ref _warnedShortReport, "A HID report claimed more bytes than it carried; it was skipped.");
            return;
        }

        for (var index = 0u; index < hid.Count; index++)
        {
            var report = reportStart + (int)(index * hid.SizeHid);

            // The contact count is meaningful even when there is no position to read, so the count
            // and the sample are treated separately: a report with no fingers is how a gesture ends.
            var sampled = HidReportReader.TryRead(report, hid.SizeHid, device.Info, out var x, out var y, out var contacts);

            Interlocked.Increment(ref _reportsSinceHeartbeat);

            // The first report ever is the proof that the sink is wired up. Nothing else in the log
            // separates a deaf listener from a pad that simply has not been touched.
            if (Interlocked.Increment(ref _reportsEver) == 1)
            {
                AppLogger.Log("Raw input is reaching the listener: the first touchpad report has arrived.");
            }

            OnReport(sampled, x, y, contacts);
        }
    }

    /// <summary>
    /// One report's worth of gesture bookkeeping. The contact count drives the lifecycle of a touch;
    /// the position only matters while one is in flight.
    /// </summary>
    private void OnReport(bool sampled, double x, double y, int contacts)
    {
        var now = Environment.TickCount64;

        if (now - Volatile.Read(ref _lastReportAt) > StaleTouchMs)
        {
            EndTouch(sampled || contacts > 0 ? "a gap between reports" : "released");
        }

        Volatile.Write(ref _lastReportAt, now);

        if (contacts <= 0)
        {
            EndTouch("released");
            return;
        }

        if (_noContacts)
        {
            BeginTouch(x);
        }

        if (_suppressed || _gesture is null)
        {
            return;
        }

        if (!sampled)
        {
            // Touches are reported but no coordinates came with them; nothing to follow yet.
            return;
        }

        _touchReports++;
        var update = _gesture.Feed(x, y, contacts);
        if (update is not { } adjustment)
        {
            return;
        }

        if (!_engagedLogged)
        {
            _engagedLogged = true;
            Interlocked.Increment(ref _slidesSinceHeartbeat);
            AppLogger.Log($"Edge slide engaged on the {Describe(_gesture.Side)} edge.");
        }

        _touchDelta += adjustment.PercentDelta;

        if (!_levelLoaded)
        {
            // Where the level actually is right now: the user may have used the volume keys since
            // the last slide, and a stale shadow would make the first move jump.
            _level = adjustment.Kind == HardwareKind.Volume ? _hardware.GetVolume() : _hardware.GetBrightness();
            _levelLoaded = true;
        }

        _level = Math.Clamp(_level + (adjustment.PercentDelta / 100.0), 0, 1);
        QueueWrite(adjustment.Kind, _level);
    }

    /// <summary>A touch began. The settings are read here so a change applies to the next gesture.</summary>
    private void BeginTouch(double x)
    {
        _noContacts = false;
        _suppressed = false;
        _gesture = null;
        _touchStartX = x;
        _touchReports = 0;
        _touchDelta = 0;
        _engagedLogged = false;

        Interlocked.Increment(ref _touchesSinceHeartbeat);

        if (Environment.TickCount64 - Volatile.Read(ref _lastKeystroke) < KeystrokeCooldownMs)
        {
            // Typing: a palm resting on the pad must not move anything. This touch is ignored whole,
            // and a slide that was already under way is untouched by the keystroke.
            _suppressed = true;
            return;
        }

        var options = _options();
        _touchZone = options.ZoneWidth;
        _gesture = new TouchpadSlideGesture(options);
    }

    /// <summary>Ends the current touch, saying in the log what it did.</summary>
    private void EndTouch(string reason)
    {
        var gesture = _gesture;
        _gesture = null;
        _noContacts = true;
        _levelLoaded = false;
        _suppressed = false;

        if (gesture is null)
        {
            return;
        }

        if (_engagedLogged)
        {
            AppLogger.Log(
                $"Edge slide on the {Describe(gesture.Side)} edge changed the level by {_touchDelta}% over {_touchReports} reports.");
        }
        else if (gesture.Cancelled)
        {
            AppLogger.Log($"Edge slide cancelled: a second finger touched the pad ({_touchReports} reports).");
        }
        else if (gesture.Side == SlideSide.None)
        {
            var zone = Math.Round((_touchZone > 0 ? _touchZone : TouchpadSlideOptions.DefaultZoneWidth) * 100);
            AppLogger.Log($"Edge slide ignored: the touch started at x={_touchStartX:F3}, outside the outer {zone}% of the pad.");
        }
        else
        {
            AppLogger.Log(
                $"Edge slide on the {Describe(gesture.Side)} edge never left the deadzone ({_touchReports} reports, reason: {reason}).");
        }
    }

    private static string Describe(SlideSide side) => side switch
    {
        SlideSide.Left => "left",
        SlideSide.Right => "right",
        _ => "no",
    };

    /// <summary>
    /// Writes what the pad has been doing every ten seconds, and complains once if nothing has ever
    /// arrived: silent reports and a broken gesture look identical from the outside otherwise.
    /// </summary>
    private void OnHeartbeat(object? state)
    {
        var reports = Interlocked.Exchange(ref _reportsSinceHeartbeat, 0);
        var touches = Interlocked.Exchange(ref _touchesSinceHeartbeat, 0);
        var slides = Interlocked.Exchange(ref _slidesSinceHeartbeat, 0);

        if (reports > 0)
        {
            AppLogger.Log($"Touchpad: {reports} reports in the last ten seconds, {touches} touches, {slides} slides.");
            return;
        }

        // An untouched pad is silent too, so the warning waits a minute of quiet before it appears.
        _quietTicks = Volatile.Read(ref _reportsEver) == 0 ? _quietTicks + 1 : 0;

        if (_quietTicks >= QuietTicksBeforeWarning && !_warnedQuiet)
        {
            _warnedQuiet = true;

            // Not a fault on its own: a pad reports only while it is being touched, so a minute of
            // silence is what an idle pad looks like. The audit read this line as "the pad is not
            // reaching the app" when all it knew was that nobody had touched the pad yet.
            AppLogger.Log(
                "No touchpad report has arrived yet. A pad reports only while it is touched, so this is expected until the first slide; if a slide does nothing, this pad's reports are not reaching the app.");
        }
    }

    private void EnsureReportBuffer(uint size)
    {
        if (_reportBuffer != IntPtr.Zero && _reportBufferSize >= size)
        {
            return;
        }

        if (_reportBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_reportBuffer);
        }

        _reportBufferSize = Math.Max(size, 4096);
        _reportBuffer = Marshal.AllocHGlobal((int)_reportBufferSize);
    }

    // ======================================================================================
    // Hardware writes: coalesced, off the input thread
    // ======================================================================================

    /// <summary>
    /// Parks the newest level and makes sure one writer is running. A DDC/CI brightness change can
    /// take tens of milliseconds, which is far too long to spend on the thread that is reading the
    /// pad, so intermediate levels are skipped and only the newest is applied.
    /// </summary>
    private void QueueWrite(HardwareKind kind, double level)
    {
        lock (_writeGate)
        {
            _pendingWrite = (kind, level);
            if (_pumping)
            {
                return;
            }

            _pumping = true;
        }

        ThreadPool.QueueUserWorkItem(_ => PumpWrites());
    }

    private void PumpWrites()
    {
        while (true)
        {
            (HardwareKind Kind, double Level) next;

            lock (_writeGate)
            {
                if (_pendingWrite is null)
                {
                    _pumping = false;
                    return;
                }

                next = _pendingWrite.Value;
                _pendingWrite = null;
            }

            if (_disposed)
            {
                lock (_writeGate)
                {
                    _pumping = false;
                }

                return;
            }

            var applied = next.Kind == HardwareKind.Volume
                ? _hardware.SetVolume(next.Level)
                : _hardware.SetBrightness(next.Level);

            if (applied)
            {
                _messenger.Send(new HardwareLevelChangedMessage(next.Kind, next.Level));
            }
        }
    }

    // ======================================================================================
    // Device discovery
    // ======================================================================================

    /// <summary>
    /// Rebuilds the table of raw-input HID devices that are touch pads, with their preparsed HID
    /// data and axis ranges. Runs on the input thread; also called when a device appears or leaves.
    /// </summary>
    private void RescanDevices()
    {
        ReleaseDevices();

        var entrySize = (uint)Marshal.SizeOf<RawInputNative.RAWINPUTDEVICELIST>();
        uint count = 0;
        // A null list just asks how many devices there are; -1 means the query itself failed.
        if (RawInputNative.GetRawInputDeviceList(null, ref count, entrySize) == uint.MaxValue || count == 0)
        {
            _available = false;
            return;
        }

        var list = new RawInputNative.RAWINPUTDEVICELIST[count];
        var found = RawInputNative.GetRawInputDeviceList(list, ref count, entrySize);
        if (found == uint.MaxValue)
        {
            _available = false;
            return;
        }

        var touchpads = 0;

        for (var index = 0u; index < found; index++)
        {
            if (list[index].Type != RawInputNative.RIM_TYPEHID)
            {
                continue;
            }

            var device = OpenTouchpad(list[index].Device);
            if (device is null)
            {
                continue;
            }

            lock (_devicesGate)
            {
                _devices[list[index].Device] = device;
            }

            touchpads++;

            // A device notification rescans the same pad a moment after startup, so this line is
            // written once per distinct set of ranges rather than once per scan.
            var summary = $"Touchpad edge-slide follows {device.Info.X.UsagePage:X2}/{RawInputNative.HID_USAGE_X} "
                + $"{device.Info.X.LogicalMin}..{device.Info.X.LogicalMax} and "
                + $"{device.Info.Y.UsagePage:X2}/{RawInputNative.HID_USAGE_Y} "
                + $"{device.Info.Y.LogicalMin}..{device.Info.Y.LogicalMax}.";
            if (summary != _axisSummary)
            {
                _axisSummary = summary;
                AppLogger.Log(summary);
            }
        }

        if (touchpads == 0)
        {
            _axisSummary = null;
        }

        _available = touchpads > 0;
    }

    private static HidDevice? OpenTouchpad(IntPtr rawDevice)
    {
        var path = DevicePath(rawDevice);
        if (path is null)
        {
            return null;
        }

        // No access rights at all. A read handle is refused for the touchpad's collection - the
        // driver owns it - and everything needed here (preparsed data, value collections) is
        // answered for a zero-access handle.
        var handle = RawInputNative.CreateFileW(
            path,
            0,
            RawInputNative.FILE_SHARE_READ | RawInputNative.FILE_SHARE_WRITE,
            IntPtr.Zero,
            RawInputNative.OPEN_EXISTING,
            0,
            IntPtr.Zero);

        if (handle == new IntPtr(-1))
        {
            return null;
        }

        if (!RawInputNative.HidD_GetPreparsedData(handle, out var preparsed))
        {
            RawInputNative.CloseHandle(handle);
            return null;
        }

        var caps = new RawInputNative.HIDP_CAPS { Reserved = new ushort[17] };
        if (RawInputNative.HidP_GetCaps(preparsed, ref caps) != RawInputNative.HIDP_STATUS_SUCCESS
            || caps.UsagePage != RawInputNative.HID_USAGE_PAGE_DIGITIZER
            || caps.Usage != RawInputNative.HID_USAGE_DIGITIZER_TOUCH_PAD)
        {
            RawInputNative.HidD_FreePreparsedData(preparsed);
            RawInputNative.CloseHandle(handle);
            return null;
        }

        if (!TryReadAxisRanges(preparsed, caps.NumberInputValueCaps, out var xRange, out var yRange))
        {
            AppLogger.Log("A touchpad was found but its X/Y ranges could not be read; it is ignored.");
            RawInputNative.HidD_FreePreparsedData(preparsed);
            RawInputNative.CloseHandle(handle);
            return null;
        }

        return new HidDevice
        {
            FileHandle = handle,
            Info = new HidDeviceInfo(
                preparsed,
                xRange,
                yRange,
                (ushort)Math.Clamp(caps.NumberLinkCollectionNodes - 1, 1, MaxContactCollections)),
        };
    }

    private static string? DevicePath(IntPtr rawDevice)
    {
        uint size = 0;
        RawInputNative.GetRawInputDeviceInfo(rawDevice, RawInputNative.RIDI_DEVICENAME, IntPtr.Zero, ref size);

        if (size == 0)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal((int)size * 2);
        try
        {
            return RawInputNative.GetRawInputDeviceInfo(rawDevice, RawInputNative.RIDI_DEVICENAME, buffer, ref size) == size
                ? Marshal.PtrToStringUni(buffer)
                : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private void ReleaseDevices()
    {
        lock (_devicesGate)
        {
            foreach (var device in _devices.Values)
            {
                CloseDevice(device);
            }

            _devices.Clear();
        }

        _available = false;
    }

    private static void CloseDevice(HidDevice device)
    {
        RawInputNative.HidD_FreePreparsedData(device.Info.Preparsed);
        RawInputNative.CloseHandle(device.FileHandle);
    }

    /// <summary>One raw-input HID collection that turned out to be a touch pad.</summary>
    private sealed class HidDevice
    {
        internal IntPtr FileHandle;
        internal HidDeviceInfo Info;
    }

    /// <summary>Reads the pad's X and Y ranges out of its value collections.</summary>
    private static bool TryReadAxisRanges(IntPtr preparsed, ushort valueCapCount, out HidAxisRange x, out HidAxisRange y)
    {
        x = default;
        y = default;

        if (valueCapCount == 0)
        {
            return false;
        }

        // Room to spare: the structure is at most 80 bytes on any build seen so far.
        const int MaxEntrySize = 128;

        var buffer = Marshal.AllocHGlobal(MaxEntrySize * valueCapCount);
        try
        {
            var length = valueCapCount;
            if (RawInputNative.HidP_GetValueCaps(
                    RawInputNative.HIDP_INPUT,
                    buffer,
                    ref length,
                    preparsed) != RawInputNative.HIDP_STATUS_SUCCESS)
            {
                return false;
            }

            var raw = new byte[MaxEntrySize * length];
            Marshal.Copy(buffer, raw, 0, raw.Length);
            return HidValueCaps.TryReadAxes(raw, length, out x, out y);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
