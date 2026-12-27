using Hammock.App.Drawing;
using Hammock.Rendering.Space;

namespace Hammock.App.Tests;

/// <summary>How the card in the 3D window moves (ADR 0064), a sixtieth of a second at a time.</summary>
public sealed class CardMotionTests
{
    private const double Frame = 1 / 60.0;

    [Fact]
    public void Dragged_the_side_that_shows_goes_with_the_pointer()
    {
        var motion = Still();
        motion.Grab();
        motion.Drag(0.1, 0.05);
        Run(motion, 1);

        Assert.InRange(motion.Pose.Turn, 0.3, 0.4);
        Assert.InRange(motion.Pose.Tip, 0.15, 0.2);
    }

    [Fact]
    public void The_preference_turns_only_up_and_down_round()
    {
        var motion = Still();
        motion.TipsTheOtherWay = true;
        motion.Grab();
        motion.Drag(0.1, 0.05);
        Run(motion, 1);

        Assert.InRange(motion.Pose.Turn, 0.3, 0.4);
        Assert.InRange(motion.Pose.Tip, -0.2, -0.15);
    }

    [Fact]
    public void Held_still_and_let_go_it_stays_where_it_is()
    {
        var motion = Still();
        motion.Grab();
        motion.Drag(0.1, 0.05);
        Run(motion, 1);
        var held = motion.Pose;
        motion.Release();

        Assert.False(Run(motion, 2));
        Assert.Equal(held.Turn, motion.Pose.Turn, 2);
        Assert.Equal(held.Tip, motion.Pose.Tip, 2);
    }

    [Fact]
    public void Let_go_in_a_swing_it_glides_on_and_comes_to_rest()
    {
        var motion = Still();
        motion.Grab();
        for (var i = 0; i < 12; i++)
        {
            motion.Drag(0.02, 0);
            motion.Advance(Frame);
        }

        motion.Release();
        var let = motion.Pose.Turn;
        Assert.True(Run(motion, 0.1));
        Assert.False(Run(motion, 4));

        Assert.True(motion.Pose.Turn > let + 0.6, $"{let} to {motion.Pose.Turn}");
        Assert.Equal(0, motion.Pose.Tip, 3);
    }

    [Theory]
    [InlineData(0.3, 1)]
    [InlineData(-0.3, -1)]
    [InlineData(0, 1)]
    [InlineData(Math.PI + 0.2, 2)]
    public void Turning_over_goes_on_the_way_it_leans_and_ends_straight(double turn, int halves)
    {
        var motion = Still();
        motion.Place(new CardPose(turn, 0.4));
        var back = motion.Pose.ShowsBack;
        motion.TurnOver();

        Assert.False(Run(motion, 4));
        Assert.Equal(halves * Math.PI, motion.Pose.Turn, 2);
        Assert.Equal(0, motion.Pose.Tip, 2);
        Assert.NotEqual(back, motion.Pose.ShowsBack);
    }

    [Fact]
    public void It_cant_be_tipped_past_its_edge()
    {
        var motion = Still();
        motion.Grab();
        motion.Drag(0, 3);
        Run(motion, 2);

        Assert.Equal(CardMotion.MostTip, motion.Pose.Tip, 3);
    }

    [Fact]
    public void Left_alone_it_sways_gently_and_stops_without_a_jump_when_it_is_taken_hold_of()
    {
        var motion = new CardMotion();
        motion.Place(new CardPose(0.2, 0.1));
        Assert.True(Run(motion, 1));
        Assert.Equal(0.2, motion.Pose.Turn, 3); // not at once

        List<double> turns = [];
        for (var i = 0; i < 900; i++)
        {
            Assert.True(motion.Advance(Frame));
            turns.Add(motion.Pose.Turn);
        }

        Assert.InRange(turns.Max() - turns.Min(), 0.4, 0.8);
        Assert.True(turns.Zip(turns.Skip(1)).Max(t => Math.Abs(t.First - t.Second)) < 0.012, "it never jumps");

        var before = motion.Pose;
        motion.Grab();
        motion.Advance(Frame);
        Assert.Equal(before.Turn, motion.Pose.Turn, 2);
        Assert.Equal(before.Tip, motion.Pose.Tip, 2);
        motion.Release();

        motion.Sways = false;
        Assert.False(Run(motion, 2));
    }

    [Fact]
    public void Zooming_keeps_what_is_under_the_pointer_there_and_goes_back_to_the_middle()
    {
        var motion = Still();
        const double Right = 0.2;
        motion.ZoomBy(6, Right, -0.1);
        Run(motion, 2);

        // What was 0.2 to the right of the middle at first is a zoom further from the card's middle now.
        Assert.Equal(Right, motion.Shift.Right + (Right * motion.Zoom), 2);
        Assert.InRange(motion.Zoom, 2.5, 3);

        motion.ZoomBy(100, 0, 0);
        Run(motion, 3);
        Assert.Equal(CardMotion.MostZoom, motion.Zoom, 3);
        motion.ZoomBy(-100, 0.4, 0.4);
        Assert.False(Run(motion, 3));
        Assert.Equal(CardMotion.LeastZoom, motion.Zoom, 3);
        Assert.Equal((0.0, 0.0), motion.Shift);
    }

    [Fact]
    public void Straightening_keeps_the_side_that_shows()
    {
        var motion = Still();
        motion.Place(new CardPose(Math.PI + 0.7, -0.5));
        motion.ZoomBy(5, 0.1, 0.1);
        motion.Straighten();
        Run(motion, 4);

        Assert.Equal(Math.PI, motion.Pose.Turn, 2);
        Assert.Equal((0, 1), (Math.Round(motion.Pose.Tip, 2), Math.Round(motion.Zoom, 3)));
        Assert.Equal((0.0, 0.0), motion.Shift);
    }

    [Fact]
    public void A_late_frame_doesnt_throw_it_about()
    {
        var motion = Still();
        motion.TurnOver();
        for (var i = 0; i < 20; i++)
        {
            motion.Advance(1.5);
            Assert.InRange(motion.Pose.Turn, -0.01, Math.PI + 0.1);
        }

        Assert.Equal(Math.PI, motion.Pose.Turn, 2);
    }

    [Fact]
    public void The_light_goes_with_the_pointer_and_never_behind_the_card()
    {
        var light = CardMotion.MoveLight(new LightAngle(0, 0), 0.1, 0.1);
        Assert.True(light.Right > 0 && light.Up < 0);

        light = CardMotion.MoveLight(light, 9, -9);
        Assert.InRange(light.Right, 1, Math.PI / 2);
        Assert.InRange(light.Up, 1, Math.PI / 2);
    }

    [Fact]
    public void A_fast_graphics_card_draws_every_pixel_and_a_slow_one_fewer_until_it_keeps_up()
    {
        Assert.Equal(1, Settle(2));
        Assert.Equal(1, Settle(10));

        // 40 ms for all pixels: a quarter of them, half as many along each side, fit the budget.
        Assert.InRange(Settle(40), 0.45, 0.6);
        Assert.Equal(0.3, Settle(4000), 3);

        // A smaller window is quick again.
        var pace = new PicturePace();
        Settle(40, pace);
        Assert.Equal(1, Settle(5, pace));

        static double Settle(double whole, PicturePace? pace = null)
        {
            pace ??= new PicturePace();
            for (var i = 0; i < 600; i++)
            {
                if (pace.TimesNext(1_000_000))
                {
                    pace.Took(whole * pace.Scale * pace.Scale);
                }
            }

            return pace.Scale;
        }
    }

    private static CardMotion Still()
    {
        var motion = new CardMotion { Sways = false };
        motion.Place(new CardPose(0, 0));
        return motion;
    }

    // False if nothing moved in the last frame.
    private static bool Run(CardMotion motion, double seconds)
    {
        var moving = false;
        for (var i = 0; i < seconds / Frame; i++)
        {
            moving = motion.Advance(Frame);
        }

        return moving;
    }
}
