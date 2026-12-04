namespace Gungun.Settings;

/// <summary>
/// Which drawing the rail asks for. One per section, plus the magnifier search results carry.
/// </summary>
/// <remarks>
/// It lives here, away from the drawing code, because the rail's catalogue is a data table the
/// tests read: an entry that names a glyph the artist never drew should fail a test, not compile
/// into a blank tile.
/// </remarks>
public enum SettingsGlyph
{
    Gear,
    Palette,
    Timer,
    Dashboard,
    Checklist,
    Cloud,
    Phone,
    Clip,
    Bot,
    Calendar,
    Shield,
    Keyboard,
    Touchpad,
    Notch,

    /// <summary>The language row: a globe, because the list is thirty-two of them.</summary>
    Globe,
    Search,

    /// <summary>The support page: a heart, because the row is a thank-you before it is a form.</summary>
    Heart,

    /// <summary>The updates row: an arrow into a tray, which is a download.</summary>
    Update,
}
