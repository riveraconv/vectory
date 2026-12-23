using System.Numerics;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// La luz del labio en los cascos (spec docs/circuito-luz-naves.md, 3)
public class HullLipLightsTests
{
    private const float Offset = 21f;
    private static readonly HullLipLightSettings Defaults = new();

    private static TrackFrame Frame() => TrackFile.Load("circuit_01").Frame();

    private static HullLipLights Lights(TrackFrame frame, CurveOrangeSpans? curves = null, IReadOnlyList<TrackSpan>? crests = null) =>
        new(frame, Offset, curves, crests, 3f, 8);

    [Fact]
    public void Nine_lights_with_a_full_grid()
    {
        HullLipLights lights = Lights(Frame());
        Assert.Equal(9, lights.Count);
        Assert.Equal(16f, lights.RangeOf(1));
        Assert.Equal(12f, lights.RangeOf(2));
    }

    [Fact]
    public void Player_lights_sit_on_the_lip_of_both_barriers()
    {
        TrackFrame frame = Frame();
        HullLipLights lights = Lights(frame);
        lights.SetShip(0, 300f, 10f);
        Assert.Equal(0f, lights.StrengthOf(0));   // la izquierda queda a 30 m
        Assert.Equal(1f, lights.StrengthOf(1));
        Vector3 expected = frame.PointAt(300f, Offset - Defaults.Gap, Defaults.Height);
        Assert.True(Vector3.Distance(expected, lights.PositionOf(1)) < 0.001f);
    }

    [Fact]
    public void Nothing_reaches_a_rival_in_the_middle_so_the_side_cannot_jump()
    {
        HullLipLights lights = Lights(Frame());
        lights.SetShip(0, 300f, 0f);
        foreach (float lateral in new[] { -0.5f, 0f, 0.5f })
        {
            lights.SetShip(1, 300f, lateral);
            Assert.Equal(0f, lights.StrengthOf(2));
        }
    }

    [Theory]
    [InlineData(-14f, -1f)]
    [InlineData(14f, 1f)]
    public void Rival_takes_its_nearest_barrier(float lateral, float side)
    {
        TrackFrame frame = Frame();
        HullLipLights lights = Lights(frame);
        lights.SetShip(0, 300f, 0f);
        lights.SetShip(3, 320f, lateral);
        Assert.Equal(0.5f, lights.StrengthOf(4), 4);
        Vector3 expected = frame.PointAt(320f, side * (Offset - Defaults.Gap), Defaults.Height);
        Assert.True(Vector3.Distance(expected, lights.PositionOf(4)) < 0.001f);
    }

    [Theory]
    [InlineData(90f, 0.5f)]
    [InlineData(105f, 0.25f)]
    [InlineData(120f, 0f)]
    [InlineData(-105f, 0.25f)]
    public void Rival_fades_with_the_distance_also_across_the_finish_line(float ahead, float expected)
    {
        TrackFrame frame = Frame();
        HullLipLights lights = Lights(frame);
        float player = 10f;
        lights.SetShip(0, player, 0f);
        lights.SetShip(1, (player + ahead + frame.LapLength) % frame.LapLength, 15f);
        Assert.Equal(expected, lights.StrengthOf(2), 3);
    }

    [Fact]
    public void Orange_only_on_the_outer_barrier_of_a_curve_and_on_both_at_a_crest()
    {
        TrackFrame frame = Frame();
        var curves = new CurveOrangeSpans(new[] { new OrangeSpan(200f, 100f, KitSide.Right) }, frame.LapLength);
        HullLipLights lights = Lights(frame, curves, new[] { new TrackSpan(600f, 690f) });

        lights.SetShip(0, 250f, 12f);
        Assert.Equal(1f, lights.OrangeOf(1), 4);
        lights.SetShip(0, 250f, -12f);
        Assert.Equal(0f, lights.OrangeOf(0), 4);
        lights.SetShip(0, 201.5f, 12f);
        Assert.Equal(0.5f, lights.OrangeOf(1), 2);   // a medio fundido

        lights.SetShip(0, 645f, 12f);
        Assert.Equal(1f, lights.OrangeOf(1), 4);
        lights.SetShip(0, 645f, -12f);
        Assert.Equal(1f, lights.OrangeOf(0), 4);
    }

    [Fact]
    public void Clearing_a_ship_turns_its_lights_off()
    {
        HullLipLights lights = Lights(Frame());
        lights.SetShip(0, 300f, 15f);
        lights.SetShip(1, 300f, 15f);
        lights.ClearShip(0);
        lights.ClearShip(1);
        for (int i = 0; i < lights.Count; i++)
            Assert.Equal(0f, lights.StrengthOf(i));
    }

    [Fact]
    public void No_garbage_per_frame()
    {
        TrackFrame frame = Frame();
        HullLipLights lights = Lights(frame, null, new[] { new TrackSpan(600f, 690f) });
        lights.SetShip(0, 1f, 12f);
        lights.SetShip(1, 1f, 12f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            lights.SetShip(0, i, 12f);
            lights.SetShip(1, i, -12f);
        }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
