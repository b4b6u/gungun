using System.Runtime.InteropServices;

namespace Gungun.Interop;

/// <summary>
/// Raw Input and HID entry points for the touchpad edge-slide listener.
/// </summary>
/// <remarks>
/// Raw Input is the only way to see a precision touchpad's own reports: the pointer stack turns
/// them into cursor moves, scrolls and the system's gestures, and nothing public tells you that a
/// finger is on the pad. WM_INPUT hands over the HID report untouched, which is what the edge
/// gesture is read from.
///
/// The HID layouts below are transcribed from hidpi.h. The axis ranges are not read through a typed
/// HIDP_VALUE_CAPS: that structure's layout differs between Windows builds, so its bytes are decoded by
/// <see cref="Services.Hardware.HidValueCaps"/> instead.
/// </remarks>
internal static class RawInputNative
{
    // ---- Window messages -----------------------------------------------------------------
    internal const int WM_INPUT = 0x00FF;
    internal const int WM_INPUT_DEVICE_CHANGE = 0x00FE;

    internal const int WM_QUIT = 0x0012;
    internal const int WM_DESTROY = 0x0002;

    // ---- Raw input registration flags ----------------------------------------------------
    /// <summary>Deliver input even when the window is not in the foreground - the whole point.</summary>
    internal const uint RIDEV_INPUTSINK = 0x00000100;

    /// <summary>
    /// The style a sink window is created with. A raw input sink must be a real top-level window:
    /// a message-only window registers successfully and then never receives a single WM_INPUT,
    /// which is exactly the failure that made this feature look armed but deaf.
    /// </summary>
    internal const uint WS_POPUP = 0x80000000;

    /// <summary>Keeps the sink out of the taskbar and out of Alt+Tab.</summary>
    internal const uint WS_EX_TOOLWINDOW = 0x00000080;

    /// <summary>The sink never takes focus; it exists to receive, not to be used.</summary>
    internal const uint WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>Keep receiving device change notifications.</summary>
    internal const uint RIDEV_DEVNOTIFY = 0x00002000;

    /// <summary>Takes the usage back out of the registration - what "off" uses.</summary>
    internal const uint RIDEV_REMOVE = 0x00000001;

    internal const uint RID_INPUT = 0x10000003;
    internal const uint RIDI_DEVICENAME = 0x20000007;
    internal const uint RIDI_DEVICEINFO = 0x2000000B;

    internal const uint RIM_TYPEMOUSE = 0;
    internal const uint RIM_TYPEKEYBOARD = 1;
    internal const uint RIM_TYPEHID = 2;

    // ---- HID usages ----------------------------------------------------------------------
    internal const ushort HID_USAGE_PAGE_DIGITIZER = 0x0D;
    internal const ushort HID_USAGE_PAGE_GENERIC_DESKTOP = 0x01;

    /// <summary>Usage 0x05 on the digitizer page is a Touch Pad collection.</summary>
    internal const ushort HID_USAGE_DIGITIZER_TOUCH_PAD = 0x05;

    /// <summary>Usage 0x06 on the generic desktop page is a Keyboard.</summary>
    internal const ushort HID_USAGE_GENERIC_KEYBOARD = 0x06;

    /// <summary>Contact identifier, the X/Y axes, tip switch and the pad's own contact count.</summary>
    internal const ushort HID_USAGE_CONTACT_ID = 0x51;

    internal const ushort HID_USAGE_X = 0x30;
    internal const ushort HID_USAGE_Y = 0x31;

    /// <summary>Tip Switch: 1 while the finger is on the pad at this contact.</summary>
    internal const ushort HID_USAGE_TIP_SWITCH = 0x42;

    /// <summary>In Range: 1 while the pad is tracking this contact at all.</summary>
    internal const ushort HID_USAGE_IN_RANGE = 0x32;

    /// <summary>Contact Count: how many fingers the pad is tracking in this report.</summary>
    internal const ushort HID_USAGE_CONTACT_COUNT = 0x54;

    internal const int HIDP_STATUS_SUCCESS = unchecked((int)0x00110000);

    internal const int HIDP_INPUT = 0;

    // ---- Structures ----------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    internal struct RAWINPUTDEVICE
    {
        internal ushort UsagePage;
        internal ushort Usage;
        internal uint Flags;
        internal IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RAWINPUTHEADER
    {
        internal uint Type;
        internal uint Size;
        internal IntPtr Device;
        internal IntPtr WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RAWHIDHEADER
    {
        internal uint SizeHid;
        internal uint Count;

        // bRawData follows; the report is read from the byte after this header.
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RAWINPUTDEVICELIST
    {
        internal IntPtr Device;
        internal uint Type;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RID_DEVICE_INFO_HID
    {
        internal uint VendorId;
        internal uint ProductId;
        internal uint VersionNumber;
        internal ushort UsagePage;
        internal ushort Usage;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct HIDP_CAPS
    {
        internal ushort Usage;
        internal ushort UsagePage;
        internal ushort InputReportByteLength;
        internal ushort OutputReportByteLength;
        internal ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        internal ushort[] Reserved;
        internal ushort NumberLinkCollectionNodes;
        internal ushort NumberInputButtonCaps;
        internal ushort NumberInputValueCaps;
        internal ushort NumberInputDataIndices;
        internal ushort NumberOutputButtonCaps;
        internal ushort NumberOutputValueCaps;
        internal ushort NumberOutputDataIndices;
        internal ushort NumberFeatureButtonCaps;
        internal ushort NumberFeatureValueCaps;
        internal ushort NumberFeatureDataIndices;
    }

    // ---- Window class --------------------------------------------------------------------

    internal delegate IntPtr WndProcDelegate(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WNDCLASSEX
    {
        internal uint Size;
        internal uint Style;
        internal WndProcDelegate WndProc;
        internal int ClsExtra;
        internal int WndExtra;
        internal IntPtr Instance;
        internal IntPtr Icon;
        internal IntPtr Cursor;
        internal IntPtr Background;
        internal string? MenuName;
        internal string ClassName;
        internal IntPtr SmallIcon;
    }

    // ---- raw input ----------------------------------------------------------------------
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterRawInputDevices(
        RAWINPUTDEVICE[] devices,
        uint count,
        uint size);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint GetRawInputData(
        IntPtr rawInput,
        uint command,
        IntPtr data,
        ref uint size,
        uint headerSize);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint GetRawInputDeviceList(
        [Out] RAWINPUTDEVICELIST[]? devices,
        ref uint count,
        uint size);

    // CharSet.Unicode matters: without it the import resolves to the A entry point, which hands
    // back an ANSI device path that then cannot be opened.
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint GetRawInputDeviceInfo(
        IntPtr device,
        uint command,
        IntPtr data,
        ref uint size);

    // ---- hid.dll ------------------------------------------------------------------------
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool HidD_GetPreparsedData(IntPtr device, out IntPtr preparsedData);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll")]
    internal static extern int HidP_GetCaps(IntPtr preparsedData, ref HIDP_CAPS caps);

    /// <summary>
    /// Fills a buffer with one HIDP_VALUE_CAPS per input value collection. The buffer is deliberately
    /// untyped: the structure's size differs between Windows builds, so it is decoded by
    /// <see cref="Services.Hardware.HidValueCaps"/> instead of being marshaled.
    /// </summary>
    [DllImport("hid.dll")]
    internal static extern int HidP_GetValueCaps(
        int reportType,
        IntPtr buffer,
        ref ushort length,
        IntPtr preparsedData);

    [DllImport("hid.dll")]
    internal static extern int HidP_GetUsageValue(
        int reportType,
        ushort usagePage,
        ushort linkCollection,
        ushort usage,
        out uint value,
        IntPtr preparsedData,
        IntPtr report,
        uint reportLength);

    // ---- kernel32: device handles -------------------------------------------------------
    internal const uint GENERIC_READ = 0x80000000;
    internal const uint FILE_SHARE_READ = 0x1;
    internal const uint FILE_SHARE_WRITE = 0x2;
    internal const uint OPEN_EXISTING = 3;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr CreateFileW(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseHandle(IntPtr handle);


    // ---- user32: the message-only window ------------------------------------------------
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern ushort RegisterClassEx(ref WNDCLASSEX windowClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterClass(string className, IntPtr instance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr CreateWindowEx(
        uint extendedStyle,
        string className,
        string windowName,
        uint style,
        int x,
        int y,
        int width,
        int height,
        IntPtr parent,
        IntPtr menu,
        IntPtr instance,
        IntPtr param);

    [DllImport("user32.dll")]
    internal static extern IntPtr DefWindowProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyWindow(IntPtr hWnd);
}
