using System.Text.RegularExpressions;

namespace Gungun.Services.Calendar;

/// <summary>A joinable meeting found in an event's text, and how to open it.</summary>
public sealed record MeetingLink(string Url, string Provider)
{
    /// <summary>"Join Zoom", "Join Teams"... the label on the button.</summary>
    public string JoinLabel => Provider switch
    {
        "Zoom" => "Join Zoom",
        "Teams" => "Join Teams",
        "Google Meet" => "Join Meet",
        _ => "Join meeting",
    };

    /// <summary>
    /// The best way in. Zoom has a documented desktop scheme for numeric meeting ids, which opens
    /// the installed client instead of a browser tab; everything else uses https, where the
    /// provider's own app takes over if it is installed and the browser is a fine fallback.
    /// </summary>
    public Uri LaunchUri
    {
        get
        {
            var numeric = Regex.Match(Url, @"zoom\.us/j/(\d{6,})", RegexOptions.IgnoreCase);
            if (Provider == "Zoom" && numeric.Success)
            {
                return new Uri($"zoommtg://zoom.us/join?action=join&confno={numeric.Groups[1].Value}");
            }

            if (Provider == "Teams")
            {
                return new Uri(Url.Replace("https://", "msteams://", StringComparison.OrdinalIgnoreCase));
            }

            return new Uri(Url);
        }
    }
}

/// <summary>
/// Finds meeting links in what a calendar actually gives us: the location line, the notes, and
/// sometimes the title. Kept free of UI so the patterns can be tested.
/// </summary>
public static class MeetingLinks
{
    private static readonly (string Provider, string Pattern)[] Patterns =
    {
        ("Zoom", @"https?://[\w.-]*zoom\.us/(?:j|my|s|w)/[^\s<>""']+"),
        ("Teams", @"https?://(?:teams\.microsoft\.com|teams\.live\.com)/l/meetup-join/[^\s<>""']+"),
        ("Google Meet", @"https?://meet\.google\.com/[a-z0-9-]{6,}[^\s<>""']*"),
        ("Calendly", @"https?://(?:[\w.-]*\.)?calendly\.com/[^\s<>""']+"),
        ("Cal.com", @"https?://(?:[\w.-]*\.)?cal\.com/[^\s<>""']+"),
    };

    /// <summary>
    /// The first recognizable meeting URL, from the most specific place first: a location line is
    /// deliberate, notes are where conferencing tools paste their links, and a title is a long shot.
    /// </summary>
    public static MeetingLink? Detect(string? subject, string? location, string? notes)
    {
        foreach (var text in new[] { location, notes, subject })
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            foreach (var (provider, pattern) in Patterns)
            {
                var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    // Trailing punctuation belongs to the sentence, not the URL.
                    var url = match.Value.TrimEnd('.', ',', ')', ']', ';', ':', '"', '\'');
                    return new MeetingLink(url, provider);
                }
            }
        }

        return null;
    }

    /// <summary>Whether an event is close enough to offer its join button.</summary>
    public static bool ShouldOfferJoin(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now) =>
        now >= start.AddMinutes(-5) && now < end;
}
