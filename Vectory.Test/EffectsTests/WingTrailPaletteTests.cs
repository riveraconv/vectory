using System;
using System.Linq;
using System.Numerics;
using Vectory.Effects;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Color de la estela según la pintura (spec docs/naves-11-estela-color.md, pruebas 1–6 y 8)
public class WingTrailPaletteTests
{
    private static readonly WingTrailSettings S = WingTrailSettings.Default;
    private static readonly HullStyle[] Styles = { HullStyle.Racing, HullStyle.Military, HullStyle.Industrial };

    // Las tablas 3.1 a 3.3 de la spec
    public static readonly TheoryData<HullStyle, int, string, uint, bool> Table = new()
    {
        { HullStyle.Racing, 0, "graphite_red", 0xFF2D2D, false },
        { HullStyle.Racing, 1, "piano_cyan", 0x36E7FF, false },
        { HullStyle.Racing, 2, "black_chrome", 0xFF9D32, true },
        { HullStyle.Racing, 3, "stealth_matte", 0xFF2D2D, false },
        { HullStyle.Racing, 4, "pearl_white", 0xFF2D2D, false },
        { HullStyle.Racing, 5, "liquid_silver", 0x3D7BFF, false },
        { HullStyle.Racing, 6, "titanium", 0xFFB000, true },
        { HullStyle.Racing, 7, "racing_red", 0xFF2A1E, false },
        { HullStyle.Racing, 8, "lava", 0xFF9D32, true },
        { HullStyle.Racing, 9, "amber", 0xFF7A1A, true },
        { HullStyle.Racing, 10, "taxi", 0xFF2D2D, false },
        { HullStyle.Racing, 11, "gold", 0xFFC23D, true },
        { HullStyle.Racing, 12, "acid_green", 0x9DFF1F, false },
        { HullStyle.Racing, 13, "british_green", 0x3DFF8A, false },
        { HullStyle.Racing, 14, "cobalt", 0x36E7FF, false },
        { HullStyle.Racing, 15, "midnight", 0x4A62FF, false },
        { HullStyle.Racing, 16, "ice", 0x36E7FF, false },
        { HullStyle.Racing, 17, "violet", 0xFF43D0, false },
        { HullStyle.Racing, 18, "neon_pink", 0x36E7FF, false },
        { HullStyle.Racing, 19, "chameleon", 0xFF43D0, false },
        { HullStyle.Military, 0, "woodland", 0x8CFF4A, false },
        { HullStyle.Military, 1, "desert", 0xFFB84D, true },
        { HullStyle.Military, 2, "arctic", 0xDCEBFF, false },
        { HullStyle.Military, 3, "urban", 0xFF3A2A, false },
        { HullStyle.Military, 4, "night", 0x3D7BFF, false },
        { HullStyle.Military, 5, "jungle", 0x3DFF5A, false },
        { HullStyle.Military, 6, "tundra", 0xE6F2E6, false },
        { HullStyle.Military, 7, "naval_split", 0x4FA3FF, false },
        { HullStyle.Military, 8, "autumn", 0xFF8A1F, true },
        { HullStyle.Military, 9, "ash", 0xFF3A2A, false },
        { HullStyle.Military, 10, "olive", 0xA8FF3D, false },
        { HullStyle.Military, 11, "sand", 0xFFC561, true },
        { HullStyle.Military, 12, "field_grey", 0x7DFFA0, false },
        { HullStyle.Military, 13, "ops_black", 0xFF2020, false },
        { HullStyle.Military, 14, "nato_green", 0x5BFF5B, false },
        { HullStyle.Military, 15, "earth", 0xFF9A3D, true },
        { HullStyle.Military, 16, "navy_grey", 0x58A0FF, false },
        { HullStyle.Military, 17, "winter_white", 0xE2EEFF, false },
        { HullStyle.Military, 18, "slate_blue", 0x4F86FF, false },
        { HullStyle.Military, 19, "khaki", 0xFFD36A, true },
        { HullStyle.Industrial, 0, "site_yellow", 0xFFC21F, true },
        { HullStyle.Industrial, 1, "bright_yellow", 0xFFE01F, true },
        { HullStyle.Industrial, 2, "orange", 0xFF7A14, true },
        { HullStyle.Industrial, 3, "terracotta", 0xFF5F1F, true },
        { HullStyle.Industrial, 4, "tractor_green", 0x35FF4A, false },
        { HullStyle.Industrial, 5, "crane_red", 0xFF2A1E, false },
        { HullStyle.Industrial, 6, "fleet_white", 0xE8F1FF, false },
        { HullStyle.Industrial, 7, "site_blue", 0x2F7BFF, false },
        { HullStyle.Industrial, 8, "plant_grey", 0xCFE0F5, false },
        { HullStyle.Industrial, 9, "coal_black", 0xFF6A14, true },
        { HullStyle.Industrial, 10, "khaki", 0xFFD06A, true },
        { HullStyle.Industrial, 11, "safety_green", 0xC6FF1F, false },
        { HullStyle.Industrial, 12, "cream", 0xFFD98A, true },
        { HullStyle.Industrial, 13, "maroon", 0xFF1F3A, false },
        { HullStyle.Industrial, 14, "petrol_blue", 0x1FE0D0, false },
        { HullStyle.Industrial, 15, "yellow_black", 0xFFC21F, true },
        { HullStyle.Industrial, 16, "orange_white", 0xFF7A14, true },
        { HullStyle.Industrial, 17, "white_red", 0xFF2A1E, false },
        { HullStyle.Industrial, 18, "green_white", 0x35FF4A, false },
        { HullStyle.Industrial, 19, "grey_orange", 0xFF7A14, true },
    };

    // 1 y 3
    [Theory]
    [MemberData(nameof(Table))]
    public void Each_paint_has_the_trail_of_the_spec_with_and_without_markings(HullStyle style, int index, string id, uint color, bool blue)
    {
        Assert.Equal(id, HullPaints.PaintIds(style)[index]);
        Assert.Equal(new TrailPaint(color, blue), HullPaints.TrailOf(style, index));
        Assert.Equal(WingTrailPalette.For(style, index, S), WingTrailPalette.For(style, index + 20, S));
    }

    // 2
    [Theory]
    [InlineData(HullStyle.Racing, 5)]
    [InlineData(HullStyle.Military, 5)]
    [InlineData(HullStyle.Industrial, 10)]
    public void Blue_boost_only_in_the_warm_paints(HullStyle style, int blue)
    {
        Assert.Equal(blue, Enumerable.Range(0, 20).Count(i => HullPaints.TrailOf(style, i).BlueBoost));
        Vector3 blueBoost = WingTrailPalette.Convert(WingTrailPalette.BlueBoost, S);
        Vector3 orangeBoost = WingTrailPalette.Convert(WingTrailPalette.OrangeBoost, S);
        for (int i = 0; i < 20; i++)
            Assert.Equal(HullPaints.TrailOf(style, i).BlueBoost ? blueBoost : orangeBoost, WingTrailPalette.For(style, i, S).Boost);
    }

    // 4
    [Theory]
    [InlineData(ShipCatalog.Ship01, 0xFF2D2Du)]
    [InlineData(ShipCatalog.Ship02, 0x8CFF4Au)]
    [InlineData(ShipCatalog.Ship03, 0xFFC21Fu)]
    public void Without_a_paint_it_uses_the_default_one_of_the_ship(string ship, uint color)
    {
        Assert.Equal(WingTrailPalette.Convert(color, S), WingTrailPalette.For(ship, -1, S).Normal);
        uint boost = ship == ShipCatalog.Ship03 ? WingTrailPalette.BlueBoost : WingTrailPalette.OrangeBoost;
        Assert.Equal(WingTrailPalette.Convert(boost, S), WingTrailPalette.For(ship, -1, S).Boost);
    }

    // 5
    [Theory]
    [InlineData(0x36E7FFu, 1.000f, 0.037f, 0.799f, 1.000f)]
    [InlineData(0xFF2D2Du, 1.759f, 1.759f, 0.046f, 0.046f)]
    [InlineData(0xFFC21Fu, 1.047f, 1.047f, 0.565f, 0.014f)]
    [InlineData(0x8CFF4Au, 0.908f, 0.238f, 0.908f, 0.062f)]
    [InlineData(0xE2EEFFu, 0.867f, 0.659f, 0.741f, 0.867f)]
    [InlineData(0xFF9D32u, 1.217f, 1.217f, 0.410f, 0.039f)]
    [InlineData(0x2E7BFFu, 1.818f, 0.050f, 0.360f, 1.818f)]
    public void Colors_reach_the_shader_linear_and_with_even_brightness(uint rgb, float gain, float r, float g, float b)
    {
        Vector3 c = WingTrailPalette.Convert(rgb, S);
        Assert.InRange(WingTrailPalette.Gain(WingTrailPalette.ToLinear(rgb), S), gain - 0.005f, gain + 0.005f);
        Assert.InRange(c.X, r - 0.005f, r + 0.005f);
        Assert.InRange(c.Y, g - 0.005f, g + 0.005f);
        Assert.InRange(c.Z, b - 0.005f, b + 0.005f);
    }

    // 6
    [Fact]
    public void Gains_stay_between_085_and_207_and_every_channel_is_valid()
    {
        foreach (HullStyle style in Styles)
        {
            for (int i = 0; i < 20; i++)
            {
                Assert.InRange(WingTrailPalette.Gain(WingTrailPalette.ToLinear(HullPaints.TrailOf(style, i).Color), S), 0.85f, 2.07f);
                WingTrailColors c = WingTrailPalette.For(style, i, S);
                foreach (float v in new[] { c.Normal.X, c.Normal.Y, c.Normal.Z, c.Boost.X, c.Boost.Y, c.Boost.Z })
                    Assert.True(float.IsFinite(v) && v >= 0f);
            }
        }
    }

    // 8
    [Fact]
    public void The_colors_do_not_change_the_shape_and_the_ribbon_follows_the_tip()
    {
        var state = new WingTrailState(S);
        Vector3 p = Vector3.Zero;
        float heading = 0f;
        for (int i = 0; i < 60; i++)
        {
            heading += 1f / 60f;   // giro fuerte
            var velocity = new Vector2(MathF.Sin(heading), MathF.Cos(heading)) * 80f;
            state.Move(1f / 60f, new WingTrailMotion { Velocity = velocity }, S);
            p += new Vector3(velocity.X, 0f, velocity.Y) / 60f;
            state.Update(1f / 60f, new WingTrailFrame
            {
                TipLeft = p - Vector3.UnitX, TipRight = p + Vector3.UnitX, Right = Vector3.UnitX, Up = Vector3.UnitY,
                Throttle = 1f, Boost = i / 60f
            }, S);
        }
        var camera = new Vector3(0f, 5f, 20f);
        var one = new WingTrailVertex[800];
        var other = new WingTrailVertex[800];
        int n = WingTrailRibbon.Build(state.Tip(1), state.Time, camera, WingTrailPalette.For(HullStyle.Racing, 0, S), S, one);
        Assert.Equal(n, WingTrailRibbon.Build(state.Tip(1), state.Time, camera, WingTrailPalette.For(HullStyle.Military, 1, S), S, other));
        Assert.True(n >= 4);
        for (int i = 0; i < n; i++)
        {
            Assert.NotEqual(one[i].Color, other[i].Color);
            Assert.Equal(one[i] with { Color = other[i].Color }, other[i]);
        }
        for (int i = 0; i < n; i += 2)
            Assert.True(Vector3.Distance((one[i].Position + one[i + 1].Position) / 2f, state.Tip(1)[i / 2].Position) < 1e-3f);
    }
}
