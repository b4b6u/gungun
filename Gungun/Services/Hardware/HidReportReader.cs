using Gungun.Interop;

namespace Gungun.Services.Hardware;

/// <summary>The parts of a touchpad's HID state that are needed to read one input report.</summary>
internal readonly record struct HidDeviceInfo(
    IntPtr Preparsed,
    HidAxisRange X,
    HidAxisRange Y,
    ushort ContactCollections);

/// <summary>
/// Turns one raw HID input report into the primary contact's normalized position and the number of
/// fingers on the pad.
/// </summary>
/// <remarks>
/// Precision touchpads differ in how they announce a contact. Most set a Tip Switch (or In Range) inside
/// each contact's link collection, and the count comes from the top-level Contact Count. Others - the
/// Elan pad in this machine, for one - have no tip switch at all: they stream X and Y in the top-level
/// collection and only say how many contacts there are, so presence has to be taken from that count and
/// the coordinates from the collection that actually carries them. Both shapes are handled here.
/// </remarks>
internal static class HidReportReader
{
    /// <summary>
    /// Reads one report. Returns false when the report carries no touch, or when it carries touches but
    /// no coordinates - either way there is nothing for the gesture to follow.
    /// </summary>
    internal static bool TryRead(IntPtr report, uint length, in HidDeviceInfo device, out double x, out double y, out int contacts)
    {
        x = 0;
        y = 0;
        contacts = 0;

        if (Usage(report, length, device, 0, RawInputNative.HID_USAGE_CONTACT_COUNT) is { } count)
        {
            contacts = (int)count;
        }

        var pressed = 0;
        var haveSample = false;
        var xNorm = 0.0;
        var yNorm = 0.0;

        for (ushort collection = 1; collection <= device.ContactCollections; collection++)
        {
            var down = IsSet(report, length, device, collection, RawInputNative.HID_USAGE_TIP_SWITCH);
            var inRange = down || IsSet(report, length, device, collection, RawInputNative.HID_USAGE_IN_RANGE);

            if (down)
            {
                pressed++;
            }

            // The first contact on the pad is the one the gesture follows; extra fingers only matter
            // as a count, because they cancel the gesture.
            if (!haveSample
                && inRange
                && TryReadAxes(report, length, device, collection, out xNorm, out yNorm))
            {
                haveSample = true;
            }
        }

        if (contacts <= 0)
        {
            contacts = pressed;
        }

        if (contacts <= 0)
        {
            return false;
        }

        // No contact announced a position (a pad without tip switches, or one that reports the
        // position only at the top level): fall back to whichever collection carries X and Y.
        if (!haveSample)
        {
            for (ushort collection = 0; collection <= device.ContactCollections && !haveSample; collection++)
            {
                haveSample = TryReadAxes(report, length, device, collection, out xNorm, out yNorm);
            }
        }

        if (!haveSample)
        {
            return false;
        }

        x = xNorm;
        y = yNorm;
        return true;
    }

    private static bool TryReadAxes(IntPtr report, uint length, in HidDeviceInfo device, ushort collection, out double x, out double y)
    {
        x = 0;
        y = 0;

        if (Usage(report, length, device, collection, device.X.UsagePage, RawInputNative.HID_USAGE_X) is not { } rawX
            || Usage(report, length, device, collection, device.Y.UsagePage, RawInputNative.HID_USAGE_Y) is not { } rawY)
        {
            return false;
        }

        x = device.X.Normalize(rawX);
        y = device.Y.Normalize(rawY);
        return true;
    }

    private static bool IsSet(IntPtr report, uint length, in HidDeviceInfo device, ushort collection, ushort usage) =>
        Usage(report, length, device, collection, usage) is { } value && value != 0;

    private static uint? Usage(IntPtr report, uint length, in HidDeviceInfo device, ushort collection, ushort usage) =>
        Usage(report, length, device, collection, RawInputNative.HID_USAGE_PAGE_DIGITIZER, usage);

    private static uint? Usage(
        IntPtr report,
        uint length,
        in HidDeviceInfo device,
        ushort collection,
        ushort usagePage,
        ushort usage) =>
        RawInputNative.HidP_GetUsageValue(
            RawInputNative.HIDP_INPUT,
            usagePage,
            collection,
            usage,
            out var value,
            device.Preparsed,
            report,
            length) == RawInputNative.HIDP_STATUS_SUCCESS
            ? value
            : null;
}
