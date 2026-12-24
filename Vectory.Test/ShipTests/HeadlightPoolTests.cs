using System;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Mancha de los faros en el suelo (spec docs/luces-faros.md, 2)
public class HeadlightPoolTests
{
    private static readonly HeadlightPool Pool = new();

    [Fact]
    public void It_is_the_same_on_both_sides()
    {
        for (float z = 1f; z < Pool.Length; z += 7f)
            Assert.Equal(Pool.At(6f, z), Pool.At(-6f, z), 5);
    }

    [Fact]
    public void It_fades_to_nothing_before_every_edge_of_its_rectangle()
    {
        for (float z = 0f; z <= Pool.Length; z += 1f)
        {
            Assert.True(Pool.At(Pool.Width * 0.5f - 0.1f, z) < 0.01f);
            Assert.True(Pool.At(0.1f - Pool.Width * 0.5f, z) < 0.01f);
        }
        for (float x = -Pool.Width * 0.5f; x <= Pool.Width * 0.5f; x += 1f)
        {
            Assert.True(Pool.At(x, 0.1f) < 0.01f);
            Assert.True(Pool.At(x, Pool.Length - 0.1f) < 0.01f);
        }
        Assert.Equal(0f, Pool.At(0f, -1f));
        Assert.Equal(0f, Pool.At(0f, Pool.Length + 1f));
    }

    [Fact]
    public void It_is_brighter_near_the_ship_and_wider_far_away()
    {
        Assert.True(Pool.At(0f, 10f) > Pool.At(0f, 30f));
        Assert.True(Pool.At(0f, 30f) > Pool.At(0f, 60f));
        float near = Pool.At(10f, 10f) / Pool.At(0f, 10f);
        float far = Pool.At(10f, 40f) / Pool.At(0f, 40f);
        Assert.True(far > near);
    }

    [Fact]
    public void Its_pixels_reach_the_maximum_near_the_last_row_the_one_next_to_the_ship()
    {
        const int w = 32, h = 64;
        byte[] pixels = Pool.Pixels(w, h);
        Assert.Equal(w * h, pixels.Length);
        int brightest = Array.IndexOf(pixels, (byte)255);
        Assert.True(brightest >= 0);
        Assert.True(brightest / w > h / 2);
        Assert.True(pixels[w / 2] < 40);   // la fila más lejana
    }

    [Theory]
    [InlineData(-0.5f, 1f)]
    [InlineData(0f, 1f)]
    [InlineData(4.5f, 0.5f)]
    [InlineData(9f, 0f)]
    [InlineData(20f, 0f)]
    public void It_goes_away_with_the_height(float height, float expected) =>
        Assert.Equal(expected, HeadlightPool.HeightFactor(height, 9f), 4);

    [Fact]
    public void It_goes_out_with_a_ship_that_can_be_passed_through()
    {
        var state = new ShipLightState(ShipLightCatalog.From(Hull3DTests.Manifest));
        state.Update(1f / 60f, new ShipLightInput());
        Assert.Equal(state.HeadlightFactor, state.HeadlightPoolFactor, 4);
        Assert.True(state.HeadlightPoolFactor > 0f);
        state.Update(1f / 60f, new ShipLightInput { Passable = true });
        Assert.Equal(0f, state.HeadlightPoolFactor);
    }
}
