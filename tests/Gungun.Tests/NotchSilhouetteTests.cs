using Gungun.Services.Layout;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The notch silhouette is drawn twice - once in XAML and once as a hit-test - so the maths that
/// decides where the window carries no surface has to agree with the shape the eye sees.
/// </summary>
public class NotchSilhouetteTests
{
    private const double Width = 240;   // the folded pill: 200 body + one ear each side.
    private const double Ear = NotchSilhouette.EarSize;

    [Fact]
    public void Ear_reads_as_a_notch_flare_and_not_as_a_round_corner()
    {
        Assert.Equal(20, NotchSilhouette.EarSize);
        Assert.Equal(28, NotchSilhouette.BodyCornerRadius);
    }

    [Fact]
    public void Window_is_the_body_plus_one_ear_each_side()
    {
        Assert.Equal(240, NotchSilhouette.WindowWidth(200));
        Assert.Equal(1040, NotchSilhouette.WindowWidth(1000));
        Assert.Equal(200, NotchSilhouette.BodyWidth(240));
    }

    [Fact]
    public void A_collapsed_body_still_leaves_room_for_both_ears()
    {
        Assert.Equal(41, NotchSilhouette.WindowWidth(0));
        Assert.Equal(1, NotchSilhouette.BodyWidth(0));
    }

    [Fact]
    public void The_body_itself_is_never_click_through()
    {
        Assert.False(NotchSilhouette.IsTransparentAt(Ear, 0, Width));
        Assert.False(NotchSilhouette.IsTransparentAt(Width / 2, 0, Width));
        Assert.False(NotchSilhouette.IsTransparentAt(Width - Ear - 0.01, 12, Width));
    }

    [Fact]
    public void The_bite_under_each_flare_is_click_through()
    {
        Assert.True(NotchSilhouette.IsTransparentAt(5, 10, Width));
        Assert.True(NotchSilhouette.IsTransparentAt(4, 16, Width));
        Assert.True(NotchSilhouette.IsTransparentAt(Width - 5, 10, Width));
        Assert.True(NotchSilhouette.IsTransparentAt(Width - 4, 16, Width));
    }

    [Fact]
    public void The_flare_where_it_meets_the_body_is_not_click_through()
    {
        // Just inside the body edge the surface is at its deepest, so the flare is solid there.
        Assert.False(NotchSilhouette.IsTransparentAt(Ear - 1, 12, Width));
        Assert.False(NotchSilhouette.IsTransparentAt(Width - Ear - 1, 12, Width));
    }

    [Fact]
    public void The_boundary_of_the_bite_counts_as_surface()
    {
        // Distance from the outer bottom corner is exactly the ear size, so the point is on the arc.
        Assert.False(NotchSilhouette.IsTransparentAt(0, 0, Width));
        Assert.False(NotchSilhouette.IsTransparentAt(Ear, Ear, Width));
        Assert.True(NotchSilhouette.IsTransparentAt(0, Ear - 0.5, Width));
    }

    [Fact]
    public void Below_the_flare_only_the_margin_is_left()
    {
        // The pill is 30 tall: 20 of flare, then 10 of bare margin either side of the body.
        Assert.True(NotchSilhouette.IsTransparentAt(4, 25, Width));
        Assert.True(NotchSilhouette.IsTransparentAt(Width - 4, 25, Width));
        Assert.False(NotchSilhouette.IsTransparentAt(Ear + 1, 25, Width));
    }

    [Fact]
    public void A_degenerate_window_shape_never_swallows_clicks()
    {
        Assert.False(NotchSilhouette.IsTransparentAt(2, 2, Width, earSize: 0));
        Assert.False(NotchSilhouette.IsTransparentAt(2, 2, 0));
    }

    [Fact]
    public void One_outline_carries_the_flares_the_body_and_the_bottom()
    {
        var steps = NotchSilhouette.Outline(Width, 30, 15);

        // Along the top from the lip, across the right flare, down the body and round the bottom.
        Assert.Equal(10, steps.Count);
        Assert.Equal((0, NotchSilhouette.TopLip), (steps[0].X, steps[0].Y));
        Assert.Equal((Width, 0), (steps[2].X, steps[2].Y));

        // The flares are concave arcs of the ear's radius, meeting the body at the body's edge.
        Assert.True(steps[3].IsArc);
        Assert.Equal(Ear, steps[3].Radius);
        Assert.False(steps[3].Clockwise);
        Assert.Equal((Width - Ear, Ear), (steps[3].X, steps[3].Y));
        Assert.Equal((Ear, Ear), (steps[8].X, steps[8].Y));
        Assert.Equal((0, 0), (steps[9].X, steps[9].Y));

        // The bottom corners follow the surface's own radius.
        Assert.Equal(15, steps[5].Radius);
        Assert.True(steps[5].Clockwise);
    }

    [Fact]
    public void An_inset_outline_sits_inside_the_same_shape()
    {
        // One DIP in, the bite's radius grows so the arc still meets the top edge and the body edge.
        var steps = NotchSilhouette.Outline(Width, 30, 15, inset: 1);

        Assert.Equal(1, steps[0].Y);
        Assert.Equal(8.944, steps[0].X, 3);
        Assert.Equal((Width - Ear - 1, Ear), (steps[2].X, steps[2].Y));
        Assert.Equal(Ear + 1, steps[2].Radius);
    }

    [Fact]
    public void The_header_wash_stops_short_of_the_bottom_and_keeps_the_flares()
    {
        var steps = NotchSilhouette.Band(Width, 384, 72);

        Assert.Equal((0, 0), (steps[0].X, steps[0].Y));
        Assert.Equal((Width - Ear, 72), (steps[3].X, steps[3].Y));
        Assert.Equal((Ear, 72), (steps[4].X, steps[4].Y));

        // A band deeper than the surface is clamped to the surface instead of overhanging it.
        Assert.Equal(30, NotchSilhouette.Band(Width, 30, 400)[3].Y);
    }

    // ======================================================================================
    // The hit-test, in screen pixels
    // ======================================================================================

    /// <summary>The pill as it is anchored to the primary display at 100 %.</summary>
    private const int PillW = 240;

    private const int PillH = 30;

    [Fact]
    public void A_click_on_the_pill_is_not_transparent()
    {
        // Middle of the body, which is where the wordmark and the tabs sit.
        Assert.False(NotchSilhouette.IsTransparentAtScreenPoint(960, 15, 840, 0, PillW, PillH, 1.0));
        Assert.False(NotchSilhouette.IsTransparentAtScreenPoint(840, 0, 840, 0, PillW, PillH, 1.0));
    }

    [Fact]
    public void The_bites_beside_the_ears_are_transparent()
    {
        // Inside the left ear square, under the outer edge: the quarter disc that makes the flare.
        Assert.True(NotchSilhouette.IsTransparentAtScreenPoint(842, 18, 840, 0, PillW, PillH, 1.0));

        // Below the flare there is no surface at all.
        Assert.True(NotchSilhouette.IsTransparentAtScreenPoint(845, 29, 840, 0, PillW, PillH, 1.0));
    }

    [Fact]
    public void A_shell_anchored_at_a_negative_x_still_hit_tests_its_own_body()
    {
        // The display to the left of the primary starts at -1920, so every screen point on it is
        // negative. Folding one of those into the ear's bite is what made the shell unclickable.
        const int Left = -1080;

        // The body is the window minus one ear on each side; the ears are the flare.
        for (var x = Left + (int)Ear; x < Left + PillW - (int)Ear; x += 7)
        {
            Assert.False(
                NotchSilhouette.IsTransparentAtScreenPoint(x, 15, Left, 0, PillW, PillH, 1.0),
                $"x={x} is on the pill body");
        }

        // The flares are still flares over there.
        Assert.True(NotchSilhouette.IsTransparentAtScreenPoint(Left + 2, 18, Left, 0, PillW, PillH, 1.0));
    }

    [Fact]
    public void A_point_outside_the_window_is_never_claimed_as_a_bite()
    {
        // Not ours to judge: answering "transparent" here is how a click landed on the window
        // underneath instead of being handled by the app that owns the point.
        Assert.False(NotchSilhouette.IsTransparentAtScreenPoint(839, 15, 840, 0, PillW, PillH, 1.0));
        Assert.False(NotchSilhouette.IsTransparentAtScreenPoint(1081, 15, 840, 0, PillW, PillH, 1.0));
        Assert.False(NotchSilhouette.IsTransparentAtScreenPoint(960, 31, 840, 0, PillW, PillH, 1.0));
        Assert.False(NotchSilhouette.IsTransparentAtScreenPoint(960, -1, 840, 0, PillW, PillH, 1.0));
    }

    [Fact]
    public void Fractional_scaling_keeps_the_body_clickable()
    {
        // 125 %: a 300 px window is 240 DIPs, and the same window-local point must answer the same.
        // Screen 900 + (120 DIPs * 1.25) is the middle of the body.
        Assert.False(NotchSilhouette.IsTransparentAtScreenPoint(1050, 18, 900, 0, 300, 38, 1.25));

        // Screen 900 + (2 DIPs * 1.25) is inside the left flare's bite.
        Assert.True(NotchSilhouette.IsTransparentAtScreenPoint(903, 22, 900, 0, 300, 38, 1.25));
    }

    [Fact]
    public void A_collapsed_or_unmeasured_window_is_never_transparent()
    {
        Assert.False(NotchSilhouette.IsTransparentAtScreenPoint(0, 0, 0, 0, 0, 0, 1.0));
        Assert.False(NotchSilhouette.IsTransparentAtScreenPoint(0, 0, 0, 0, 240, 30, 0));
    }
}
