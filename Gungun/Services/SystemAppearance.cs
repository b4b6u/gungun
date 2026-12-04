using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Gungun.Interop;
using Gungun.Settings;
using Windows.UI.ViewManagement;

namespace Gungun.Services;

/// <summary>
/// Reads Windows' accessibility switches and says when they change.
/// </summary>
/// <remarks>
/// The values are cached because they are read on every appearance application, and refreshed when
/// Windows raises one of its own events. Everything that consumes them goes through
/// <see cref="SystemAppearancePolicy"/> so the decision - not just the reading - is testable.
///
/// Each reading and each subscription stands on its own. In this unpackaged app some of the WinRT
/// events are not available - <c>AccessibilitySettings.HighContrastChanged</c> answers a bare
/// COMException on every launch - and one shared try/catch around the lot meant that failure
/// swallowed the readings too, leaving the feature silently switched off.
///
/// High contrast is therefore read with <c>SystemParametersInfo</c> rather than WinRT, and watched
/// through the <c>WM_SETTINGCHANGE</c> the shell's window already receives. That is one fewer
/// component, no exception in the log on startup, and a switch that actually follows along mid-
/// session instead of being read once.
/// </remarks>
internal static class SystemAppearanceService
{
    private static UISettings? _ui;

    internal static SystemAppearance Current { get; private set; } = SystemAppearance.Default;

    internal static event EventHandler? Changed;

    /// <summary>Reads the switches once and starts listening where Windows allows it.</summary>
    internal static void Attach(DispatcherQueue dispatcher)
    {
        if (_ui is not null)
        {
            return;
        }

        try
        {
            _ui = new UISettings();

            // AnimationsEnabledChanged arrived in 19041, and Gungun's minimum is 17763. The reading
            // itself exists on every build, so below 19041 reduce-motion is still read at startup
            // and on the effects event; it is only the live notification that is missing.
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            {
                _ui.AnimationsEnabledChanged += (_, _) => Refresh(dispatcher);
            }

            _ui.AdvancedEffectsEnabledChanged += (_, _) => Refresh(dispatcher);
        }
        catch (Exception ex)
        {
            _ui = null;
            AppLogger.Log("Windows' effects switches could not be watched", ex);
        }

        Refresh(dispatcher);
    }

    /// <summary>
    /// Whether Windows is in high-contrast mode, read from the system parameters.
    /// </summary>
    /// <remarks>
    /// Deliberately not <c>AccessibilitySettings</c>: constructing it works, but subscribing to
    /// <c>HighContrastChanged</c> throws <see cref="System.Runtime.InteropServices.COMException"/>
    /// in an unpackaged WinUI app - a stack trace in the log on every launch, and a switch left
    /// unwatchable. This call cannot throw, and it answers on builds where the WinRT type is absent
    /// too. Changes are picked up from the WM_SETTINGCHANGE the shell already receives.
    /// </remarks>
    internal static bool HighContrast
    {
        get
        {
            try
            {
                var block = new NativeMethods.HIGHCONTRAST
                {
                    Size = (uint)Marshal.SizeOf<NativeMethods.HIGHCONTRAST>(),
                };

                return NativeMethods.SystemParametersInfo(
                           NativeMethods.SPI_GETHIGHCONTRAST,
                           block.Size,
                           ref block,
                           0)
                       && (block.Flags & NativeMethods.HCF_HIGHCONTRASTON) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Whether Windows is currently painting its own surfaces light. Used only when the app is set
    /// to follow the system, and read on demand rather than cached: it is one call, and a stale
    /// answer here is the whole app the wrong colour.
    /// </summary>
    internal static bool IsLightTheme
    {
        get
        {
            try
            {
                return _ui is { } ui
                    && ui.GetColorValue(UIColorType.Background).R > 127;
            }
            catch (Exception)
            {
                // A UISettings that cannot answer means "assume dark", which is what the app looked
                // like before the light theme existed - the safe half of the question.
                return false;
            }
        }
    }

    /// <summary>Re-reads the switches and tells everyone, on the UI thread.</summary>
    internal static void Refresh(DispatcherQueue dispatcher)
    {
        var next = new SystemAppearance(
            ReduceMotion: Read(() => _ui is { AnimationsEnabled: false }),
            HighContrast: HighContrast,
            TransparencyDisabled: Read(() => _ui is { AdvancedEffectsEnabled: false }));

        // Logged even when nothing changed: the one line is how "did the app notice?" is
        // answerable from the log rather than by guessing at pixels.
        AppLogger.Log(
            $"Windows appearance: reduce motion {next.ReduceMotion}, high contrast {next.HighContrast}, "
            + $"transparency effects off {next.TransparencyDisabled}.");

        if (next == Current)
        {
            return;
        }

        Current = next;
        UiThread.Post(dispatcher, () => Changed?.Invoke(null, EventArgs.Empty), "system appearance changed");
    }

    /// <summary>One reading, on its own: a switch that fails to answer reads as "not asked".</summary>
    private static bool Read(Func<bool> value)
    {
        try
        {
            return value();
        }
        catch (Exception)
        {
            return false;
        }
    }
}
