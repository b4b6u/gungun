namespace Gungun.Services.Hardware;

/// <summary>One axis as the pad's HID collections declare it: which page it lives on and its range.</summary>
internal readonly record struct HidAxisRange(ushort UsagePage, int LogicalMin, int LogicalMax)
{
    /// <summary>Normalizes a raw report value into 0..1, clamped to the declared range.</summary>
    internal double Normalize(uint value)
    {
        var span = LogicalMax - LogicalMin;
        return span <= 0 ? 0 : Math.Clamp((value - (double)LogicalMin) / span, 0, 1);
    }
}

/// <summary>One value collection, decoded out of the buffer <c>HidP_GetValueCaps</c> fills.</summary>
internal readonly record struct HidValueCap(
    ushort UsagePage,
    ushort LinkCollection,
    ushort BitSize,
    ushort ReportCount,
    int LogicalMin,
    int LogicalMax,
    uint UsageMin,
    uint UsageMax)
{
    internal bool Covers(uint usage) => usage >= UsageMin && usage <= UsageMax;
}

/// <summary>
/// Finds the X and Y ranges among a device's value collections.
/// </summary>
/// <remarks>
/// The natural way to do this is to ask hid.dll to unmarshal the buffer into <c>HIDP_VALUE_CAPS</c>
/// and read the fields, but the size and field offsets of that structure are not stable across
/// Windows builds: the shipped header says 80 bytes with 32-bit usages, while the hid.dll on this
/// machine writes 72-byte entries with 16-bit usages and its usages at a different offset. Reading
/// the wrong layout does not fail loudly - it produces plausible-looking numbers, which would silently
/// map every finger position onto the wrong part of 0..1.
///
/// So the buffer is decoded here, by trying the known layouts and keeping the first one that decodes
/// every single entry into something a HID descriptor could actually have declared. One wrong stride
/// desynchronizes the later entries immediately, which makes the check decisive rather than lucky.
/// Nothing here calls Windows, so the layouts are covered by unit tests against bytes captured from
/// a real touchpad.
/// </remarks>
internal static class HidValueCaps
{
    private const uint UsageX = 0x30;
    private const uint UsageY = 0x31;

    /// <summary>A size ceiling for the fields that cannot legitimately be large.</summary>
    private const ushort MaxBitSize = 32;

    private const ushort MaxReportCount = 128;

    private readonly record struct Layout(
        int Stride,
        int UsageOffset,
        int BitSizeOffset,
        int ReportCountOffset,
        int LogicalMinOffset,
        int LogicalMaxOffset,
        int UsageWidth);

    // Most specific first: the layout this machine's hid.dll uses, then the one the shipped header
    // describes, then the 76-byte variant some older builds produce.
    private static readonly Layout[] Layouts =
    [
        new(72, 56, 18, 20, 40, 44, 2),
        new(76, 56, 18, 20, 40, 44, 2),
        new(80, 60, 22, 24, 44, 48, 4),
    ];

    /// <summary>
    /// Reads the X and Y axis ranges out of <paramref name="buffer"/>, which must hold
    /// <paramref name="count"/> value collections as written by <c>HidP_GetValueCaps</c>.
    /// </summary>
    internal static bool TryReadAxes(ReadOnlySpan<byte> buffer, int count, out HidAxisRange x, out HidAxisRange y)
    {
        x = default;
        y = default;

        if (count <= 0)
        {
            return false;
        }

        foreach (var layout in Layouts)
        {
            if (buffer.Length < count * layout.Stride || !Decodes(buffer, count, layout))
            {
                continue;
            }

            if (FindAxis(buffer, count, layout, UsageX, out x)
                && FindAxis(buffer, count, layout, UsageY, out y)
                && x.LogicalMax > x.LogicalMin
                && y.LogicalMax > y.LogicalMin)
            {
                return true;
            }
        }

        x = default;
        y = default;
        return false;
    }

    /// <summary>True when every entry decodes into a collection a HID descriptor could have declared.</summary>
    private static bool Decodes(ReadOnlySpan<byte> buffer, int count, Layout layout)
    {
        for (var index = 0; index < count; index++)
        {
            var at = index * layout.Stride;
            var usagePage = (ushort)(buffer[at] | (buffer[at + 1] << 8));
            var linkCollection = (ushort)(buffer[at + 6] | (buffer[at + 7] << 8));
            var bitSize = UInt16At(buffer, at + layout.BitSizeOffset);
            var reportCount = UInt16At(buffer, at + layout.ReportCountOffset);
            var logicalMin = Int32At(buffer, at + layout.LogicalMinOffset);
            var logicalMax = Int32At(buffer, at + layout.LogicalMaxOffset);
            var usageMin = UsageAt(buffer, at + layout.UsageOffset, layout.UsageWidth);
            var usageMax = UsageAt(buffer, at + layout.UsageOffset + layout.UsageWidth, layout.UsageWidth);

            if (usagePage == 0 || usagePage > 0x0FFF                      // 0x01 generic desktop, 0x0D digitizer
                || bitSize == 0 || bitSize > MaxBitSize
                || reportCount == 0 || reportCount > MaxReportCount
                || linkCollection > 0x0FFF
                || logicalMax <= logicalMin
                || usageMin == 0 || usageMin > 0xFFFF                     // usages are 16 bits wide
                || usageMax < usageMin || usageMax > 0xFFFF)
            {
                return false;
            }
        }

        return true;
    }

    private static bool FindAxis(ReadOnlySpan<byte> buffer, int count, Layout layout, uint usage, out HidAxisRange range)
    {
        for (var index = 0; index < count; index++)
        {
            var at = index * layout.Stride;
            var usageMin = UsageAt(buffer, at + layout.UsageOffset, layout.UsageWidth);
            var usageMax = UsageAt(buffer, at + layout.UsageOffset + layout.UsageWidth, layout.UsageWidth);

            if (!new HidValueCap(0, 0, 0, 0, 0, 0, usageMin, usageMax).Covers(usage))
            {
                continue;
            }

            range = new HidAxisRange(
                (ushort)(buffer[at] | (buffer[at + 1] << 8)),
                Int32At(buffer, at + layout.LogicalMinOffset),
                Int32At(buffer, at + layout.LogicalMaxOffset));
            return true;
        }

        range = default;
        return false;
    }

    private static ushort UInt16At(ReadOnlySpan<byte> buffer, int offset) =>
        (ushort)(buffer[offset] | (buffer[offset + 1] << 8));

    private static int Int32At(ReadOnlySpan<byte> buffer, int offset) =>
        buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | (buffer[offset + 3] << 24);

    private static uint UsageAt(ReadOnlySpan<byte> buffer, int offset, int width) =>
        width == 2 ? UInt16At(buffer, offset) : (uint)Int32At(buffer, offset) & 0xFFFF;
}
