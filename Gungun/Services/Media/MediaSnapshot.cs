namespace Gungun.Services.Media;

/// <summary>
/// Everything the transport pill draws, flattened into one immutable value so the window can paint
/// the whole pill from a single snapshot instead of reading six services on every event.
/// </summary>
/// <param name="HasSession">Whether the system has a session at all; the pill hides when it does not.</param>
/// <param name="CanShuffle">Unticked until a player says otherwise: a missing answer is not a "no".</param>
internal sealed record MediaSnapshot(
    bool HasSession,
    string Title,
    string Artist,
    bool IsPlaying,
    MediaRepeat Repeat,
    bool Shuffle,
    bool CanShuffle,
    bool CanPrevious,
    bool CanPlayPause,
    bool CanNext,
    bool CanRepeat)
{
    /// <summary>No session: the pill is collapsed and nothing is asked of the system.</summary>
    internal static readonly MediaSnapshot Empty = new(
        HasSession: false,
        Title: string.Empty,
        Artist: string.Empty,
        IsPlaying: false,
        Repeat: MediaRepeat.Off,
        Shuffle: false,
        CanShuffle: false,
        CanPrevious: false,
        CanPlayPause: false,
        CanNext: false,
        CanRepeat: false);

    /// <summary>Play and pause share one button, so its glyph is whichever action is available next.</summary>
    internal string PlayPauseGlyph => IsPlaying ? PauseGlyph : PlayGlyph;

    internal string PlayPauseLabel => IsPlaying ? "Pause" : "Play";

    /// <summary>"Title — Artist", or whichever half exists, for the pill's own tooltip.</summary>
    internal string Description
    {
        get
        {
            if (Title.Length > 0 && Artist.Length > 0)
            {
                return $"{Title} — {Artist}";
            }

            return Title.Length > 0 ? Title : Artist;
        }
    }

    internal string ShuffleLabel => Shuffle ? "Shuffle is on" : "Shuffle is off";

    /// <summary>Segoe Fluent glyph codes, kept here so the pill and its tests agree on them.</summary>
    internal const string ShuffleGlyph = "\uE8B1";

    internal const string PreviousGlyph = "\uE892";

    internal const string PlayGlyph = "\uE768";

    internal const string PauseGlyph = "\uE769";

    internal const string NextGlyph = "\uE893";
}
