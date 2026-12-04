using System.Runtime.InteropServices;

namespace Gungun.Interop;

/// <summary>
/// The DDC/CI fallback for displays whose brightness cannot be read through WMI - an external
/// monitor on a desktop, a laptop driving a second screen. VCP code 0x10 is brightness on every
/// monitor that implements MCCS.
/// </summary>
/// <remarks>
/// These calls talk to the monitor over the video cable and can take tens of milliseconds, and a
/// monitor that does not implement DDC/CI answers with an error rather than a crash. Everything here
/// is therefore a try: a refusal simply means "this display cannot be driven that way".
/// </remarks>
internal static class MonitorVcpNative
{
    /// <summary>VCP code 0x10: luminance, 0-100 in the MCCS specification.</summary>
    internal const byte VcpBrightness = 0x10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct PHYSICAL_MONITOR
    {
        internal IntPtr Handle;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string Description;
    }

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetPhysicalMonitorsFromHMONITOR(
        IntPtr monitor,
        uint count,
        [Out] PHYSICAL_MONITOR[] monitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyPhysicalMonitors(uint count, [In] PHYSICAL_MONITOR[] monitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetVCPFeatureAndVCPFeatureReply(
        IntPtr monitor,
        byte code,
        IntPtr vcpType,
        out uint current,
        out uint maximum);
}
