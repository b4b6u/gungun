using System.Runtime.InteropServices;
using Gungun.Interop;
using Gungun.Services;
using Microsoft.UI.Dispatching;

namespace Gungun.Hooks;

/// <summary>
/// Captures the next chord while the settings window is waiting for one.
///
/// The overlay is non-activating by design, so it cannot rely on keyboard focus to receive the
/// keys; a low-level keyboard hook (installed only during capture) sees them no matter which
/// window is in front. The hook is removed as soon as a chord is taken or the capture is
/// cancelled, so normal typing is never inspected.
/// </summary>
internal sealed class KeyboardCaptureService : IDisposable
{
    private readonly DispatcherQueue _dispatcher;
    private readonly ManualResetEventSlim _installed = new(false);

    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;
    private NativeMethods.HookProc? _callback;
    private volatile bool _running;
    private volatile bool _capturing;
    private long _lastKeyTicks;
    private int _lastKey;
    private uint _heldModifiers;
    private bool _disposed;

    internal KeyboardCaptureService(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>A key press with the modifier state that was held while it happened.</summary>
    internal sealed record CapturedKey(uint Key, uint Modifiers);

    /// <summary>Raised on the UI thread with the pressed key and its modifiers.</summary>
    internal event EventHandler<CapturedKey>? KeyDown;

    /// <summary>
    /// Whether the hook has already delivered this very press, so the settings window's fallback can
    /// leave it alone. The test is per key rather than "the hook heard something recently": Windows
    /// can stop calling a hook in the middle of a chord, and a hook that saw Ctrl but missed the key
    /// that completes the chord must not keep the window from taking it.
    /// </summary>
    internal bool Heard(uint key)
    {
        var ticks = Interlocked.Read(ref _lastKeyTicks);
        return Volatile.Read(ref _lastKey) == (int)key && Environment.TickCount64 - ticks < 400;
    }

    /// <summary>
    /// Arms capture and says whether a hook is actually listening. False means no chord can arrive,
    /// so the caller can stop pretending the recorder is armed.
    /// </summary>
    internal bool Start()
    {
        _heldModifiers = 0;
        Volatile.Write(ref _lastKey, 0);
        Interlocked.Exchange(ref _lastKeyTicks, 0);
        _capturing = true;

        if (_running)
        {
            return _hook != IntPtr.Zero;
        }

        _running = true;

        // Each capture gets a fresh wait: the gate is set by the installing thread, and a previous
        // capture has already left it set, so without this the wait returns before the new hook is
        // in place and the caller reads a hook that is not there yet.
        _installed.Reset();

        _callback = HookCallback;
        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = "Gungun.KeyCapture",
        };

        _thread.Start();
        var installed = _installed.Wait(TimeSpan.FromSeconds(2)) && _hook != IntPtr.Zero;

        // Capture is silent by design until a chord lands, so without this line an install that
        // never took is indistinguishable from a chord that was never pressed.
        AppLogger.Log(installed
            ? "Shortcut capture hook installed; waiting for a chord."
            : "The shortcut capture hook could not be installed; a chord cannot be recorded.");

        if (!installed)
        {
            // A capture with no hook can never deliver a chord, and leaving _running set would make
            // every later arm return here without starting a thread again - the recorder would look
            // armed for the rest of the session and never hear anything. Stop cleans the thread and
            // clears _running so the next arm really tries again.
            Stop();
        }

        return installed;
    }

    internal void Stop()
    {
        _capturing = false;

        if (!_running)
        {
            return;
        }

        _running = false;

        try
        {
            if (_threadId != 0)
            {
                NativeMethods.PostThreadMessage(_threadId, NativeMethods.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            }

            _thread?.Join(TimeSpan.FromMilliseconds(400));
        }
        catch (Exception)
        {
            // The hook is released on the next successful stop or at process exit.
        }

        _thread = null;
        _threadId = 0;
    }

    private void ThreadMain()
    {
        try
        {
            _threadId = NativeMethods.GetCurrentThreadId();

            _hook = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_KEYBOARD_LL,
                _callback!,
                NativeMethods.GetModuleHandle(null),
                0);

            if (_hook == IntPtr.Zero)
            {
                _installed.Set();
                return;
            }

            _installed.Set();
            AppLogger.Log($"Shortcut capture listening on thread {_threadId}.");

            while (_running && NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessage(ref msg);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("Shortcut capture hook failed", ex);
            _installed.Set();
        }
        finally
        {
            // Said only when the thread ends while the recorder still believes it is listening: a
            // normal finish clears _capturing first, so this line means the capture died on its own.
            if (_capturing)
            {
                AppLogger.Log("The shortcut capture thread stopped while it was still meant to be listening.");
            }

            if (_hook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }

            // However this thread ended - a quit, a failure, or Windows dropping the hook - the
            // service is no longer armed, so the next Start has to build a new thread instead of
            // returning early on a listening flag with nothing behind it.
            _running = false;
            _installed.Set();
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _capturing)
        {
            var message = wParam.ToInt32();

            try
            {
                var info = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
                TrackModifier((int)info.vkCode, message);

                // Key down only: the chord is complete as soon as the non-modifier lands.
                if (message is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN)
                {
                    // Modifiers are resolved here, not on the UI thread: a chord releases
                    // Ctrl/Alt immediately, long before this event is handled.
                    var captured = new CapturedKey(info.vkCode, _heldModifiers | ReadModifiers());
                    Volatile.Write(ref _lastKey, (int)info.vkCode);
                    Interlocked.Exchange(ref _lastKeyTicks, Environment.TickCount64);

                    Gungun.Services.UiThread.Post(_dispatcher, () =>
                    {
                        if (!_disposed && _capturing)
                        {
                            KeyDown?.Invoke(this, captured);
                        }
                    }, "KeyboardCaptureService: captured chord");
                }
            }
            catch (Exception)
            {
                // A malformed hook payload must never break the input chain.
            }
        }

        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    /// <summary>
    /// Follows modifier presses from the hook stream itself. The asynchronous key state is
    /// unreliable for injected chords (it can still read idle while the chord is in flight),
    /// and the hook sees every transition, so the two sources are combined.
    /// </summary>
    private void TrackModifier(int virtualKey, int message)
    {
        var modifier = ModifierFor(virtualKey);
        if (modifier == 0)
        {
            return;
        }

        if (message is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN)
        {
            _heldModifiers |= modifier;
        }
        else if (message is NativeMethods.WM_KEYUP or NativeMethods.WM_SYSKEYUP)
        {
            _heldModifiers &= ~modifier;
        }
    }

    internal static uint ModifierFor(int virtualKey) => virtualKey switch
    {
        NativeMethods.VK_SHIFT or NativeMethods.VK_LSHIFT or NativeMethods.VK_RSHIFT =>
            NativeMethods.MOD_SHIFT,
        NativeMethods.VK_CONTROL or NativeMethods.VK_LCONTROL or NativeMethods.VK_RCONTROL =>
            NativeMethods.MOD_CONTROL,
        NativeMethods.VK_MENU or NativeMethods.VK_LMENU or NativeMethods.VK_RMENU =>
            NativeMethods.MOD_ALT,
        NativeMethods.VK_LWIN or NativeMethods.VK_RWIN => NativeMethods.MOD_WIN,
        _ => 0,
    };

    internal static uint ReadModifiers()
    {
        uint modifiers = 0;

        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) & 0x8000) != 0)
        {
            modifiers |= NativeMethods.MOD_CONTROL;
        }

        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0)
        {
            modifiers |= NativeMethods.MOD_ALT;
        }

        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0)
        {
            modifiers |= NativeMethods.MOD_SHIFT;
        }

        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_LWIN) & 0x8000) != 0 ||
            (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RWIN) & 0x8000) != 0)
        {
            modifiers |= NativeMethods.MOD_WIN;
        }

        return modifiers;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();

        if (_hook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
