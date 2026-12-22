using Hammock.Evaluation;
using Hammock.Services.Design;

namespace Hammock.Services.Tests.Design;

/// <summary>Smart snapping (canvas batch, step 5): spacing, sizes, and points lined up with points.</summary>
public sealed class SmartSnapTests
{
    private const double Reach = 3;

    private static SnapLines Lines(params RectD[] boxes) => new SnapLines([], []) { Boxes = boxes };

    [Fact]
    public void A_box_moved_between_two_others_snaps_to_the_middle_and_shows_both_equal_gaps()
    {
        var lines = Lines(new RectD(0, 0, 10, 10), new RectD(50, 0, 10, 10));

        var snap = Snap.Moving(new RectD(24, 2, 10, 10), lines, Reach);

        Assert.Equal(1, snap.Dx, 6);
        Assert.Equal([15.0, 15.0], snap.Measures.Where(m => m.From.Y == m.To.Y).Select(m => m.Length));
    }

    [Fact]
    public void A_box_moved_after_a_row_snaps_to_the_gap_already_used_in_it()
    {
        var lines = Lines(new RectD(0, 0, 10, 10), new RectD(15, 0, 10, 10)); // a 5 pt gap

        var snap = Snap.Moving(new RectD(31.5, 0, 10, 10), lines, Reach);

        Assert.Equal(-1.5, snap.Dx, 6); // to 30: 5 pt after the second
        Assert.Equal([5.0, 5.0], snap.Measures.Where(m => m.From.Y == m.To.Y).Select(m => m.Length));
    }

    [Fact]
    public void With_no_spacing_to_keep_edges_line_up_and_the_gaps_to_neighbours_still_show()
    {
        var lines = new SnapLines([100], [])
        {
            Boxes = [new RectD(0, 0, 10, 10), new RectD(130, 0, 10, 10)],
        };

        var snap = Snap.Moving(new RectD(101, 0, 10, 10), lines, Reach);

        Assert.Equal((-1.0, (double?)100), (snap.Dx, snap.LineX));
        Assert.Equal([90.0, 20.0], snap.Measures.Select(m => m.Length));
    }

    [Fact]
    public void Equal_spacing_wins_over_lining_up_with_a_layer_further_off()
    {
        var lines = new SnapLines([46.8], []) { Boxes = [new RectD(-2.6, 0, 16.3, 16.3), new RectD(78.9, 0, 16.3, 16.3)] };

        var snap = Snap.Moving(new RectD(39, 0, 16.3, 16.3), lines, 2);

        Assert.Null(snap.LineX);
        Assert.Equal(38.15 - 39, snap.Dx, 6); // (13.7 + 78.9 - 16.3) / 2
    }

    [Fact]
    public void Shift_moves_only_snap_along_the_way_they_go()
    {
        var lines = new SnapLines([100], [50]);

        var snap = Snap.Moving(new RectD(101, 51, 10, 10), lines, Reach, acrossOnly: true);

        Assert.Equal((-1.0, 0.0), (snap.Dx, snap.Dy));
    }

    [Fact]
    public void A_side_being_resized_snaps_to_a_line_or_the_box_to_another_layers_width()
    {
        var lines = new SnapLines([62], []) { Boxes = [new RectD(0, 100, 40, 10)] };

        var (toLine, line) = Snap.Resizing(new RectD(20, 0, 41, 10), false, false, true, false, lines, Reach);
        Assert.Equal(new RectD(20, 0, 42, 10), toLine);
        Assert.Equal(62, line.LineX);

        var (toWidth, width) = Snap.Resizing(new RectD(0, 0, 38.5, 10), false, false, true, false, lines, Reach);
        Assert.Equal(40, toWidth.Width, 6);
        Assert.Equal([40.0, 40.0], width.Measures.Select(m => m.Length));
    }

    [Fact]
    public void A_point_lines_up_across_and_down_with_other_points_each_way_on_its_own()
    {
        var (point, shown) = Snap.Point(new PointD(51, 98), [new PointD(50, 10), new PointD(200, 100)], new SnapLines([], []), Reach);

        Assert.Equal(new PointD(50, 100), point);
        Assert.Equal([new Measure(new PointD(50, 10), point), new Measure(new PointD(200, 100), point)], shown.Links);

        var (free, none) = Snap.Point(new PointD(80, 60), [new PointD(50, 10)], new SnapLines([], []), Reach);
        Assert.Equal(new PointD(80, 60), free);
        Assert.Empty(none.Links);
    }
}
