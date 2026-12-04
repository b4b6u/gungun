namespace Gungun.Services.Media;

/// <summary>
/// The three repeat states a transport bar offers, in the order its button cycles them: off, then
/// everything, then the one track. Kept apart from the system enum so the cycle can be tested.
/// </summary>
internal enum MediaRepeat
{
    Off,
    List,
    Track,
}

/// <summary>
/// The repeat button's arithmetic and wording. Windows' own transport cycles Off → All → One → Off,
/// and the pill does the same so the click order is already familiar.
/// </summary>
internal static class MediaRepeatCycle
{
    internal static MediaRepeat Next(MediaRepeat repeat) => repeat switch
    {
        MediaRepeat.Off => MediaRepeat.List,
        MediaRepeat.List => MediaRepeat.Track,
        _ => MediaRepeat.Off,
    };

    internal static bool IsOn(MediaRepeat repeat) => repeat != MediaRepeat.Off;

    /// <summary>What the button's tooltip says it will do next, which is what a user is asking.</summary>
    internal static string Label(MediaRepeat repeat) => repeat switch
    {
        MediaRepeat.List => "Repeat all — click for one track",
        MediaRepeat.Track => "Repeat one — click to stop repeating",
        _ => "Repeat off — click to repeat all",
    };

    /// <summary>Segoe Fluent glyphs: a loop for all, the same loop with a one for a single track.</summary>
    internal static string Glyph(MediaRepeat repeat) =>
        repeat == MediaRepeat.Track ? "\uE8ED" : "\uE8EE";
}
