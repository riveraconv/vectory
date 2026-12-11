using Vectory.Circuit;

namespace Vectory.Test.CircuitTest;

// Cuentas de la luz de una ambientación (spec docs/circuito-luz-ambiente.md, 3 y 4.5)
public class AmbienceLightingTests
{
    [Fact]
    public void SunDirection_IsTheMockupFormula()
    {
        var d = AmbienceLighting.SunDirection(58f, 120f);
        double e = 58.0 * Math.PI / 180.0, a = 120.0 * Math.PI / 180.0;

        Assert.Equal(Math.Cos(e) * Math.Sin(a), d.X, 5);
        Assert.Equal(Math.Sin(e), d.Y, 5);
        Assert.Equal(Math.Cos(e) * Math.Cos(a), d.Z, 5);
        Assert.Equal(1.0, d.Length(), 5);
    }

    [Fact]
    public void SunDirection_ElevationGoesUp()
    {
        Assert.Equal(0.0, AmbienceLighting.SunDirection(0f, 0f).Y, 5);
        Assert.Equal(1.0, AmbienceLighting.SunDirection(0f, 0f).Z, 5);
        Assert.Equal(1.0, AmbienceLighting.SunDirection(90f, 37f).Y, 5);
        Assert.True(AmbienceLighting.SunDirection(5f, 250f).Y > 0f);
    }

    [Fact]
    public void DiscTint_NightAndDay()
    {
        Assert.Equal(0.6f, AmbienceLighting.DiscTint(true));
        Assert.Equal(1.2f, AmbienceLighting.DiscTint(false));
    }

    [Theory]
    [InlineData(1f, 1f)]
    [InlineData(0.35f, 0.20706f)]
    [InlineData(1.1f, 1.15369f)]
    [InlineData(0f, 0f)]
    [InlineData(-1f, 0f)]
    public void RealLightScale_IsTrackLightsToThe1_5(float trackLights, float expected)
    {
        Assert.Equal(expected, AmbienceLighting.RealLightScale(trackLights), 4);
    }

    [Fact]
    public void RealLightScale_OneIsExact()
    {
        // Con TrackLights = 1 (n1) las luces reales no cambian ni en el último bit
        Assert.Equal(1f, AmbienceLighting.RealLightScale(1f));
    }

    [Theory]
    [InlineData(true, 0f, 1f)]
    [InlineData(true, 0.4f, 1f)]
    [InlineData(false, 0.4f, 0.4f)]
    [InlineData(false, 0f, 0f)]
    [InlineData(false, 1.5f, 1f)]
    public void Wetness_RainSoaksBothFloors(bool wet, float floor, float expected)
    {
        Assert.Equal(expected, AmbienceLighting.Wetness(wet, floor));
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(1f, 0.05f)]
    [InlineData(0.5f, 0.525f)]
    [InlineData(2f, 0.05f)]
    public void TunnelSun_DropsTo5Percent(float u, float expected)
    {
        Assert.Equal(expected, AmbienceLighting.TunnelSun(u), 5);
    }
}
