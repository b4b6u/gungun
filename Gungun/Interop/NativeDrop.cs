using System.Runtime.InteropServices;
using System.Text;

namespace Gungun.Interop;

/// <summary>
/// A drop target of our own, registered on the window's HWND.
///
/// WinUI can raise Drop for XAML elements, but it asks the data object for "Shell IDList Array" to
/// build <c>IStorageItem</c>s, and a source that only offers CF_HDROP - every WinForms app, plenty
/// of shell extensions - is answered with DV_E_FORMATETC and the drop is lost. CF_HDROP is the
/// format file drags actually carry, so reading it directly accepts more sources than the friendly
/// XAML event ever could.
/// </summary>
internal static class NativeDrop
{
    /// <summary>DROPEFFECT_COPY.</summary>
    internal const uint Copy = 1;

    /// <summary>DROPEFFECT_NONE.</summary>
    internal const uint None = 0;

    private const ushort CfHDrop = 15;
    private const uint DvAspectContent = 1;
    private const uint TymedHGlobal = 1;

    [DllImport("ole32.dll")]
    internal static extern int OleInitialize(IntPtr reserved);

    [DllImport("ole32.dll")]
    internal static extern int RegisterDragDrop(IntPtr hwnd, IDropTarget target);

    [DllImport("ole32.dll")]
    internal static extern int RevokeDragDrop(IntPtr hwnd);

    [DllImport("ole32.dll")]
    internal static extern void ReleaseStgMedium(ref STGMEDIUM medium);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFile(IntPtr hDrop, uint index, StringBuilder? file, uint length);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr extra);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int length);

    private delegate bool EnumProc(IntPtr hwnd, IntPtr extra);

    /// <summary>
    /// The child windows of a window, with their class names. A WinUI window hosts its content in a
    /// child site bridge, and the drag-and-drop hit-test lands on that child rather than on the
    /// frame, so a target registered only on the frame is never asked anything.
    /// </summary>
    internal static IReadOnlyList<(IntPtr Hwnd, string Class)> Children(IntPtr parent)
    {
        var found = new List<(IntPtr, string)>();

        if (parent == IntPtr.Zero)
        {
            return found;
        }

        try
        {
            EnumChildWindows(
                parent,
                (hwnd, _) =>
                {
                    var name = new StringBuilder(256);
                    GetClassName(hwnd, name, 256);
                    found.Add((hwnd, name.ToString()));
                    return true;
                },
                IntPtr.Zero);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // No child enumeration: the frame registration is all we can do.
        }

        return found;
    }

    /// <summary>
    /// Takes over the drop target of one window. Returns true when this window now routes drops to
    /// <paramref name="target"/>; an existing registration is replaced, because WinUI's own target
    /// sits on the same child window and would otherwise answer first and refuse file drops.
    /// </summary>
    internal static bool Own(IntPtr hwnd, IDropTarget target)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            RevokeDragDrop(hwnd);
            return RegisterDragDrop(hwnd, target) == 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PointL
    {
        public int X;

        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FormatEtc
    {
        public ushort Format;
        public IntPtr TargetDevice;
        public uint Aspect;
        public int Index;
        public uint Medium;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct STGMEDIUM
    {
        public uint Medium;
        public IntPtr Data;
        public IntPtr UnkForRelease;
    }

    [ComImport]
    [Guid("0000010E-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellDataObject
    {
        [PreserveSig]
        int GetData(ref FormatEtc format, out STGMEDIUM medium);

        [PreserveSig]
        int GetDataHere(ref FormatEtc format, ref STGMEDIUM medium);

        [PreserveSig]
        int QueryGetData(ref FormatEtc format);

        [PreserveSig]
        int GetCanonicalFormatEtc(ref FormatEtc format, out FormatEtc result);

        [PreserveSig]
        int SetData(ref FormatEtc format, ref STGMEDIUM medium, bool release);

        [PreserveSig]
        int EnumFormatEtc(uint direction, out IntPtr enumerator);

        [PreserveSig]
        int DAdvise(ref FormatEtc format, uint flags, IntPtr sink, out uint connection);

        [PreserveSig]
        int DUnadvise(uint connection);

        [PreserveSig]
        int EnumDAdvise(out IntPtr enumerator);
    }

    [ComImport]
    [Guid("00000122-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDropTarget
    {
        [PreserveSig]
        int DragEnter([MarshalAs(UnmanagedType.Interface)] object dataObject, uint keys, PointL point, ref uint effect);

        [PreserveSig]
        int DragOver(uint keys, PointL point, ref uint effect);

        [PreserveSig]
        int DragLeave();

        [PreserveSig]
        int Drop([MarshalAs(UnmanagedType.Interface)] object dataObject, uint keys, PointL point, ref uint effect);
    }

    /// <summary>
    /// True when the object carries a list of dropped files, which is the only thing the shelf takes.
    /// </summary>
    internal static bool HasFiles(object? dataObject)
    {
        if (dataObject is not IShellDataObject shell)
        {
            return false;
        }

        try
        {
            var format = FileFormat();
            return shell.QueryGetData(ref format) == 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return false;
        }
    }

    /// <summary>
    /// The dropped paths, or an empty list when the object has none. Anything the source could not
    /// hand over is left out rather than added as a dead card.
    /// </summary>
    internal static IReadOnlyList<string> ReadFiles(object? dataObject)
    {
        var paths = new List<string>();

        if (dataObject is not IShellDataObject shell)
        {
            return paths;
        }

        var format = FileFormat();
        var medium = default(STGMEDIUM);

        try
        {
            if (shell.GetData(ref format, out medium) != 0 || medium.Data == IntPtr.Zero)
            {
                return paths;
            }

            var count = DragQueryFile(medium.Data, 0xFFFFFFFF, null, 0);
            for (uint index = 0; index < count; index++)
            {
                var length = DragQueryFile(medium.Data, index, null, 0);
                if (length == 0)
                {
                    continue;
                }

                var buffer = new StringBuilder((int)length + 1);
                if (DragQueryFile(medium.Data, index, buffer, (uint)buffer.Capacity) > 0)
                {
                    paths.Add(buffer.ToString());
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            // A source that revokes its data mid-drop simply yields nothing.
        }
        finally
        {
            if (medium.Data != IntPtr.Zero)
            {
                ReleaseStgMedium(ref medium);
            }
        }

        return paths;
    }

    private static FormatEtc FileFormat() => new()
    {
        Format = CfHDrop,
        Aspect = DvAspectContent,
        Medium = TymedHGlobal,
    };
}
