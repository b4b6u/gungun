using Gungun.Services.Hardware;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Covers the decoding of the buffer <c>HidP_GetValueCaps</c> fills. The structure hid.dll uses for it
/// is not stable across Windows builds, so these tests pin down all three known shapes - including one
/// captured byte-for-byte from a real Elan touchpad - and the validation that rejects a wrong guess.
/// </summary>
public sealed class HidValueCapsTests
{
    /// <summary>
    /// Six value collections captured from an Elan0718 touchpad on Windows 11: contact identifier,
    /// X, Y, scan time, contact count, and padding. This is the 72-byte shape (16-bit usages, usages
    /// at offset 56), which is the one that machine's hid.dll writes.
    /// </summary>
    private const string Elan0718Caps =
        "0D-00-04-00-02-00-01-00-22-00-0D-00-00-00-00-01-00-00-04-00-01-00-00-00-00-00-00-00-00-00-00-00"
        + "-00-00-00-00-00-00-00-00-00-00-00-00-0F-00-00-00-00-00-00-00-00-00-00-00-51-00-51-00-00-00-00-00"
        + "-00-00-00-00-02-00-02-00-01-00-04-00"
        + "-02-00-01-00-22-00-0D-00-00-00-00-01-00-00-10-00-01-00-00-00-00-00-00-00-00-00-00-00-0E-00-00-00"
        + "-13-00-00-00-00-00-00-00-C0-0D-00-00-00-00-00-00-B8-01-00-00-30-00-30-00-00-00-00-00-00-00-00-00"
        + "-03-00-03-00"
        + "-01-00-04-00-02-00-01-00-22-00-0D-00-00-00-00-01-00-00-10-00-01-00-00-00-00-00-00-00-00-00-00-00"
        + "-0E-00-00-00-13-00-00-00-00-00-00-00-F8-06-00-00-00-00-00-00-DF-00-00-00-31-00-31-00-00-00-00-00"
        + "-00-00-00-00-04-00-04-00"
        + "-0D-00-04-00-02-00-00-00-05-00-0D-00-00-00-00-01-00-00-10-00-01-00-00-00-00-00-00-00-00-00-00-00"
        + "-0C-00-00-00-01-10-00-00-00-00-00-00-FF-FF-00-00-00-00-00-00-FF-FF-00-00-56-00-56-00-00-00-00-00"
        + "-00-00-00-00-05-00-05-00"
        + "-0D-00-04-00-02-00-00-00-05-00-0D-00-00-00-00-01-00-00-08-00-01-00-00-00-00-00-00-00-00-00-00-00"
        + "-0C-00-00-00-01-10-00-00-00-00-00-00-7F-00-00-00-00-00-00-00-FF-FF-00-00-54-00-54-00-00-00-00-00"
        + "-00-00-00-00-06-00-06-00"
        + "-09-00-04-00-03-00-00-00-05-00-0D-00-00-00-00-01-00-00-08-00-02-00-00-00-00-00-00-00-00-00-00-00"
        + "-0C-00-00-00-01-10-00-00-00-00-00-00-01-00-00-00-00-00-00-00-FF-FF-00-00-C5-00-C5-00-00-00-00-00"
        + "-00-00-00-00-08-00-08-00";

    [Fact]
    public void ReadsTheAxesFromARealTouchpad()
    {
        var buffer = Bytes(Elan0718Caps);

        Assert.True(HidValueCaps.TryReadAxes(buffer, 6, out var x, out var y));

        // Both axes are on the generic desktop page for this pad, not the digitizer page.
        Assert.Equal(0x01, x.UsagePage);
        Assert.Equal(0, x.LogicalMin);
        Assert.Equal(3520, x.LogicalMax);
        Assert.Equal(0x01, y.UsagePage);
        Assert.Equal(0, y.LogicalMin);
        Assert.Equal(1784, y.LogicalMax);
    }

    [Fact]
    public void ReadsTheAxesFromTheDocumentedValueCapsLayout()
    {
        // The shape the shipped header describes: 80-byte entries, 32-bit usages at offset 60.
        var buffer = new byte[160];
        WriteEntry(buffer, 0, 80, usagePage: 0x01, link: 1, bitSize: 16, count: 1, min: 0, max: 4095, usage: 0x30, usageOffset: 60, usageWidth: 4);
        WriteEntry(buffer, 80, 80, usagePage: 0x01, link: 1, bitSize: 16, count: 1, min: 0, max: 2047, usage: 0x31, usageOffset: 60, usageWidth: 4);

        Assert.True(HidValueCaps.TryReadAxes(buffer, 2, out var x, out var y));

        Assert.Equal(4095, x.LogicalMax);
        Assert.Equal(2047, y.LogicalMax);
    }

    [Fact]
    public void ReadsTheAxesFromSeventySixByteEntries()
    {
        // The same 16-bit-usage shape but with the four-byte longer tail some builds write.
        var buffer = new byte[152];
        WriteEntry(buffer, 0, 76, usagePage: 0x01, link: 1, bitSize: 16, count: 1, min: 0, max: 1299, usage: 0x30, usageOffset: 56, usageWidth: 2);
        WriteEntry(buffer, 76, 76, usagePage: 0x0D, link: 1, bitSize: 16, count: 1, min: 0, max: 899, usage: 0x31, usageOffset: 56, usageWidth: 2);

        Assert.True(HidValueCaps.TryReadAxes(buffer, 2, out var x, out var y));

        Assert.Equal(1299, x.LogicalMax);
        Assert.Equal(0x0D, y.UsagePage);
        Assert.Equal(899, y.LogicalMax);
    }

    [Fact]
    public void FindsTheAxesWhenTheyAreDeclaredAsUsageRanges()
    {
        // Pads sometimes declare Contact Count as a range (53..54) rather than a single usage, and the
        // same is true of axes on a few of them, so a range has to match too.
        var buffer = new byte[160];
        WriteEntry(buffer, 0, 80, 0x01, 1, 16, 1, 0, 100, 0x2F, 60, 4, usageMax: 0x30);
        WriteEntry(buffer, 80, 80, 0x01, 1, 16, 1, 0, 50, 0x31, 60, 4, usageMax: 0x32);

        Assert.True(HidValueCaps.TryReadAxes(buffer, 2, out var x, out var y));

        Assert.Equal(100, x.LogicalMax);
        Assert.Equal(50, y.LogicalMax);
    }

    [Fact]
    public void RejectsABufferThatDecodesIntoNothing()
    {
        var buffer = new byte[144];
        for (var index = 0; index < buffer.Length; index++)
        {
            buffer[index] = (byte)(0xA5 ^ (index * 7));
        }

        Assert.False(HidValueCaps.TryReadAxes(buffer, 2, out _, out _));
    }

    [Fact]
    public void RejectsAnEmptyBuffer()
    {
        Assert.False(HidValueCaps.TryReadAxes(ReadOnlySpan<byte>.Empty, 0, out _, out _));
    }

    [Fact]
    public void RejectsABufferTooShortForItsEntryCount()
    {
        var buffer = BuildDocumented(0x30, 0x31, xMax: 100, yMax: 50);

        // Three entries claimed, two present.
        Assert.False(HidValueCaps.TryReadAxes(buffer, 3, out _, out _));
    }

    [Fact]
    public void RejectsACollectionWithNoAxes()
    {
        var buffer = BuildDocumented(0x51, 0x54, xMax: 15, yMax: 5);

        Assert.False(HidValueCaps.TryReadAxes(buffer, 2, out _, out _));
    }

    [Fact]
    public void RejectsAnAxisRangeThatIsUpsideDown()
    {
        var buffer = new byte[160];
        WriteEntry(buffer, 0, 80, 0x01, 1, 16, 1, min: 500, max: 500, usage: 0x30, usageOffset: 60, usageWidth: 4);
        WriteEntry(buffer, 80, 80, 0x01, 1, 16, 1, min: 0, max: 2047, usage: 0x31, usageOffset: 60, usageWidth: 4);

        Assert.False(HidValueCaps.TryReadAxes(buffer, 2, out _, out _));
    }

    [Theory]
    [InlineData(0, 0.0)]
    [InlineData(352, 0.1)]
    [InlineData(1760, 0.5)]
    [InlineData(3520, 1.0)]
    [InlineData(5000, 1.0)]
    public void NormalizesAgainstTheDeclaredRange(uint raw, double expected)
    {
        var range = new HidAxisRange(0x01, 0, 3520);

        Assert.Equal(expected, range.Normalize(raw), 3);
    }

    [Fact]
    public void NormalizesAnOffsetRange()
    {
        var range = new HidAxisRange(0x01, 100, 300);

        Assert.Equal(0.0, range.Normalize(100), 3);
        Assert.Equal(0.5, range.Normalize(200), 3);
        Assert.Equal(1.0, range.Normalize(300), 3);
    }

    [Fact]
    public void ADegenerateRangeNormalizesToZero()
    {
        var range = new HidAxisRange(0x01, 40, 40);

        Assert.Equal(0.0, range.Normalize(40));
        Assert.Equal(0.0, range.Normalize(41));
    }

    private static byte[] BuildDocumented(uint xUsage, uint yUsage, int xMax, int yMax)
    {
        var buffer = new byte[160];
        WriteEntry(buffer, 0, 80, 0x01, 1, 16, 1, 0, xMax, xUsage, 60, 4);
        WriteEntry(buffer, 80, 80, 0x01, 1, 16, 1, 0, yMax, yUsage, 60, 4);
        return buffer;
    }

    private static void WriteEntry(
        byte[] buffer,
        int offset,
        int stride,
        ushort usagePage,
        ushort link,
        ushort bitSize,
        ushort count,
        int min,
        int max,
        uint usage,
        int usageOffset,
        int usageWidth,
        uint? usageMax = null)
    {
        Write(buffer, offset + 0, usagePage);
        buffer[offset + 2] = 4;
        Write(buffer, offset + 6, link);
        Write(buffer, offset + (stride == 80 ? 22 : 18), bitSize);
        Write(buffer, offset + (stride == 80 ? 24 : 20), count);
        Write(buffer, offset + (stride == 80 ? 44 : 40), min);
        Write(buffer, offset + (stride == 80 ? 48 : 44), max);
        WriteUsage(buffer, offset, usageOffset, usageWidth, usage);
        WriteUsage(buffer, offset, usageOffset + usageWidth, usageWidth, usageMax ?? usage);
    }

    private static void WriteUsage(byte[] buffer, int offset, int usageOffset, int width, uint usage)
    {
        if (width == 2)
        {
            Write(buffer, offset + usageOffset, (ushort)usage);
        }
        else
        {
            Write(buffer, offset + usageOffset, (int)usage);
        }
    }

    private static void Write(byte[] buffer, int offset, ushort value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
    }

    private static void Write(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
        buffer[offset + 2] = (byte)(value >> 16);
        buffer[offset + 3] = (byte)(value >> 24);
    }

    private static byte[] Bytes(string hex) =>
        hex.Split('-').Select(part => Convert.ToByte(part, 16)).ToArray();
}
