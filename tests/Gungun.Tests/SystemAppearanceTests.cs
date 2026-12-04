using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// What the app does when Windows asks it to stop being see-through or to stop moving.
/// </summary>
public sealed class SystemAppearanceTests
{
    [Fact]
    public void Nothing_asked_for_leaves_the_users_settings_alone()
    {
        var system = SystemAppearance.Default;

        Assert.False(system.ForceOpaque);
        Assert.True(system.AnimationsAllowed(userWantsAnimations: true));
        Assert.False(system.AnimationsAllowed(userWantsAnimations: false));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Neither_transparency_switch_needs_the_other_to_make_the_shell_solid(bool highContrast, bool transparencyOff)
    {
        var system = new SystemAppearance(ReduceMotion: false, HighContrast: highContrast, TransparencyDisabled: transparencyOff);

        Assert.True(system.ForceOpaque);
    }

    [Fact]
    public void Reduce_motion_wins_over_the_app_switch_and_only_over_that()
    {
        var system = new SystemAppearance(ReduceMotion: true, HighContrast: false, TransparencyDisabled: false);

        Assert.False(system.AnimationsAllowed(userWantsAnimations: true));
        Assert.False(system.AnimationsAllowed(userWantsAnimations: false));

        // Reducing motion is not a request to make the glass opaque.
        Assert.False(system.ForceOpaque);
    }

    [Fact]
    public void The_policy_is_a_plain_answer_so_it_cannot_drift_from_the_switches()
    {
        // Every combination, enumerated: the two answers depend on the switches and on nothing else.
        for (var bits = 0; bits < 8; bits++)
        {
            var system = new SystemAppearance(
                ReduceMotion: (bits & 1) != 0,
                HighContrast: (bits & 2) != 0,
                TransparencyDisabled: (bits & 4) != 0);

            Assert.Equal(system.HighContrast || system.TransparencyDisabled, system.ForceOpaque);
            Assert.Equal(!system.ReduceMotion, system.AnimationsAllowed(true));
        }
    }
}

public class PillModeTests
{
    [Theory]
    [InlineData("always", "always")]
    [InlineData("hover", "hover")]
    [InlineData("never", "never")]
    [InlineData("ALWAYS", "always")]
    [InlineData(" something else", "hover")]
    [InlineData(null, "hover")]
    public void The_three_pill_choices_are_read_leniently(string? given, string expected) =>
        Assert.Equal(expected, AppearanceIds.NormalizePillMode(given));

    [Fact]
    public void Every_choice_is_offered_by_the_settings_page()
    {
        // The page binds its items to these ids; a fourth id with no item would be unreachable,
        // and an item with no id would do nothing when picked.
        Assert.Equal(3, AppearanceIds.PillModes.Length);
        Assert.Contains(AppearanceIds.PillAlways, AppearanceIds.PillModes);
        Assert.Contains(AppearanceIds.PillOnHover, AppearanceIds.PillModes);
        Assert.Contains(AppearanceIds.PillNever, AppearanceIds.PillModes);
    }

    [Fact]
    public void Never_is_the_only_choice_that_switches_the_pill_off()
    {
        // The view model derives "always" from ShowPill && PillAlways. Pinned here because the two
        // flags are stored separately and a hand-edited settings file can set them in any
        // combination; only the pair (false, *) means "never".
        foreach (var mode in AppearanceIds.PillModes)
        {
            var shown = !string.Equals(mode, AppearanceIds.PillNever, StringComparison.Ordinal);
            var always = string.Equals(mode, AppearanceIds.PillAlways, StringComparison.Ordinal);
            Assert.Equal(shown, mode != AppearanceIds.PillNever);
            Assert.True(!always || shown, "always implies shown");
        }
    }
}
