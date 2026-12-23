using Vectory.Circuit;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Sombra de contacto (spec docs/circuito-luz-naves.md, 4)
public class ContactShadowTests
{
    private static readonly ContactShadow Shadow = new();

    [Theory]
    [InlineData(0f, 0.95f)]
    [InlineData(-0.5f, 0.95f)]
    [InlineData(4.5f, 0.475f)]
    [InlineData(9f, 0f)]
    [InlineData(30f, 0f)]
    public void Opacity_falls_with_the_height_and_is_never_negative(float h, float expected)
    {
        Assert.Equal(expected, Shadow.OpacityAt(h, true), 4);
        Assert.Equal(expected * 0.75f, Shadow.OpacityAt(h, false), 4);
    }

    [Theory]
    [InlineData(-1f, 1f)]
    [InlineData(0f, 1f)]
    [InlineData(2.5f, 1.5f)]
    [InlineData(5f, 2f)]
    public void It_grows_with_the_height(float h, float expected) => Assert.Equal(expected, Shadow.ScaleAt(h), 4);

    private static TrackVisualSurface Kerbs(KitSide side = KitSide.Right) => new(new[] { new KerbSpan(100f, 200f, side) }, 20f, 1000f);

    [Theory]
    [InlineData(150f, 0f, 0f)]        // lejos del piano
    [InlineData(150f, 17f, 0.13f)]    // la cresta del piano cae dentro
    [InlineData(150f, -17f, 0f)]      // al otro lado no hay
    [InlineData(96f, 17f, 0.13f)]     // la proa ya lo pisa
    [InlineData(80f, 17f, 0f)]
    [InlineData(1150f, 17f, 0.13f)]   // otra vuelta
    public void It_rises_to_the_highest_kerb_it_touches(float s, float lateral, float expected) =>
        Assert.Equal(expected, ContactShadow.KerbLift(Kerbs(), s, lateral, 7f, 10f, 1f, 0f), 4);

    // Por debajo de cada punto de la sombra nunca asoma el piano, con cualquier giro y a los dos lados
    [Theory]
    [InlineData(KitSide.Right, 1f)]
    [InlineData(KitSide.Left, -1f)]
    public void Nothing_of_the_kerb_sticks_out_of_it(KitSide side, float sign)
    {
        TrackVisualSurface kerbs = Kerbs(side);
        const float w = 7f, l = 10f;
        for (float angle = 0f; angle < 3.2f; angle += 0.4f)
        {
            float along = MathF.Cos(angle), across = MathF.Sin(angle);
            for (float s = 90f; s < 212f; s += 1.7f)
            {
                for (float side1 = 8f; side1 < 20f; side1 += 1.3f)
                {
                    float lateral = sign * side1;
                    float lift = ContactShadow.KerbLift(kerbs, s, lateral, w, l, along, across);
                    for (float u = -0.5f; u <= 0.5f; u += 0.1f)
                    {
                        for (float v = -0.5f; v <= 0.5f; v += 0.1f)
                        {
                            float ps = s + along * v * l - across * u * w;
                            float pl = lateral + across * v * l + along * u * w;
                            Assert.True(kerbs.Extra(ps, pl) <= lift + 1e-4f);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void Flat_track_needs_no_lift() =>
        Assert.Equal(0f, ContactShadow.KerbLift(TrackVisualSurface.Empty, 10f, 18f, 7f, 10f, 1f, 0f));
}
