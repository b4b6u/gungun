using System.Runtime.InteropServices;

namespace Gungun.Interop;

/// <summary>
/// Every native user32/kernel32/dwmapi entry point Gungun relies on. Kept in one place so
/// the interop surface is auditable and every call site can be inspected for marshalling bugs.
/// </summary>
internal static class NativeMethods
{
    // ---- Window long indexes -------------------------------------------------------------
    internal const int GWL_STYLE = -16;
    internal const int GWL_EXSTYLE = -20;

    // ---- Extended window styles ----------------------------------------------------------
    internal const long WS_EX_TOPMOST = 0x00000008L;
    internal const long WS_EX_TOOLWINDOW = 0x00000080L;
    internal const long WS_EX_NOACTIVATE = 0x08000000L;

    // ---- SetWindowPos flags --------------------------------------------------------------
    internal const uint SWP_NOSIZE = 0x0001;
    internal const uint SWP_NOMOVE = 0x0002;
    internal const uint SWP_NOZORDER = 0x0004;
    internal const uint SWP_NOACTIVATE = 0x0010;
    internal const uint SWP_FRAMECHANGED = 0x0020;

    /// <summary>HWND_TOPMOST sentinel for SetWindowPos.</summary>
    internal static readonly IntPtr HWND_TOPMOST = new(-1);

    // ---- Messages ------------------------------------------------------------------------

    /// <summary>WM_APP + 7: the notification-area icon's callback message.</summary>
    internal const int WM_TRAYICON = 0x8000 + 7;
    internal const int WM_ACTIVATE = 0x0006;
    internal const int WM_MOUSEACTIVATE = 0x0021;
    internal const int WM_GETMINMAXINFO = 0x0024;
    internal const int WM_KEYDOWN = 0x0100;
    internal const int WM_KEYUP = 0x0101;
    internal const int WM_SYSKEYDOWN = 0x0104;
    internal const int WM_SYSKEYUP = 0x0105;
    internal const int WM_HOTKEY = 0x0312;
    internal const int WM_DPICHANGED = 0x02E0;
    internal const int WM_NCDESTROY = 0x0082;
    internal const int WM_QUIT = 0x0012;
    internal const int WM_QUERYENDSESSION = 0x0011;
    internal const int WM_ENDSESSION = 0x0016;
    internal const int ENDSESSION_CLOSEAPP = 0x00000001;
    internal const int ENDSESSION_CRITICAL = 0x40000000;
    internal const int WM_DISPLAYCHANGE = 0x007E;
    internal const int WM_SETTINGCHANGE = 0x001A;

    // ---- high contrast -------------------------------------------------------------------
    /// <summary>SPI_GETHIGHCONTRAST: reads the HIGHCONTRAST block without touching WinRT.</summary>
    internal const uint SPI_GETHIGHCONTRAST = 0x0042;

    /// <summary>The one flag in <see cref="HIGHCONTRAST"/> this app cares about.</summary>
    internal const uint HCF_HIGHCONTRASTON = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    internal struct HIGHCONTRAST
    {
        internal uint Size;
        internal uint Flags;
        internal IntPtr DefaultScheme;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SystemParametersInfo(
        uint action,
        uint param,
        ref HIGHCONTRAST value,
        uint winIni);
    internal const int WM_WINDOWPOSCHANGING = 0x0046;

    internal const int WA_INACTIVE = 0;
    internal const int MA_ACTIVATE = 1;
    internal const int MA_NOACTIVATE = 3;

    internal const int VK_ESCAPE = 0x1B;
    internal const uint VK_N = 0x4E;

    // ---- Key state (async keyboard state for shortcut capture) ---------------------------
    internal const int VK_SHIFT = 0x10;
    internal const int VK_CONTROL = 0x11;
    internal const int VK_MENU = 0x12;
    internal const int VK_LSHIFT = 0xA0;
    internal const int VK_RSHIFT = 0xA1;
    internal const int VK_LCONTROL = 0xA2;
    internal const int VK_RCONTROL = 0xA3;
    internal const int VK_LMENU = 0xA4;
    internal const int VK_RMENU = 0xA5;
    internal const int VK_LWIN = 0x5B;
    internal const int VK_RWIN = 0x5C;

    // ---- Hotkey modifiers ----------------------------------------------------------------
    internal const uint MOD_ALT = 0x0001;
    internal const uint MOD_CONTROL = 0x0002;
    internal const uint MOD_SHIFT = 0x0004;
    internal const uint MOD_WIN = 0x0008;
    internal const uint MOD_NOREPEAT = 0x4000;

    // ---- Hooks ---------------------------------------------------------------------------
    internal const int WH_MOUSE_LL = 14;

    /// <summary>The two button messages the pointer probe watches, to know a drag is in flight.</summary>
    internal const int WM_LBUTTONDOWN = 0x0201;

    internal const int WM_LBUTTONUP = 0x0202;

    internal const int WH_KEYBOARD_LL = 13;

    // ---- DWM -----------------------------------------------------------------------------
    internal const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    internal const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    internal const int DWMWCP_ROUND = 2;

    /// <summary>DWMWCP_DONOTROUND: the shell draws its own silhouette, so DWM must not round it.</summary>
    internal const int DWMWCP_DONOTROUND = 1;

    /// <summary>Windows 11 draws a 1 px system border around every top-level window.</summary>
    internal const int DWMWA_BORDER_COLOR = 34;

    /// <summary>DWMWA_COLOR_NONE: tells DWM not to draw the border at all.</summary>
    internal const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);

    // ---- Transparent window --------------------------------------------------------------

    /// <summary>GWL_STYLE bits the shell strips, so Win32 draws no frame of its own.</summary>
    internal const long WS_BORDER = 0x00800000L;
    internal const long WS_DLGFRAME = 0x00400000L;
    internal const long WS_THICKFRAME = 0x00040000L;

    /// <summary>WS_EX_WINDOWEDGE: a raised edge around the window; the silhouette replaces it.</summary>
    internal const long WS_EX_WINDOWEDGE = 0x00000100L;

    /// <summary>WS_EX_NOREDIRECTIONBITMAP: composite from the DComp tree, not a GDI bitmap.</summary>
    internal const long WS_EX_NOREDIRECTIONBITMAP = 0x00200000L;

    /// <summary>The class background brush, and the stock object that paints nothing.</summary>
    internal const int GCLP_HBRBACKGROUND = -10;
    internal const int NULL_BRUSH = 5;

    /// <summary>GDI repaints the class brush before every paint; the shell answers this itself.</summary>
    internal const int WM_ERASEBKGND = 0x0014;

    internal const int SW_HIDE = 0;

    // ---- Hit testing -------------------------------------------------------------------

    internal const uint WM_NCHITTEST = 0x0084;

    /// <summary>HTTRANSPARENT: the point belongs to the window underneath.</summary>
    internal static readonly IntPtr HTTRANSPARENT = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    internal delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    internal delegate IntPtr SubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam,
        IntPtr uIdSubclass,
        IntPtr dwRefData);

    // ---- user32: extended styles ---------------------------------------------------------
    /// <summary>Plays a system notification sound (0 = the default alert).</summary>
    [DllImport("user32.dll")]
    internal static extern bool MessageBeep(uint uType);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    internal static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    internal static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong) =>
        IntPtr.Size == 8
            ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong)
            : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr hWnd);

    /// <summary>Shows a window without making it active - the only safe way back from fullscreen.</summary>
    internal const int SW_SHOWNOACTIVATE = 4;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    /// <summary>MDT_EFFECTIVE_DPI: the scale the user actually sees, not the raw panel DPI.</summary>
    internal const int MDT_EFFECTIVE_DPI = 0;

    /// <summary>
    /// A monitor's own scale, readable without moving a window onto it - which is what a handoff
    /// needs, since reading it after the move is exactly the bug.
    /// </summary>
    [DllImport("shcore.dll")]
    internal static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    // ---- user32: displays -----------------------------------------------------------------
    internal delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);

    internal const int MONITOR_DEFAULTTONEAREST = 2;

    /// <summary>The primary display, for anything that has no window to measure from.</summary>
    internal const int MONITOR_DEFAULTTOPRIMARY = 1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);

    [DllImport("user32.dll")]
    internal static extern IntPtr MonitorFromPoint(POINT point, int flags);

    [DllImport("user32.dll")]
    internal static extern IntPtr MonitorFromRect(ref RECT rect, int flags);

    [StructLayout(LayoutKind.Sequential)]
    internal struct MONITORINFO
    {
        internal int cbSize;
        internal RECT rcMonitor;
        internal RECT rcWork;
        internal int dwFlags;
    }

    internal const int MONITORINFOF_PRIMARY = 1;

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    // ---- user32: hotkeys -----------------------------------------------------------------
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int nVirtKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // ---- user32: hooks -------------------------------------------------------------------
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    internal static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    // ---- user32: hook thread message loop ------------------------------------------------
    // int, not bool: GetMessage returns -1 on error and 0 on WM_QUIT, and collapsing them hides a
    // dead message loop. BOOL is an int, so there is no marshalling attribute on the return.
    [DllImport("user32.dll")]
    internal static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    internal static extern IntPtr DispatchMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    internal static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr GetModuleHandle(string? lpModuleName);

    // ---- comctl32: window subclassing ----------------------------------------------------
    [DllImport("comctl32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, IntPtr uIdSubclass, IntPtr dwRefData);

    [DllImport("comctl32.dll")]
    internal static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    [DllImport("comctl32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, IntPtr uIdSubclass);

    // ---- user32/gdi32: per-pixel transparency --------------------------------------------
    [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW", SetLastError = true)]
    internal static extern IntPtr SetClassLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr GetStockObject(int i);

    internal delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumChildWindows(IntPtr hWndParent, EnumChildProc lpEnumFunc, IntPtr lParam);

    // ---- dwmapi --------------------------------------------------------------------------
    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int pvAttribute, int cbAttribute);

    [StructLayout(LayoutKind.Sequential)]
    internal struct MARGINS
    {
        internal int cxLeftWidth;
        internal int cxRightWidth;
        internal int cyTopHeight;
        internal int cyBottomHeight;
    }

    /// <summary>-1 on every side extends the frame (glass) into the whole client area.</summary>
    [DllImport("dwmapi.dll")]
    internal static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

    /// <summary>
    /// The WINDOWPOS block handed to WM_WINDOWPOSCHANGING. Layout matters: two pointer-sized
    /// handles followed by four 32-bit values and the flags word.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct WINDOWPOS
    {
        internal IntPtr hwnd;
        internal IntPtr hwndInsertAfter;
        internal int x;
        internal int y;
        internal int cx;
        internal int cy;
        internal uint flags;
    }
}
