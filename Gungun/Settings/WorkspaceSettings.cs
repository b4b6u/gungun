using Gungun.Services;
using System.Text.Json;
using Gungun.Services.Tasks;

namespace Gungun.Settings;

/// <summary>One workspace card: identity plus whether it is currently shown.</summary>
public sealed class CardPreference
{
    public string Id { get; set; } = string.Empty;

    public bool Visible { get; set; } = true;
}

/// <summary>
/// User preferences. Persisted as JSON next to the database (settings.json) so the schema stays
/// independent of the SQLite tables - a preference change can never corrupt task data.
/// </summary>
public sealed class WorkspaceSettings
{
    public const string TasksCard = "tasks";
    public const string TimerCard = "timer";
    public const string NotesCard = "notes";
    public const string EventsCard = "events";

    /// <summary>Alt+N, the shipping gesture.</summary>
    public const int DefaultHotKeyModifiers = 0x0001;

    public const int DefaultHotKeyKey = 0x4E;

    public List<CardPreference> Cards { get; set; } = CreateDefaultCards();

    public int DefaultFocusMinutes { get; set; } = 25;

    /// <summary>
    /// Whether a finished focus session plays the bird call. This is the single completion
    /// signal; the timer service itself plays nothing.
    /// </summary>
    public bool CompletionSound { get; set; } = true;

    /// <summary>
    /// Whether a due calendar reminder rings. Independent of <see cref="CompletionSound"/> so
    /// either signal can be silenced without touching the other.
    /// </summary>
    public bool ReminderSound { get; set; } = true;

    /// <summary>Chime loudness for both sounds, 0-100; 0 is silent.</summary>
    public int ChimeVolume { get; set; } = 80;

    /// <summary>Whether 00:00 may drop the compact expiry tray. The chime is unaffected.</summary>
    public bool ExpiryTray { get; set; } = true;

    /// <summary>The extend chip last chosen on the tray (5, 10 or 15 minutes).</summary>
    public int ExtendMinutes { get; set; } = 5;

    /// <summary>Win32 modifier mask for the open gesture (MOD_ALT / MOD_CONTROL / MOD_SHIFT / MOD_WIN).</summary>
    public int HotKeyModifiers { get; set; } = DefaultHotKeyModifiers;

    /// <summary>Virtual-key code for the open gesture.</summary>
    public int HotKeyKey { get; set; } = DefaultHotKeyKey;

    /// <summary>
    /// The hour the wrap-up sheet offers itself. Evening hours only - the small hours are the
    /// rollover's business, and a prompt at 3 AM is not a wrap-up.
    /// </summary>
    public int DayEndHour { get; set; } = DayBoundary.DefaultDayEndHour;

    /// <summary>Hour the day rolls over, so work done at 1 AM still belongs to the evening before.</summary>
    public int RolloverHour { get; set; } = DayBoundary.DefaultRolloverHour;

    /// <summary>
    /// Day key of the last automatic wrap-up prompt (see <see cref="DayBoundary.DayKey"/>). Stored
    /// so a restart at 9:30 PM does not offer the same evening twice.
    /// </summary>
    public string LastWrapPromptDay { get; set; } = string.Empty;

    /// <summary>Whether entering the top-edge trigger zone opens the workspace.</summary>
    public bool HoverToOpen { get; set; } = true;

    /// <summary>
    /// Whether the touchpad's edges drive brightness and volume. Off is the shipping default: the
    /// listener registers for raw input only while this is on, so an untouched feature costs nothing.
    /// </summary>
    public bool TouchpadEdge { get; set; }

    /// <summary>
    /// How wide the edge band is, as a percentage of the pad's width (5-20). A finger has to start
    /// inside it; drifting onto the edge from the middle never counts.
    /// </summary>
    public int TouchpadZoneWidth { get; set; } = 10;

    /// <summary>1 low, 2 medium, 3 high: how much a full traverse of the pad moves the level.</summary>
    public int TouchpadSensitivity { get; set; } = 2;

    /// <summary>Whether sliding down raises the level. Off means up raises it.</summary>
    public bool TouchpadInvert { get; set; }

    /// <summary>Whether the left edge drives volume and the right edge brightness.</summary>
    public bool TouchpadSwapSides { get; set; }

    /// <summary>Whether the monochrome level pill is drawn in the idle notch.</summary>
    public bool TouchpadHud { get; set; } = true;

    /// <summary>
    /// True once the first-run workspace has been written, or deliberately skipped because this
    /// profile already had tasks. It outlives <see cref="Reset"/>, so clearing the starter rows is
    /// a decision the app remembers instead of one it undoes on the next launch.
    /// </summary>
    public bool FirstRunSeeded { get; set; }

    /// <summary>
    /// Whether the first-run tour has been finished or skipped. Null in a settings file written
    /// before the tour existed: a new profile sets it to false so the tour opens once, and a
    /// profile that predates the tour sets it to true so an upgrade is not greeted as a new install.
    /// </summary>
    public bool? OnboardingDone { get; set; }

    /// <summary>Whether the collapsed notch pill is shown. Off keeps Gungun entirely hidden.</summary>
    public bool ShowPill { get; set; } = true;

    /// <summary>
    /// Whether the folded pill is also there before anything wakes it. On, Gungun is visible from
    /// launch and stays visible between uses; off, it appears the first time the top edge is touched
    /// and then stays. The third state - never - is <see cref="ShowPill"/> switched off.
    /// </summary>
    public bool PillAlways { get; set; }

    /// <summary>
    /// Shared secret every local MCP request must send. It is no longer stored here: the token lives
    /// DPAPI-sealed in mcp.token, and this property is kept only so an older settings file can be
    /// read once, adopted, and blanked. See McpTokenStore.
    /// </summary>
    public string McpToken { get; set; } = string.Empty;

    /// <summary>
    /// Whether the loopback MCP listener exists at all. Off by default: a task-list endpoint is
    /// something a person turns on deliberately.
    /// </summary>
    public bool McpEnabled { get; set; }

    /// <summary>
    /// How updates arrive: <see cref="UpdateModes.Manual"/> by default, or
    /// <see cref="UpdateModes.Automatic"/>. Kept as a string so settings.json stays readable and a
    /// value a future build invented can be repaired on load instead of breaking the pane.
    /// </summary>
    public string UpdateMode { get; set; } = UpdateModes.Manual;

    /// <summary>
    /// When the updater last asked GitHub, in UTC. A background look inside the six-hour window is
    /// skipped, so a machine restarted five times in an afternoon contacts GitHub once.
    /// </summary>
    public DateTime? LastUpdateCheckUtc { get; set; }

    /// <summary>
    /// The version of Gungun that last ran on this profile, such as "1.0.1". Empty on a settings
    /// file written before the app recorded it. A launch whose running build is newer shows the
    /// short "What's new" note once and then stores the new version here.
    /// </summary>
    public string LastRunVersion { get; set; } = string.Empty;

    /// <summary>
    /// The folder the user picked for encrypted backups. Gungun writes one snapshot there; a sync
    /// client the user already runs (OneDrive, Google Drive for desktop, ...) moves it off the PC.
    /// Empty until the user chooses a folder.
    /// </summary>
    public string BackupFolder { get; set; } = string.Empty;

    /// <summary>When the last encrypted backup was written, in UTC; null when none has been.</summary>
    public DateTime? LastBackupUtc { get; set; }

    /// <summary>When the last shared-folder sync finished, in UTC; null when none has been.</summary>
    public DateTime? LastSyncUtc { get; set; }

    /// <summary>The error from the last failed shared-folder sync, or empty after a success.</summary>
    public string LastSyncError { get; set; } = string.Empty;

    /// <summary>
    /// Whether Gungun syncs the shared folder on start. Off by default: the shared folder must be
    /// up to date first, or a stale copy can win. The passphrase must also be remembered on this PC.
    /// </summary>
    public bool AutoSyncOnStart { get; set; }

    /// <summary>
    /// Whether Gungun writes an encrypted backup when the window closes. Off by default. It needs a
    /// backup folder and a passphrase remembered on this PC, so it does not run without both.
    /// </summary>
    public bool AutoBackupOnExit { get; set; }

    /// <summary>Code set on exit when the automatic backup did not run; shown once on the next launch.</summary>
    public string BackupExitNotice { get; set; } = string.Empty;

    /// <summary>The error text for a failed exit backup, kept with <see cref="BackupExitNotice"/>.</summary>
    public string BackupExitError { get; set; } = string.Empty;

    /// <summary>
    /// Local UTC ticks of the last preferences write. Shared-folder sync compares this with the
    /// timestamp on the database's Preferences row so a synced copy is applied once, not on every
    /// launch. It is not part of the synced preferences themselves.
    /// </summary>
    public long PreferencesUpdatedAt { get; set; }

    public const string BackupExitNoFolder = "no-folder";
    public const string BackupExitNoPassphrase = "no-passphrase";
    public const string BackupExitNoKey = "no-key";
    public const string BackupExitFailed = "failed";

    /// <summary>Public OAuth client id for the linked calendar (never a secret).</summary>
    public string CalendarClientId { get; set; } = string.Empty;

    /// <summary>Microsoft tenant: "common", a tenant id or a domain.</summary>
    public string CalendarTenant { get; set; } = "common";

    /// <summary>
    /// Which look the app wears: Paper, Meadow, Sunset or Midnight. One of the ids in
    /// <see cref="ThemeIds.All"/>; anything else falls back to Paper on load.
    /// </summary>
    public string Theme { get; set; } = ThemeIds.Default;

    /// <summary>
    /// How much of the desktop shows through the notch: 0 is the opaque tint the app has always
    /// shipped, 100 is fully see-through. Only surfaces are affected - the window is never faded, so
    /// text, logos and buttons stay opaque at any setting.
    /// </summary>
    public int GlassClarity { get; set; }

    /// <summary>Whether the thin edge is drawn around the notch's glass.</summary>
    public bool GlassOutlines { get; set; } = true;

    /// <summary>
    /// Whether the cards (workspace, week, insights) are allowed to show the desktop
    /// through them. Off paints them fully opaque whatever <see cref="CardClarity"/> says, so the
    /// switch is the master rather than a second slider.
    /// </summary>
    public bool CardGlass { get; set; } = true;

    /// <summary>
    /// How clear the cards are, 0 (solid) to 100. Only read while CardGlass is on. The default is
    /// solid so the authored Paper card hues render exactly on a new profile; the liquid-glass
    /// shell and rim still ship on, and the slider can add transparency later.
    /// </summary>
    public int CardClarity { get; set; } = 0;


    /// <summary>Which accent tints the glass; a swatch id, or "custom".</summary>
    public string Accent { get; set; } = AppearanceIds.DefaultAccent;

    /// <summary>
    /// The user's own accent as #RRGGBB, read only while <see cref="Accent"/> is custom. Kept as a
    /// string so settings.json stays readable and hand-editable; anything unparseable falls back to
    /// the default accent rather than to a colour nobody asked for.
    /// </summary>
    public string AccentCustom { get; set; } = string.Empty;

    /// <summary>liquidglass, glass, solid or minimal: the shipped finish is liquid glass.</summary>
    public string AppStyle { get; set; } = AppearanceIds.DefaultStyle;

    /// <summary>The name on the settings profile row; empty means the Windows account name.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>A picture copied into the Gungun folder for the profile avatar; empty for the initial.</summary>
    public string PhotoPath { get; set; } = string.Empty;

    /// <summary>system, light or dark for the app's control chrome.</summary>
    public string AppTheme { get; set; } = AppearanceIds.DefaultMode;

    /// <summary>Whether the app's own typeface is used rather than an imported font.</summary>
    public bool UseSystemFont { get; set; } = true;

    /// <summary>Whether opening and folding the notch is animated.</summary>
    public bool HeroAnimations { get; set; } = true;

    /// <summary>Full path of an imported TTF/OTF, kept beside the database; empty when none is.</summary>
    public string CustomFontPath { get; set; } = string.Empty;

    /// <summary>
    /// The interface language: "auto" to follow Windows, or one of the tags in
    /// Localization.LocaleRegistry. Kept as a string so settings.json stays readable, and a tag this
    /// build does not ship can be repaired on load rather than break a switch.
    /// </summary>
    public string Language { get; set; } = Localization.LocaleRegistry.AutoCode;

    public static List<CardPreference> CreateDefaultCards() =>
        new()
        {
            new CardPreference { Id = TasksCard, Visible = true },
            new CardPreference { Id = TimerCard, Visible = true },
            new CardPreference { Id = NotesCard, Visible = true },
            new CardPreference { Id = EventsCard, Visible = true },
        };

    /// <summary>The preferences that travel with shared-folder sync. Device-only settings stay local.</summary>
    public SyncedPreferences CreateSyncedPreferences() =>
        new()
        {
            Cards = Cards.Select(card => new CardPreference { Id = card.Id, Visible = card.Visible }).ToList(),
            DefaultFocusMinutes = DefaultFocusMinutes,
            CompletionSound = CompletionSound,
            ReminderSound = ReminderSound,
            ChimeVolume = ChimeVolume,
            ExpiryTray = ExpiryTray,
            ExtendMinutes = ExtendMinutes,
            HotKeyModifiers = HotKeyModifiers,
            HotKeyKey = HotKeyKey,
            DayEndHour = DayEndHour,
            RolloverHour = RolloverHour,
            HoverToOpen = HoverToOpen,
            TouchpadEdge = TouchpadEdge,
            TouchpadZoneWidth = TouchpadZoneWidth,
            TouchpadSensitivity = TouchpadSensitivity,
            TouchpadInvert = TouchpadInvert,
            TouchpadSwapSides = TouchpadSwapSides,
            TouchpadHud = TouchpadHud,
            ShowPill = ShowPill,
            PillAlways = PillAlways,
            UpdateMode = UpdateMode,
            Theme = Theme,
            GlassClarity = GlassClarity,
            GlassOutlines = GlassOutlines,
            CardGlass = CardGlass,
            CardClarity = CardClarity,
            Accent = Accent,
            AccentCustom = AccentCustom,
            AppStyle = AppStyle,
            AppTheme = AppTheme,
            UseSystemFont = UseSystemFont,
            HeroAnimations = HeroAnimations,
            Language = Language,
        };

    /// <summary>Copies a synced preference set onto this profile and repairs anything out of range.</summary>
    public void ApplySyncedPreferences(SyncedPreferences preferences)
    {
        Cards = preferences.Cards?.Select(card => new CardPreference { Id = card.Id, Visible = card.Visible }).ToList()
            ?? CreateDefaultCards();
        DefaultFocusMinutes = preferences.DefaultFocusMinutes;
        CompletionSound = preferences.CompletionSound;
        ReminderSound = preferences.ReminderSound;
        ChimeVolume = preferences.ChimeVolume;
        ExpiryTray = preferences.ExpiryTray;
        ExtendMinutes = preferences.ExtendMinutes;
        HotKeyModifiers = preferences.HotKeyModifiers;
        HotKeyKey = preferences.HotKeyKey;
        DayEndHour = preferences.DayEndHour;
        RolloverHour = preferences.RolloverHour;
        HoverToOpen = preferences.HoverToOpen;
        TouchpadEdge = preferences.TouchpadEdge;
        TouchpadZoneWidth = preferences.TouchpadZoneWidth;
        TouchpadSensitivity = preferences.TouchpadSensitivity;
        TouchpadInvert = preferences.TouchpadInvert;
        TouchpadSwapSides = preferences.TouchpadSwapSides;
        TouchpadHud = preferences.TouchpadHud;
        ShowPill = preferences.ShowPill;
        PillAlways = preferences.PillAlways;
        UpdateMode = preferences.UpdateMode;
        Theme = preferences.Theme;
        GlassClarity = preferences.GlassClarity;
        GlassOutlines = preferences.GlassOutlines;
        CardGlass = preferences.CardGlass;
        CardClarity = preferences.CardClarity;
        Accent = preferences.Accent;
        AccentCustom = preferences.AccentCustom;
        AppStyle = preferences.AppStyle;
        AppTheme = preferences.AppTheme;
        UseSystemFont = preferences.UseSystemFont;
        HeroAnimations = preferences.HeroAnimations;
        Language = preferences.Language;
        Normalize();
    }

    /// <summary>
    /// Resets the workspace customisation only. The open shortcut and the linked calendar are
    /// deliberately kept: they describe the app's plumbing, not how the cards look.
    /// </summary>
    public void Reset()
    {
        Cards = CreateDefaultCards();
        DefaultFocusMinutes = 25;
        CompletionSound = true;
        ReminderSound = true;
        ChimeVolume = 80;
        ExpiryTray = true;
        ExtendMinutes = 5;
        ShowPill = true;
        PillAlways = false;
        Theme = ThemeIds.Default;
        GlassClarity = 0;
        GlassOutlines = true;
        CardGlass = true;
        CardClarity = 0;
        Accent = AppearanceIds.DefaultAccent;
        AccentCustom = string.Empty;
        AppTheme = AppearanceIds.DefaultMode;
        AppStyle = AppearanceIds.DefaultStyle;
        UseSystemFont = true;
        HeroAnimations = true;
        CustomFontPath = string.Empty;

        // Reset is about the workspace's look. The language is the person's, not the theme's, and
        // taking it away would drop them into another language without being asked.
        Language = Localization.LocaleRegistry.AutoCode;

        // The MCP token is not customisation: resetting the look must not hand the task list to
        // every process that happens to know where the port is.
    }

    /// <summary>Repairs anything a hand-edited or older settings file might be missing.</summary>
    public void Normalize()
    {
        Theme = ThemeIds.Normalize(Theme);
        DayEndHour = Math.Clamp(DayEndHour, DayBoundary.MinDayEndHour, DayBoundary.MaxDayEndHour);
        RolloverHour = Math.Clamp(RolloverHour, DayBoundary.MinRolloverHour, DayBoundary.MaxRolloverHour);
        LastWrapPromptDay = (LastWrapPromptDay ?? string.Empty).Trim();
        if (LastWrapPromptDay.Length > 10)
        {
            LastWrapPromptDay = LastWrapPromptDay[..10];
        }
        // A file written before the ceiling existed can hold 100; the notch has no shape at zero tint,
        // so the value is brought down to the top of the slider rather than left to disagree with it.
        GlassClarity = Math.Clamp(GlassClarity, 0, AppearanceComposition.MaxClarity);
        CardClarity = Math.Clamp(CardClarity, 0, 100);
        Accent = AppearanceIds.NormalizeAccent(Accent);
        AppTheme = AppearanceIds.NormalizeMode(AppTheme);
        AppStyle = AppearanceIds.NormalizeStyle(AppStyle);
        UpdateMode = UpdateModes.Normalize(UpdateMode);
        LastRunVersion = (LastRunVersion ?? string.Empty).Trim();
        if (LastRunVersion.Length > 32)
        {
            LastRunVersion = LastRunVersion[..32];
        }
        if (LastUpdateCheckUtc is { Kind: not DateTimeKind.Utc } stamp)
        {
            // Older files (and a hand edit) may hold a local stamp; the cooldown is UTC arithmetic.
            LastUpdateCheckUtc = stamp.Kind == DateTimeKind.Local
            ? stamp.ToUniversalTime()
            : DateTime.SpecifyKind(stamp, DateTimeKind.Utc);
        }
        DisplayName = (DisplayName ?? string.Empty).Trim();
        if (DisplayName.Length > 40)
        {
            DisplayName = DisplayName[..40];
        }

        PhotoPath = (PhotoPath ?? string.Empty).Trim();
        if (PhotoPath.Length > 512)
        {
            PhotoPath = PhotoPath[..512];
        }
        CustomFontPath = (CustomFontPath ?? string.Empty).Trim();
        if (CustomFontPath.Length > 512)
        {
            CustomFontPath = CustomFontPath[..512];
        }

        // "auto" or a tag we ship; anything else (a typo, a locale from a newer build) becomes auto
        // rather than leaving the app on a language it cannot load.
        Language = Localization.LocaleRegistry.IsSupported(Language) ||
                   string.Equals(Language, Localization.LocaleRegistry.AutoCode, StringComparison.OrdinalIgnoreCase)
            ? Language
            : Localization.LocaleRegistry.AutoCode;

        var known = new[] { TasksCard, TimerCard, NotesCard, EventsCard };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var repaired = new List<CardPreference>();

        foreach (var card in Cards ?? new List<CardPreference>())
        {
            if (card is null || string.IsNullOrWhiteSpace(card.Id) || !known.Contains(card.Id))
            {
                continue;
            }

            if (!seen.Add(card.Id))
            {
                continue;
            }

            repaired.Add(new CardPreference { Id = card.Id, Visible = card.Visible });
        }

        foreach (var id in known)
        {
            if (seen.Add(id))
            {
                repaired.Add(new CardPreference { Id = id, Visible = true });
            }
        }

        Cards = repaired;
        AccentCustom = (AccentCustom ?? string.Empty).Trim();
        if (AccentCustom.Length > 0 && AppearanceAccents.Parse(AccentCustom) is null)
        {
            // A hand-edited or future colour never reaches the shell.
            AccentCustom = string.Empty;
        }

        if (AppearanceIds.IsCustomAccent(Accent) && AccentCustom.Length == 0)
        {
            Accent = AppearanceIds.DefaultAccent;
        }

        DefaultFocusMinutes = Math.Clamp(DefaultFocusMinutes, 1, 180);
        ChimeVolume = Math.Clamp(ChimeVolume, 0, 100);
        TouchpadZoneWidth = (int)Math.Clamp(TouchpadZoneWidth, 5, 20);
        if (TouchpadSensitivity is < 1 or > 3)
        {
            TouchpadSensitivity = 2;
        }

        if (ExtendMinutes is not (5 or 10 or 15))
        {
            ExtendMinutes = 5;
        }

        // A gesture needs at least one modifier and a real key; anything else falls back to Alt+N.
        HotKeyModifiers &= 0x000F;
        if (HotKeyModifiers == 0 || HotKeyKey is < 1 or > 254)
        {
            HotKeyModifiers = DefaultHotKeyModifiers;
            HotKeyKey = DefaultHotKeyKey;
        }

        McpToken = (McpToken ?? string.Empty).Trim();
        if (McpToken.Length > 256)
        {
            McpToken = McpToken[..256];
        }

        BackupFolder = (BackupFolder ?? string.Empty).Trim();
        if (BackupFolder.Length > 512)
        {
            BackupFolder = BackupFolder[..512];
        }

        BackupExitNotice = (BackupExitNotice ?? string.Empty).Trim();
        if (BackupExitNotice.Length > 32)
        {
            BackupExitNotice = BackupExitNotice[..32];
        }

        BackupExitError = (BackupExitError ?? string.Empty).Trim();
        if (BackupExitError.Length > 300)
        {
            BackupExitError = BackupExitError[..300];
        }

        if (LastBackupUtc is { Kind: not DateTimeKind.Utc } backupStamp)
        {
            LastBackupUtc = backupStamp.Kind == DateTimeKind.Local
                ? backupStamp.ToUniversalTime()
                : DateTime.SpecifyKind(backupStamp, DateTimeKind.Utc);
        }

        if (LastSyncUtc is { Kind: not DateTimeKind.Utc } syncStamp)
        {
            LastSyncUtc = syncStamp.Kind == DateTimeKind.Local
                ? syncStamp.ToUniversalTime()
                : DateTime.SpecifyKind(syncStamp, DateTimeKind.Utc);
        }

        LastSyncError = (LastSyncError ?? string.Empty).Trim();
        if (LastSyncError.Length > 300)
        {
            LastSyncError = LastSyncError[..300];
        }

        CalendarClientId = (CalendarClientId ?? string.Empty).Trim();
        if (CalendarClientId.Length > 512)
        {
            CalendarClientId = CalendarClientId[..512];
        }

        CalendarTenant = string.IsNullOrWhiteSpace(CalendarTenant) ? "common" : CalendarTenant.Trim();
        if (CalendarTenant.Length > 253)
        {
            CalendarTenant = CalendarTenant[..253];
        }
    }
}

/// <summary>The app preferences that shared-folder sync carries between devices.</summary>
public sealed class SyncedPreferences
{
    public List<CardPreference> Cards { get; set; } = WorkspaceSettings.CreateDefaultCards();

    public int DefaultFocusMinutes { get; set; } = 25;

    public bool CompletionSound { get; set; } = true;

    public bool ReminderSound { get; set; } = true;

    public int ChimeVolume { get; set; } = 80;

    public bool ExpiryTray { get; set; } = true;

    public int ExtendMinutes { get; set; } = 5;

    public int HotKeyModifiers { get; set; } = WorkspaceSettings.DefaultHotKeyModifiers;

    public int HotKeyKey { get; set; } = WorkspaceSettings.DefaultHotKeyKey;

    public int DayEndHour { get; set; } = DayBoundary.DefaultDayEndHour;

    public int RolloverHour { get; set; } = DayBoundary.DefaultRolloverHour;

    public bool HoverToOpen { get; set; } = true;

    public bool TouchpadEdge { get; set; }

    public int TouchpadZoneWidth { get; set; } = 10;

    public int TouchpadSensitivity { get; set; } = 2;

    public bool TouchpadInvert { get; set; }

    public bool TouchpadSwapSides { get; set; }

    public bool TouchpadHud { get; set; } = true;

    public bool ShowPill { get; set; } = true;

    public bool PillAlways { get; set; }

    public string UpdateMode { get; set; } = UpdateModes.Manual;

    public string Theme { get; set; } = ThemeIds.Default;

    public int GlassClarity { get; set; }

    public bool GlassOutlines { get; set; } = true;

    public bool CardGlass { get; set; } = true;

    public int CardClarity { get; set; }

    public string Accent { get; set; } = AppearanceIds.DefaultAccent;

    public string AccentCustom { get; set; } = string.Empty;

    public string AppStyle { get; set; } = AppearanceIds.DefaultStyle;

    public string AppTheme { get; set; } = AppearanceIds.DefaultMode;

    public bool UseSystemFont { get; set; } = true;

    public bool HeroAnimations { get; set; } = true;

    public string Language { get; set; } = Localization.LocaleRegistry.AutoCode;
}

/// <summary>Loads and saves <see cref="WorkspaceSettings"/>. Failures fall back to defaults.</summary>
internal sealed class SettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _path;

    internal SettingsStore()
    {
        var folder = AppData.Root;

        Directory.CreateDirectory(folder);
        _path = System.IO.Path.Combine(folder, "settings.json");
    }

    internal string Path => _path;

    internal WorkspaceSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return new WorkspaceSettings();
            }

            var json = File.ReadAllText(_path);
            var settings = JsonSerializer.Deserialize<WorkspaceSettings>(json) ?? new WorkspaceSettings();
            settings.Normalize();
            return settings;
        }
        catch (Exception ex)
        {
            Services.AppLogger.Log("Settings could not be read; using defaults", ex);
            return new WorkspaceSettings();
        }
    }

    internal bool TrySave(WorkspaceSettings settings)
    {
        try
        {
            settings.Normalize();
            Services.AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(settings, SerializerOptions));
            return true;
        }
        catch (Exception ex)
        {
            Services.AppLogger.Log("Settings could not be saved", ex);
            return false;
        }
    }
}
