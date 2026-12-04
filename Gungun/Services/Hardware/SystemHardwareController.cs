using System.Management;
using System.Runtime.InteropServices;
using Gungun.Interop;
using Gungun.Services;

namespace Gungun.Services.Hardware;

/// <summary>
/// The two levels an edge slide moves: the default playback endpoint's master volume, and the
/// primary display's brightness.
/// </summary>
/// <remarks>
/// Volume goes through the core-audio endpoint, which is what the volume keys use, so the OSD, the
/// mixer and every app agree on the result. Brightness goes through WMI first, because that is the
/// only path to a laptop panel's backlight; if the machine has no WMI brightness class (a desktop,
/// or a display driven over DDC/CI) it falls back to VCP 0x10 through dxva2, which is how external
/// monitors are dimmed.
///
/// Both paths are best effort: a machine may have neither, and the listener then simply does
/// nothing. Nothing here throws on a refusal - the bool is the answer.
/// </remarks>
internal sealed class SystemHardwareController : IDisposable
{
    private readonly object _gate = new();

    private CoreAudioNative.IAudioEndpointVolume? _endpoint;
    private bool _endpointLookupFailed;

    private BrightnessPath _brightnessPath = BrightnessPath.Unknown;
    private IntPtr _ddcMonitor;
    private bool _ddcMonitorQueried;
    private int _ddcMaximum = 100;
    private bool _loggedBrightnessFailure;

    private enum BrightnessPath
    {
        Unknown,
        Wmi,
        Ddc,
        None,
    }

    /// <summary>The master volume as 0..1, or 0 when there is no endpoint to ask.</summary>
    internal double GetVolume()
    {
        lock (_gate)
        {
            var endpoint = Endpoint();
            if (endpoint is null)
            {
                return 0;
            }

            return endpoint.GetMasterVolumeLevelScalar(out var level) == 0 ? Math.Clamp(level, 0, 1) : 0;
        }
    }

    /// <summary>
    /// Sets the master volume. A slide that raises the level also lifts the mute, which is what the
    /// hardware volume keys do: turning the volume up while muted should be audible.
    /// </summary>
    internal bool SetVolume(double level)
    {
        lock (_gate)
        {
            var endpoint = Endpoint();
            if (endpoint is null)
            {
                return false;
            }

            var scalar = (float)Math.Clamp(level, 0, 1);
            var context = Guid.Empty;

            if (endpoint.GetMute(out var muted) == 0 && muted && scalar > 0)
            {
                endpoint.SetMute(false, ref context);
            }

            return endpoint.SetMasterVolumeLevelScalar(scalar, ref context) == 0;
        }
    }

    /// <summary>The display brightness as 0..1.</summary>
    internal double GetBrightness()
    {
        lock (_gate)
        {
            return ResolveBrightnessPath() switch
            {
                BrightnessPath.Wmi => WmiBrightness() / 100.0,
                BrightnessPath.Ddc => DdcBrightness() / (double)Math.Max(1, _ddcMaximum),
                _ => 0,
            };
        }
    }

    /// <summary>Sets the display brightness, clamped to what the display accepts.</summary>
    internal bool SetBrightness(double level)
    {
        lock (_gate)
        {
            var percent = (int)Math.Round(Math.Clamp(level, 0, 1) * 100, MidpointRounding.AwayFromZero);

            return ResolveBrightnessPath() switch
            {
                BrightnessPath.Wmi => WmiSetBrightness(percent),
                BrightnessPath.Ddc => DdcSetBrightness(percent),
                _ => false,
            };
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            // The endpoint is a COM object held for the process lifetime; releasing it here hands it
            // back as soon as the window closes instead of waiting for a finalizer pass.
            Release(_endpoint);
            _endpoint = null;
            ReleaseDdcMonitor();
        }
    }

    /// <summary>Releases one COM wrapper, tolerating an object that is already gone.</summary>
    private static void Release(object? comObject)
    {
        if (comObject is null || !Marshal.IsComObject(comObject))
        {
            return;
        }

        try
        {
            Marshal.ReleaseComObject(comObject);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidComObjectException)
        {
            // Already released elsewhere; nothing to do.
        }
    }

    // ======================================================================================
    // Core audio
    // ======================================================================================

    /// <summary>
    /// The default multimedia endpoint, activated once and kept. A device change leaves the old
    /// endpoint alive but silent, so a failed call drops the reference and the next one re-activates.
    /// </summary>
    private CoreAudioNative.IAudioEndpointVolume? Endpoint()
    {
        if (_endpoint is not null || _endpointLookupFailed)
        {
            return _endpoint;
        }

        CoreAudioNative.IMMDevice? device = null;

        try
        {
            var enumerator = (CoreAudioNative.IMMDeviceEnumerator)new CoreAudioNative.MMDeviceEnumerator();
            if (enumerator.GetDefaultAudioEndpoint(CoreAudioNative.EDataFlow.Render, CoreAudioNative.ERole.Multimedia, out device) != 0)
            {
                _endpointLookupFailed = true;
                AppLogger.Log("No playback endpoint for the edge-slide volume lamp.");
                return null;
            }

            var iid = CoreAudioNative.IidAudioEndpointVolume;
            if (device.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out var activated) != 0
                || activated is not CoreAudioNative.IAudioEndpointVolume volume)
            {
                _endpointLookupFailed = true;
                AppLogger.Log("The playback endpoint refused a volume interface.");
                return null;
            }

            _endpoint = volume;
            return _endpoint;
        }
        catch (Exception ex)
        {
            _endpointLookupFailed = true;
            AppLogger.Log("The audio endpoint is unavailable; the right edge will do nothing", ex);
            return null;
        }
        finally
        {
            // The activated volume interface keeps its own reference; the device wrapper is done here.
            Release(device);
        }
    }

    // ======================================================================================
    // Brightness
    // ======================================================================================

    private BrightnessPath ResolveBrightnessPath()
    {
        if (_brightnessPath != BrightnessPath.Unknown)
        {
            return _brightnessPath;
        }

        _brightnessPath = ProbeWmi() ? BrightnessPath.Wmi
            : EnsureDdcMonitor() ? BrightnessPath.Ddc
            : BrightnessPath.None;

        if (_brightnessPath == BrightnessPath.None)
        {
            AppLogger.Log("No brightness control on this machine (no WMI class, no DDC/CI display).");
        }

        return _brightnessPath;
    }

    /// <summary>Whether root\WMI exposes the panel's brightness class at all.</summary>
    private static bool ProbeWmi()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            using var results = searcher.Get();

            foreach (ManagementObject monitor in results)
            {
                using (monitor)
                {
                    if (monitor["CurrentBrightness"] is not null)
                    {
                        return true;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("WMI brightness is not available", ex);
        }

        return false;
    }

    private int WmiBrightness()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            using var results = searcher.Get();

            foreach (ManagementObject monitor in results)
            {
                using (monitor)
                {
                    if (monitor["CurrentBrightness"] is { } value)
                    {
                        return Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LogBrightnessFailure(ex);
        }

        return 0;
    }

    private bool WmiSetBrightness(int percent)
    {
        try
        {
            using var methods = new ManagementClass("root\\WMI:WmiMonitorBrightnessMethods");
            using var instances = methods.GetInstances();

            var applied = false;
            foreach (ManagementObject monitor in instances)
            {
                using (monitor)
                {
                    // Timeout 0 asks for the change immediately rather than a slow fade.
                    monitor.InvokeMethod("WmiSetBrightness", new object[] { 0u, (byte)Math.Clamp(percent, 0, 100) });
                    applied = true;
                }
            }

            return applied;
        }
        catch (Exception ex)
        {
            LogBrightnessFailure(ex);
            return false;
        }
    }

    /// <summary>Opens the primary display's physical monitor handle for the DDC/CI path.</summary>
    private bool EnsureDdcMonitor()
    {
        if (_ddcMonitorQueried)
        {
            return _ddcMonitor != IntPtr.Zero;
        }

        _ddcMonitorQueried = true;

        try
        {
            var monitor = NativeMethods.MonitorFromPoint(default, NativeMethods.MONITOR_DEFAULTTOPRIMARY);
            if (monitor == IntPtr.Zero
                || !MonitorVcpNative.GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count)
                || count == 0)
            {
                return false;
            }

            var physical = new MonitorVcpNative.PHYSICAL_MONITOR[count];
            if (!MonitorVcpNative.GetPhysicalMonitorsFromHMONITOR(monitor, count, physical))
            {
                return false;
            }

            // Keep the first monitor's handle and release the rest: this feature drives one display.
            _ddcMonitor = physical[0].Handle;

            if (count > 1)
            {
                var extra = new MonitorVcpNative.PHYSICAL_MONITOR[count - 1];
                Array.Copy(physical, 1, extra, 0, count - 1);
                MonitorVcpNative.DestroyPhysicalMonitors((uint)extra.Length, extra);
            }

            if (MonitorVcpNative.GetVCPFeatureAndVCPFeatureReply(_ddcMonitor, MonitorVcpNative.VcpBrightness, IntPtr.Zero, out _, out var maximum)
                && maximum > 0)
            {
                _ddcMaximum = (int)maximum;
            }

            return _ddcMonitor != IntPtr.Zero;
        }
        catch (Exception ex)
        {
            LogBrightnessFailure(ex);
            return false;
        }
    }

    private int DdcBrightness()
    {
        if (_ddcMonitor == IntPtr.Zero)
        {
            return 0;
        }

        if (!MonitorVcpNative.GetVCPFeatureAndVCPFeatureReply(_ddcMonitor, MonitorVcpNative.VcpBrightness, IntPtr.Zero, out var current, out var maximum))
        {
            return 0;
        }

        if (maximum > 0)
        {
            _ddcMaximum = (int)maximum;
        }

        // DDC/CI monitors answer in their own units, which are usually 0-100 but not always.
        return _ddcMaximum <= 0 ? 0 : (int)Math.Round(current * 100.0 / _ddcMaximum, MidpointRounding.AwayFromZero);
    }

    private bool DdcSetBrightness(int percent)
    {
        if (!EnsureDdcMonitor())
        {
            return false;
        }

        var value = (uint)Math.Round(Math.Clamp(percent, 0, 100) * _ddcMaximum / 100.0);
        return MonitorVcpNative.SetVCPFeature(_ddcMonitor, MonitorVcpNative.VcpBrightness, value);
    }

    private void ReleaseDdcMonitor()
    {
        if (_ddcMonitor == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var one = new[] { new MonitorVcpNative.PHYSICAL_MONITOR { Handle = _ddcMonitor } };
            MonitorVcpNative.DestroyPhysicalMonitors(1, one);
        }
        catch (Exception)
        {
            // The handle dies with the process anyway.
        }

        _ddcMonitor = IntPtr.Zero;
    }

    private void LogBrightnessFailure(Exception ex)
    {
        if (_loggedBrightnessFailure)
        {
            return;
        }

        _loggedBrightnessFailure = true;
        AppLogger.Log("The display refused a brightness change", ex);
    }
}
