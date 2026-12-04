using Gungun.Services.Displays;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Coming back from a full-screen app must not invent a surface: whatever was on screen before
/// is what returns, and nothing returns while something still covers the display.
/// </summary>
public sealed class OverlayRestoreTests
{
    [Fact]
    public void AnExpandedWorkspaceComesBackExpanded()
    {
        Assert.Equal(
            OverlayMode.Expanded,
            OverlayRestore.AfterFullscreen(OverlayMode.Expanded, stillObscured: false, pillEnabled: true));
    }

    [Fact]
    public void APillComesBackAPill()
    {
        Assert.Equal(
            OverlayMode.Pill,
            OverlayRestore.AfterFullscreen(OverlayMode.Pill, stillObscured: false, pillEnabled: true));
    }

    [Fact]
    public void NothingShowsWhileSomethingStillCoversTheDisplay()
    {
        Assert.Equal(
            OverlayMode.Hidden,
            OverlayRestore.AfterFullscreen(OverlayMode.Expanded, stillObscured: true, pillEnabled: true));
        Assert.Equal(
            OverlayMode.Hidden,
            OverlayRestore.AfterFullscreen(OverlayMode.Pill, stillObscured: true, pillEnabled: true));
    }

    [Fact]
    public void APillTurnedOffWhileAwayStaysAway()
    {
        Assert.Equal(
            OverlayMode.Hidden,
            OverlayRestore.AfterFullscreen(OverlayMode.Pill, stillObscured: false, pillEnabled: false));
    }

    [Fact]
    public void AnExpandedWorkspaceSurvivesThePillBeingSwitchedOff()
    {
        // The expanded sheet is not the pill; turning the pill off must not close it.
        Assert.Equal(
            OverlayMode.Expanded,
            OverlayRestore.AfterFullscreen(OverlayMode.Expanded, stillObscured: false, pillEnabled: false));
    }

    [Fact]
    public void AWindowThatWasAlreadyHiddenStaysHidden()
    {
        Assert.Equal(
            OverlayMode.Hidden,
            OverlayRestore.AfterFullscreen(OverlayMode.Hidden, stillObscured: false, pillEnabled: true));
    }

    [Fact]
    public void OnlyThePillAndTheSheetCountAsShowing()
    {
        Assert.False(OverlayRestore.ShowsWindow(OverlayMode.Hidden));
        Assert.True(OverlayRestore.ShowsWindow(OverlayMode.Pill));
        Assert.True(OverlayRestore.ShowsWindow(OverlayMode.Expanded));
    }
}
