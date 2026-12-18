using Gungun.Localization;

namespace Gungun.Settings;

/// <summary>One row in the settings sidebar.</summary>
public sealed record SettingsSection(string Id, string Title, string Group);

/// <summary>
/// One searchable setting. The section id is the page it lives on, so a result can take the user
/// straight there and flash the control that matched.
/// </summary>
public sealed record SettingsEntry(
    string SectionId,
    string Title,
    string Description,
    string Keywords);

/// <summary>
/// The catalogue behind "Search settings": every control this window can show, in plain words,
/// with the words people actually type. Free of WinUI types so it can be unit tested.
/// </summary>
public static class SettingsSearchIndex
{
    /// <summary>The three headings the rail groups its rows under.</summary>
    private const string Core = "Core";

    private const string SyncGroup = "Sync & Devices";

    private const string Tools = "Tools & Integrations";

    private const string SystemGroup = "System";

    public static readonly IReadOnlyList<SettingsSection> Sections = new[]
    {
        // Everything the notch itself is made of: how it opens, how long a session runs, what the
        // workspace shows. This is where the old Customize view lives now.
        // The rail's first row, above the groups: the month's funding bar, the ways to give and the
        // people who have. It is not a preference, which is exactly why it is not in a group.
        new SettingsSection("support", "Support development", Core),
        new SettingsSection("general", "General", Core),
        new SettingsSection("shell", "The shell", Core),
        new SettingsSection("appearance", "Appearance", Core),
        new SettingsSection("language", "Language", Core),
        new SettingsSection("focus", "Focus & Timer", Core),
        new SettingsSection("workspace", "Workspace & Cards", Core),
        new SettingsSection("tasks", "Tasks & NLP", Core),
        new SettingsSection("sync", "Cloud Sync", SyncGroup),
        new SettingsSection("phone", "Gungun on your phone", SyncGroup),
        new SettingsSection("clips", "Clips & Screenshots", Tools),
        new SettingsSection("ai", "AI & MCP Server", Tools),
        new SettingsSection("calendars", "Calendars & Meetings", Tools),
        new SettingsSection("privacy", "Data & Privacy", SystemGroup),
        new SettingsSection("shortcuts", "Keyboard Shortcuts", SystemGroup),
        new SettingsSection("touchpad", "Touchpad", SystemGroup),
        new SettingsSection("updates", "Updates", SystemGroup),
    };

    public static readonly IReadOnlyList<SettingsEntry> Entries = new[]
    {
        // Support
        new SettingsEntry("support", "Development goal", "What this month's support pays for and how far along it is.", "support donate donation sponsor funding goal monthly progress ko-fi kofi"),
        new SettingsEntry("support", "Ko-fi", "The only place to give: a tip, no account needed.", "support donate ko-fi kofi coffee tip one-off gift"),
        new SettingsEntry("support", "Recent supporters", "Who has supported Gungun lately.", "support donors supporters thanks backers"),

        // Appearance
        new SettingsEntry("appearance", "Accent colour", "The colour the notch glass is tinted.", "accent color colour tint swatch blue pink purple theme"),
        new SettingsEntry("appearance", "Custom accent", "Pick any colour; Gungun keeps the glass dark enough to read.", "accent color colour picker custom hex own brand"),
        new SettingsEntry("language", "Language", "The language the interface speaks, out of thirty-two bundled translations.", "language locale translation region native tongue english german french japanese telugu hindi marathi bengali tamil kannada malayalam spanish portuguese chinese korean italian russian indonesian turkish polish dutch swedish norwegian danish finnish czech vietnamese thai ukrainian romanian hungarian system default auto"),
        new SettingsEntry("shell", "Glass clarity", "How much of the desktop shows through the notch glass.", "transparency opacity blur translucent tinted clear glass acrylic mica"),
        new SettingsEntry("shell", "Transparent cards", "Let the desktop show through the workspace cards.", "card transparency translucent glass clear solid"),
        new SettingsEntry("shell", "Glass outlines", "The 1 px decorative edge around the glass.", "border edge outline stroke"),
        new SettingsEntry("appearance", "Theme", "System, light or dark for Gungun's controls.", "dark mode light mode system theme appearance"),
        new SettingsEntry("shell", "App style", "Gungun Glass, Solid Dark or Minimal.", "material finish style solid minimal"),
        new SettingsEntry("appearance", "Use system font", "Use the device's default typeface.", "font typeface typography"),
        new SettingsEntry("appearance", "Custom font", "Import a TTF or OTF file.", "font typeface ttf otf import typography"),
        new SettingsEntry("appearance", "Hero animations", "Animate the notch opening and folding.", "animation motion reduce transitions"),

        // Focus & Timer
        new SettingsEntry("focus", "Default timer", "How long a new focus session runs.", "focus pomodoro timer duration minutes length"),
        new SettingsEntry("focus", "Completion sound", "Play the bird call when a session ends.", "sound chime audio alert timer"),
        new SettingsEntry("focus", "Reminder sound", "Ring when a calendar reminder is due.", "sound chime reminder calendar alert"),
        new SettingsEntry("focus", "Chime volume", "How loud both sounds play.", "volume loudness sound chime"),
        new SettingsEntry("focus", "Expiry tray", "Show the tray when a session runs out.", "expiry tray notification timer"),

        // Tasks & NLP
        new SettingsEntry("tasks", "Quick add", "Type a task in plain words; Gungun reads dates, times and priorities.", "add task parse dates natural language nlp quick"),
        new SettingsEntry("tasks", "Categories", "Rules that colour and group tasks as they arrive.", "categories tags groups colour rules"),
        new SettingsEntry("tasks", "Recurring tasks", "Repeat a task on a schedule.", "repeat recurrence daily weekly recurring"),
        new SettingsEntry("tasks", "Priority", "Which task the workspace puts first.", "priority order sort urgent"),

        // Workspace & cards
        new SettingsEntry("workspace", "Cards", "Which cards the workspace shows, and in what order.", "cards tasks timer notes events show hide reorder drag workspace layout"),
        new SettingsEntry("workspace", "Card resize", "Drag a card's edge to change its width.", "width resize drag column"),
        new SettingsEntry("workspace", "Card colours", "The palette the four cards wear.", "colour color palette cards theme"),

        // Sync
        new SettingsEntry("sync", "Encrypted backup", "Merge and write an encrypted copy in a folder you choose; your sync client uploads it. App preferences travel too, and conflicts wait for your choice.", "cloud sync backup restore merge shared folder onedrive google drive folder passphrase encrypt preferences conflicts"),
        new SettingsEntry("sync", "Sync conflicts", "Choose this PC's copy or the other device's copy when both changed the same item.", "cloud sync conflict resolve keep this pc other device merge"),

        // Phone
        new SettingsEntry("phone", "Phone companion", "Gungun's phone version is not built yet.", "phone mobile android ios companion"),

        // Clips
        new SettingsEntry("clips", "Clips", "What the clip shelf keeps and for how long.", "clips screenshots clipboard images history"),
        new SettingsEntry("clips", "Clip toast", "The little window that confirms a clip.", "toast popup notification clips"),

        // AI & MCP
        new SettingsEntry("ai", "MCP endpoint", "The local address AI clients connect to.", "mcp server ai claude cursor endpoint port http"),
        new SettingsEntry("ai", "Access token", "The bearer token every MCP request needs.", "token key authorization bearer secret mcp"),
        new SettingsEntry("ai", "Activity log", "What AI clients have asked Gungun to do.", "log activity requests mcp"),

        // Calendars
        new SettingsEntry("calendars", "Linked calendar", "Connect Google or Microsoft.", "calendar google microsoft outlook connect link events"),
        new SettingsEntry("calendars", "OAuth client ID", "The desktop client used for the browser sign-in.", "oauth client id tenant microsoft"),
        new SettingsEntry("calendars", "Meeting links", "Open reminders straight into the meeting.", "meeting join zoom teams meet link"),

        // Data & privacy
        new SettingsEntry("privacy", "Microphone", "Whether Gungun may dictate.", "microphone dictation voice privacy"),
        new SettingsEntry("privacy", "Database", "Where tasks, notes and journals are kept.", "database file folder sqlcipher backup data location"),
        new SettingsEntry("privacy", "Permissions & updates", "Calendar access, notifications and the version.", "permissions updates version release notes"),
        new SettingsEntry("privacy", "Reset", "Put the customisation back to shipped values.", "reset restore default clear"),

        // Updates
        new SettingsEntry("updates", "Check for updates", "Ask GitHub whether a newer build has been published.", "update upgrade version release github check newer latest"),
        new SettingsEntry("updates", "Update mode", "Whether a new version downloads quietly or waits for you.", "automatic manual update download background install"),
        new SettingsEntry("updates", "Current version", "The build of Gungun you are running now.", "version build about release number"),

        // General
        new SettingsEntry("general", "Open shortcut", "The chord that opens the notch from anywhere.", "hotkey shortcut keyboard alt n open close change rebind"),
        new SettingsEntry("shell", "Open on hover", "Open the notch by touching the top edge.", "hover top edge trigger mouse"),
        new SettingsEntry("shell", "Notch pill", "Always visible, only after a hover, or never.", "pill collapsed handle visible hidden show hide always hover"),
        new SettingsEntry("general", "Wrap-up time", "The hour the end-of-day sheet opens itself.", "end of day wrap new day hour evening prompt"),
        new SettingsEntry("general", "Day rollover", "The hour a late session still counts as the evening before.", "rollover midnight day boundary 3am late night evening"),
        new SettingsEntry("general", "Wrap up now", "Open the end-of-day sheet without waiting for it.", "wrap up journal evening now immediately"),
        new SettingsEntry("general", "Start with Windows", "Gungun waits in the tray.", "startup boot login launch windows"),
        new SettingsEntry("general", "Show the tour again", "Replay the welcome tour.", "tour onboarding welcome replay show again walkthrough guide"),

        // Shortcuts
        new SettingsEntry("shortcuts", "Open the notch", "The global shortcut that opens and closes it.", "hotkey shortcut keyboard alt n open close"),
        new SettingsEntry("shortcuts", "Escape", "Closes the notch without choosing anything.", "escape esc close dismiss keyboard"),

        // Touchpad edge slide
        new SettingsEntry("touchpad", "Touchpad Edge-Slide", "Slide the pad's edges for brightness and volume.", "touchpad trackpad edge slide brightness volume gesture swipe hardware"),
        new SettingsEntry("touchpad", "Edge zone width", "How wide the band a slide may start in is.", "zone width edge band margin deadzone start"),
        new SettingsEntry("touchpad", "Sensitivity", "How far a slide has to travel to move the level.", "sensitivity speed step scale"),
        new SettingsEntry("touchpad", "Invert direction", "Slide down to increase the level.", "invert reverse direction up down"),
        new SettingsEntry("touchpad", "Swap sides", "Left for volume, right for brightness.", "swap sides left right mirror"),
        new SettingsEntry("touchpad", "Notch HUD", "Show the monochrome level pill while sliding.", "hud pill notch overlay percentage feedback"),
    };

    /// <summary>
    /// Every entry that mentions every word of the query. Empty or blank queries return nothing;
    /// a query with no hits returns nothing rather than the whole list, so the sidebar can say so.
    /// </summary>
    public static IReadOnlyList<SettingsEntry> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<SettingsEntry>();
        }

        var words = query.ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var hits = new List<SettingsEntry>();
        foreach (var entry in Entries)
        {
            var haystack = (entry.Title + " " + entry.Description + " " + entry.Keywords + " " + SectionTitle(entry.SectionId))
                .ToLowerInvariant();

            var all = true;
            foreach (var word in words)
            {
                if (!haystack.Contains(word, StringComparison.Ordinal))
                {
                    all = false;
                    break;
                }
            }

            if (all)
            {
                hits.Add(entry);
            }
        }

        return hits;
    }

    /// <summary>The section's name in the active language, or the table's English when untranslated.</summary>
    public static string SectionTitle(string sectionId)
    {
        var english = Sections
            .FirstOrDefault(section => string.Equals(section.Id, sectionId, StringComparison.Ordinal))?.Title
            ?? "Settings";

        return Strings.Get($"settings.section.{sectionId}.title", english);
    }

    /// <summary>A rail heading ("Core", "Sync & Devices") in the active language.</summary>
    public static string GroupTitle(string group) =>
        Strings.Get($"settings.group.{group.ToLowerInvariant().Replace(" & ", "-and-").Replace(' ', '-')}", group);
}
