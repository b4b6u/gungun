using Gungun.Interop;
using Gungun.Localization;

namespace Gungun.Pro.Tray;

internal enum TrayCommand
{
    OpenClips = 1,
    OpenGungun = 2,
    OpenShelf = 4,
    Quit = 3,
}

/// <summary>
/// A notification-area icon, owned by the overlay's window. The shell calls back on the window's
/// message loop - <see cref="Gungun.Windows.WindowMessageRouter"/> forwards it here - so there is no
/// second window, no hidden message pump and nothing to leak when the app exits.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint IconId = 1;

    private readonly IntPtr _hwnd;
    private readonly string _iconPath;
    private readonly string _tooltip;

    private IntPtr _icon;
    private bool _added;
    private bool _disposed;

    internal TrayIcon(IntPtr hwnd, string iconPath, string tooltip)
    {
        _hwnd = hwnd;
        _iconPath = iconPath;
        _tooltip = tooltip;
    }

    /// <summary>A single click, or the keyboard's select gesture on the icon.</summary>
    internal event EventHandler? Opened;

    internal event EventHandler<TrayCommand>? CommandChosen;

    internal bool IsVisible => _added;

    /// <summary>
    /// Adds the icon. An icon file that cannot be loaded is not fatal: the entry is still added with
    /// its tooltip and callback, so Clips stays reachable from the tray even if the asset is missing.
    /// </summary>
    internal bool TryAdd()
    {
        if (_added || _disposed)
        {
            return _added;
        }

        _icon = LoadIconFromFile(_iconPath);

        var data = BuildData(
            TrayNative.NIF_MESSAGE | TrayNative.NIF_TIP | (_icon == IntPtr.Zero ? 0 : TrayNative.NIF_ICON));

        _added = TrayNative.Shell_NotifyIconW(TrayNative.NIM_ADD, ref data);
        return _added;
    }

    /// <summary>Refreshes the tooltip without removing the icon, which is what a shell restart needs.</summary>
    internal void Refresh()
    {
        if (!_added || _disposed)
        {
            return;
        }

        var data = BuildData(
            TrayNative.NIF_TIP | (_icon == IntPtr.Zero ? 0 : TrayNative.NIF_ICON));
        TrayNative.Shell_NotifyIconW(TrayNative.NIM_MODIFY, ref data);
    }

    /// <summary>
    /// Called with the WM_* mouse message the shell packed into lParam. Left click opens the board;
    /// right click raises the shell's own menu, positioned at the cursor.
    /// </summary>
    internal void HandleMouseMessage(int message)
    {
        if (_disposed)
        {
            return;
        }

        switch (message)
        {
            case TrayNative.NIN_SELECT:
            case TrayNative.NIN_KEYSELECT:
            case TrayNative.WM_LBUTTONUP:
            case TrayNative.WM_LBUTTONDBLCLK:
                Opened?.Invoke(this, EventArgs.Empty);
                break;

            case TrayNative.WM_RBUTTONUP:
            case TrayNative.WM_CONTEXTMENU:
                ShowMenu();
                break;
        }
    }

    private void ShowMenu()
    {
        var menu = TrayNative.CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            TrayNative.AppendMenuW(menu, TrayNative.MF_STRING, new IntPtr((int)TrayCommand.OpenClips), Loc.T("tray.open-clips", "Open Clips"));
            TrayNative.AppendMenuW(menu, TrayNative.MF_STRING, new IntPtr((int)TrayCommand.OpenShelf), Loc.T("tray.open-shelf", "Open Shelf"));
            TrayNative.AppendMenuW(menu, TrayNative.MF_STRING, new IntPtr((int)TrayCommand.OpenGungun), Loc.T("tray.open-gungun", "Open Gungun"));
            TrayNative.AppendMenuW(menu, TrayNative.MF_SEPARATOR, IntPtr.Zero, string.Empty);
            TrayNative.AppendMenuW(menu, TrayNative.MF_STRING, new IntPtr((int)TrayCommand.Quit), Loc.T("tray.quit", "Quit"));

            if (!TrayNative.GetCursorPos(out var cursor))
            {
                return;
            }

            // The documented dance: foreground the owner first so the menu closes when the user
            // clicks elsewhere, then post a null message so the shell can release the modal loop.
            TrayNative.SetForegroundWindow(_hwnd);

            var chosen = TrayNative.TrackPopupMenuEx(
                menu,
                TrayNative.TPM_RETURNCMD | TrayNative.TPM_RIGHTBUTTON | TrayNative.TPM_NONOTIFY,
                cursor.X,
                cursor.Y,
                _hwnd,
                IntPtr.Zero);

            TrayNative.PostMessageW(_hwnd, 0x0000, IntPtr.Zero, IntPtr.Zero);

            if (chosen > 0)
            {
                CommandChosen?.Invoke(this, (TrayCommand)chosen);
            }
        }
        finally
        {
            TrayNative.DestroyMenu(menu);
        }
    }

    private TrayNative.NOTIFYICONDATAW BuildData(uint flags) => new()
    {
        cbSize = System.Runtime.InteropServices.Marshal.SizeOf<TrayNative.NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = (uint)NativeMethods.WM_TRAYICON,
        hIcon = _icon,
        szTip = _tooltip,
        szInfo = string.Empty,
        szInfoTitle = string.Empty,
    };

    private static IntPtr LoadIconFromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return IntPtr.Zero;
        }

        var size = TrayNative.GetSystemMetrics(TrayNative.SM_CXSMICON);
        if (size <= 0)
        {
            size = 16;
        }

        return TrayNative.LoadImageW(IntPtr.Zero, path, TrayNative.IMAGE_ICON, size, size, TrayNative.LR_LOADFROMFILE);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_added)
        {
            var data = BuildData(0);
            TrayNative.Shell_NotifyIconW(TrayNative.NIM_DELETE, ref data);
            _added = false;
        }

        if (_icon != IntPtr.Zero)
        {
            TrayNative.DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
    }
}
