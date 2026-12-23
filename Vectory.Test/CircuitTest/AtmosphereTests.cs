using System.Globalization;
using Vectory.Circuit;

namespace Vectory.Test.CircuitTest;

// Atmósfera (spec docs/circuito-atmosfera.md, 3): la línea [Atmosphere] de F11 con los valores en vivo
public class AtmosphereTests
{
    private static AtmosphereValues Live() => new()
    {
        Exposure = 0.82f,
        AmbientEnergy = 0.6f,
        SunEnergy = 3f,
        Glow = 0.22f,
        GradeContrast = 1.1f,
        GradeSaturation = 0.9f,
        GradeBrightness = 1.05f,
        VignetteStrength = 0.22f,
        VignetteSoftness = 0.5f,
        GrainStrength = 0.022f,
        GrainSize = 1.5f,
        HeightFogHeight = -70f,
        HeightFogDensity = 0.012f,
        PostLight = 0.08f,
        PostBeam = 0.35f,
        HullSun = 1.1f,
        HullLights = 0.7f
    };

    // ---- F11 (3) ----

    [Fact]
    public void DumpLine_InvariantFormat_EvenWithCommaCulture()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("es-ES");
            AtmosphereValues v = Live();
            v.GradeContrast = 1f;
            v.GradeSaturation = 1f;
            v.GradeBrightness = 1f;
            v.VignetteStrength = 0f;
            v.GrainStrength = 0f;
            v.HeightFogDensity = 0f;

            Assert.Equal("[Atmosphere] d2 exposure 0.82 ambient 0.60 sun 3.00 glow 0.22 contrast 1.00 saturation 1.00 " +
                "brightness 1.00 vignette 0.00 softness 0.50 grain 0.000 grainsize 1.5 fogheight -70 fogdensity 0.000 " +
                "postlight 0.08 postbeam 0.35 hullsun 1.10 hulllights 0.70",
                v.DumpLine("d2"));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
}
