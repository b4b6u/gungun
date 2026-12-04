using System.Linq;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

public sealed class SettingsSearchIndexTests
{
    [Fact]
    public void AnEmptyQueryFindsNothing()
    {
        Assert.Empty(SettingsSearchIndex.Search(string.Empty));
        Assert.Empty(SettingsSearchIndex.Search("   "));
        Assert.Empty(SettingsSearchIndex.Search(null));
    }

    [Fact]
    public void AWordFindsTheSettingItNames()
    {
        var hits = SettingsSearchIndex.Search("glass");

        Assert.Contains(hits, hit => hit.Title == "Glass clarity" && hit.SectionId == "shell");
    }

    [Fact]
    public void TheWordsPeopleActuallyTypeFindIt()
    {
        // Nobody types "Microphone" to find the microphone row, but both have to work.
        Assert.Contains(SettingsSearchIndex.Search("dictation"), hit => hit.SectionId == "privacy");
        Assert.Contains(SettingsSearchIndex.Search("pomodoro"), hit => hit.Title == "Default timer");
        Assert.Contains(SettingsSearchIndex.Search("ttf"), hit => hit.Title == "Custom font");
    }

    [Fact]
    public void EveryWordHasToMatch()
    {
        var both = SettingsSearchIndex.Search("glass clarity");

        Assert.Contains(both, hit => hit.Title == "Glass clarity");
        Assert.DoesNotContain(both, hit => hit.Title == "Glass outlines");
    }

    [Fact]
    public void NonsenseFindsNothing()
    {
        Assert.Empty(SettingsSearchIndex.Search("zzzz"));
    }

    [Fact]
    public void EveryEntryPointsAtARealSection()
    {
        var ids = SettingsSearchIndex.Sections.Select(section => section.Id).ToHashSet();

        foreach (var entry in SettingsSearchIndex.Entries)
        {
            Assert.Contains(entry.SectionId, ids);
        }
    }

    [Fact]
    public void TheRailStartsWithTheCoreSectionInItsShippedOrder()
    {
        // Everything the notch is made of - how it opens, how long a session runs, what the workspace
        // shows - is the first group, and the old Customize view's three pages are inside it.
        var core = SettingsSearchIndex.Sections
            .Where(section => section.Group == "Core")
            .Select(section => section.Id)
            .ToArray();

        // Support leads, because it is the row the rail draws above the first group; then the
        // shell's own page sits between the shortcut-and-startup page and the palette, because
        // "what is my bar made of" comes before "what colour is it".
        Assert.Equal(new[] { "support", "general", "shell", "appearance", "language", "focus", "workspace", "tasks" }, core);
    }

    [Fact]
    public void TheRailHasFourGroups()
    {
        var groups = SettingsSearchIndex.Sections.Select(section => section.Group).Distinct().ToArray();

        Assert.Equal(new[] { "Core", "Sync & Devices", "Tools & Integrations", "System" }, groups);
    }

    [Fact]
    public void ThereIsNoCustomizePageLeft()
    {
        Assert.DoesNotContain(SettingsSearchIndex.Sections, section => section.Id == "customize");
    }

    [Fact]
    public void GivingMoneyIsSearchable()
    {
        Assert.Contains(SettingsSearchIndex.Search("donate"), hit => hit.SectionId == "support");
        Assert.Contains(SettingsSearchIndex.Search("ko-fi"), hit => hit.SectionId == "support");
        Assert.Contains(SettingsSearchIndex.Search("kofi"), hit => hit.SectionId == "support");
    }

    [Fact]
    public void TheNotchControlsAreSearchableFromTheShell()
    {
        Assert.Contains(SettingsSearchIndex.Search("hover"), hit => hit.SectionId == "shell");
        Assert.Contains(SettingsSearchIndex.Search("pill"), hit => hit.SectionId == "shell");
        Assert.Contains(SettingsSearchIndex.Search("clarity"), hit => hit.SectionId == "shell");
    }

    [Fact]
    public void TheShortcutStaysWithTheGeneralPage()
    {
        Assert.Contains(
            SettingsSearchIndex.Search("shortcut"),
            hit => hit.SectionId == "general" && hit.Title == "Open shortcut");
    }

    [Fact]
    public void ArrangingTheCardsIsSearchableFromWorkspace()
    {
        Assert.Contains(SettingsSearchIndex.Search("reorder"), hit => hit.SectionId == "workspace");
        Assert.Contains(SettingsSearchIndex.Search("palette"), hit => hit.Title == "Card colours");
    }

    [Fact]
    public void EverySectionHasSomethingToFind()
    {
        // A section nothing can find would be a page the search can never reach.
        var searchable = SettingsSearchIndex.Entries.Select(entry => entry.SectionId).ToHashSet();

        foreach (var section in SettingsSearchIndex.Sections)
        {
            Assert.Contains(section.Id, searchable);
        }
    }
}
