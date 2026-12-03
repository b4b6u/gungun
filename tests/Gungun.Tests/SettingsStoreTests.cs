using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Settings are the app's whole notion of state between runs, so the interesting cases are the ones
/// a crash or a hand-edited file produces: a missing file, an unreadable one, and values that are
/// legal JSON but illegal settings.
/// </summary>
public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "gungun-settings-tests",
        Guid.NewGuid().ToString("N"));

    public SettingsStoreTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception)
        {
            // A leftover temp folder is not a test failure.
        }
    }

    [Fact]
    public void Saving_then_loading_returns_the_same_values()
    {
        var store = new SettingsStore(_folder);
        var settings = new WorkspaceSettings
        {
            DefaultFocusMinutes = 45,
            CompletionSound = false,
            ChimeVolume = 35,
            Theme = "midnight",
            CardStyle = CardStyles.Solid,
            GlassClarity = 80,
            ShowPill = false,
            HoverToOpen = false,
            CalendarClientId = "  client-123  ",
            CalendarTenant = "contoso.onmicrosoft.com"
        };

        Assert.True(store.TrySave(settings));

        var loaded = new SettingsStore(_folder).Load();

        Assert.Equal(45, loaded.DefaultFocusMinutes);
        Assert.False(loaded.CompletionSound);
        Assert.Equal(35, loaded.ChimeVolume);
        Assert.Equal("midnight", loaded.Theme);
        Assert.Equal(CardStyles.Solid, loaded.CardStyle);
        Assert.Equal(80, loaded.GlassClarity);
        Assert.False(loaded.ShowPill);
        Assert.False(loaded.HoverToOpen);
        Assert.Equal("client-123", loaded.CalendarClientId); // trimmed on save
        Assert.Equal("contoso.onmicrosoft.com", loaded.CalendarTenant);
    }

    [Fact]
    public void Missing_file_loads_shipped_defaults()
    {
        var settings = new SettingsStore(_folder).Load();

        Assert.Equal(WorkspaceSettings.DefaultHotKeyModifiers, settings.HotKeyModifiers);
        Assert.Equal(WorkspaceSettings.DefaultHotKeyKey, settings.HotKeyKey);
        Assert.Equal(25, settings.DefaultFocusMinutes);
        Assert.Equal(4, settings.Cards.Count);
        Assert.All(settings.Cards, card => Assert.True(card.Visible));
        Assert.Equal(ThemeIds.Default, settings.Theme);
        Assert.Equal(CardStyles.Liquid, settings.CardStyle);
    }

    [Fact]
    public void Unreadable_file_falls_back_to_defaults_instead_of_throwing()
    {
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{ this is not json");

        var settings = new SettingsStore(_folder).Load();

        Assert.Equal(25, settings.DefaultFocusMinutes);
        Assert.Equal(ThemeIds.Default, settings.Theme);
    }

    [Fact]
    public void Save_repairs_out_of_range_values_before_writing()
    {
        var store = new SettingsStore(_folder);
        Assert.True(store.TrySave(new WorkspaceSettings
        {
            DefaultFocusMinutes = 0,
            ChimeVolume = 400,
            GlassClarity = -20,
            ExtendMinutes = 7,
            Theme = "not-a-theme",
            CardStyle = "not-a-style",
            HotKeyModifiers = 0,
            HotKeyKey = 0
        }));

        var loaded = store.Load();

        Assert.Equal(1, loaded.DefaultFocusMinutes);
        Assert.Equal(100, loaded.ChimeVolume);
        Assert.Equal(0, loaded.GlassClarity);
        Assert.Equal(5, loaded.ExtendMinutes);
        Assert.Equal(ThemeIds.Default, loaded.Theme);
        Assert.Equal(CardStyles.Default, loaded.CardStyle);
        Assert.Equal(WorkspaceSettings.DefaultHotKeyModifiers, loaded.HotKeyModifiers);
        Assert.Equal(WorkspaceSettings.DefaultHotKeyKey, loaded.HotKeyKey);
    }

    [Fact]
    public void Normalize_repairs_a_hand_edited_card_list()
    {
        var settings = new WorkspaceSettings
        {
            Cards = new List<CardPreference>
            {
                new() { Id = "tasks", Visible = false },
                new() { Id = "tasks", Visible = true },      // duplicate
                new() { Id = "not-a-card", Visible = true }, // unknown
                new() { Id = string.Empty, Visible = true }, // nameless
            }
        };

        settings.Normalize();

        Assert.Equal(4, settings.Cards.Count);
        Assert.Equal("tasks", settings.Cards[0].Id);
        Assert.False(settings.Cards[0].Visible); // the user's own value survives
        Assert.Equal(
            new[] { "tasks", "timer", "notes", "events" },
            settings.Cards.Select(card => card.Id).ToArray());
        Assert.All(settings.Cards.Skip(1), card => Assert.True(card.Visible));
    }

    [Fact]
    public void Reset_keeps_the_shortcut_and_the_calendar()
    {
        var settings = new WorkspaceSettings
        {
            Theme = "sunset",
            GlassClarity = 10,
            HotKeyModifiers = 0x0002,
            HotKeyKey = 0x4B,
            CalendarClientId = "client-abc",
            CalendarTenant = "contoso.com",
            DefaultFocusMinutes = 90,
        };

        settings.Reset();

        Assert.Equal(ThemeIds.Default, settings.Theme);
        Assert.Equal(55, settings.GlassClarity);
        Assert.Equal(25, settings.DefaultFocusMinutes);
        // Plumbing, not appearance: kept on purpose.
        Assert.Equal(0x0002, settings.HotKeyModifiers);
        Assert.Equal(0x4B, settings.HotKeyKey);
        Assert.Equal("client-abc", settings.CalendarClientId);
        Assert.Equal("contoso.com", settings.CalendarTenant);
    }
}
