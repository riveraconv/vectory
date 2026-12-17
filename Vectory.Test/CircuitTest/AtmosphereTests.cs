using System.Globalization;
using Vectory.Circuit;

namespace Vectory.Test.CircuitTest;

// Atmósfera (spec docs/circuito-atmosfera.md, 3 y 10): luz de antes (AtmosphereBaseline), modo de comparar
// (AtmosphereCompare) y la línea de F11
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
        HeightFogDensity = 0.012f
    };

    private static readonly AtmosphereLight Before = new(1f, 0.9f, 3.4f, 0.22f);

    // ---- AtmosphereBaseline (10.2): la columna «hoy» de 2.2 ----

    [Theory]
    [InlineData("n1", 1.05f, 0.40f, 0.35f, 0.95f)]
    [InlineData("n2", 1.10f, 0.32f, 0.08f, 1.15f)]
    [InlineData("d1", 0.85f, 0.70f, 2.4f, 0.45f)]
    [InlineData("d2", 1.00f, 0.90f, 3.4f, 0.22f)]
    [InlineData("d3", 1.00f, 0.50f, 6.6f, 0.80f)]
    public void Baseline_TodayValues(string id, float exposure, float ambient, float sun, float glow)
    {
        Assert.True(AtmosphereBaseline.TryGet(id, out AtmosphereLight light));
        Assert.Equal(new AtmosphereLight(exposure, ambient, sun, glow), light);
    }

    [Fact]
    public void Baseline_AllCatalogIds_UnknownNot()
    {
        foreach (string id in AmbienceCatalog.Ids)
            Assert.True(AtmosphereBaseline.TryGet(id, out _), id);
        Assert.False(AtmosphereBaseline.TryGet("x9", out _));
        Assert.False(AtmosphereBaseline.TryGet(null!, out _));
    }

    // ---- Modo de comparar (10.3) ----

    [Fact]
    public void Compare_StartsInNewWithNothingOff()
    {
        var compare = new AtmosphereCompare();

        Assert.Equal(AtmosphereMode.New, compare.Mode);
        Assert.Equal(AtmosphereLayer.None, compare.Off);
        Assert.Equal("ATMOSPHERE: NEW", compare.Text);
    }

    [Fact]
    public void Toggle_Alternates()
    {
        var compare = new AtmosphereCompare();

        compare.Toggle();
        Assert.Equal(AtmosphereMode.Current, compare.Mode);
        Assert.Equal("ATMOSPHERE: CURRENT", compare.Text);
        compare.Toggle();
        Assert.Equal(AtmosphereMode.New, compare.Mode);
        Assert.Equal("ATMOSPHERE: NEW", compare.Text);
    }

    [Fact]
    public void Toggle_BackToNew_NothingOff()
    {
        var compare = new AtmosphereCompare();
        compare.NextLayer();
        compare.NextLayer();
        Assert.Equal(AtmosphereLayer.Lut, compare.Off);

        compare.Toggle();
        compare.Toggle();

        Assert.Equal(AtmosphereMode.New, compare.Mode);
        Assert.Equal(AtmosphereLayer.None, compare.Off);
    }

    [Fact]
    public void NextLayer_WalksTheOrderAndWrapsAround()
    {
        var compare = new AtmosphereCompare();
        var seen = new List<(AtmosphereLayer, string)>();
        for (int i = 0; i < 6; i++)
        {
            Assert.True(compare.NextLayer());
            seen.Add((compare.Off, compare.Text));
        }

        Assert.Equal(new[]
        {
            (AtmosphereLayer.Exposure, "ATMOSPHERE: NEW · NO EXPOSURE"),
            (AtmosphereLayer.Lut, "ATMOSPHERE: NEW · NO LUT"),
            (AtmosphereLayer.Vignette, "ATMOSPHERE: NEW · NO VIGNETTE"),
            (AtmosphereLayer.Grain, "ATMOSPHERE: NEW · NO GRAIN"),
            (AtmosphereLayer.HeightFog, "ATMOSPHERE: NEW · NO HEIGHT FOG"),
            (AtmosphereLayer.None, "ATMOSPHERE: NEW")
        }, seen);
    }

    [Fact]
    public void NextLayer_InCurrent_DoesNothing()
    {
        var compare = new AtmosphereCompare();
        compare.Toggle();

        Assert.False(compare.NextLayer());
        Assert.Equal(AtmosphereMode.Current, compare.Mode);
        Assert.Equal(AtmosphereLayer.None, compare.Off);
        Assert.Equal("ATMOSPHERE: CURRENT", compare.Text);
    }

    [Fact]
    public void Resolve_New_EverythingLive()
    {
        AtmosphereShown shown = new AtmosphereCompare().Resolve(Live(), Before);

        Assert.Equal(Live(), shown.Values);
        Assert.True(shown.OwnLut);
    }

    [Fact]
    public void Resolve_Current_OldLightNeutralLutNoLayers()
    {
        var compare = new AtmosphereCompare();
        compare.Toggle();

        AtmosphereShown shown = compare.Resolve(Live(), Before);

        Assert.Equal(Before, shown.Values.Light);
        Assert.False(shown.OwnLut);
        AssertNeutralGrade(shown.Values);
        Assert.Equal(0f, shown.Values.VignetteStrength);
        Assert.Equal(0f, shown.Values.GrainStrength);
        Assert.Equal(0f, shown.Values.HeightFogDensity);
        // Lo que no hace nada con la fuerza o la densidad a 0 se queda como está
        Assert.Equal(0.5f, shown.Values.VignetteSoftness);
        Assert.Equal(1.5f, shown.Values.GrainSize);
        Assert.Equal(-70f, shown.Values.HeightFogHeight);
    }

    [Fact]
    public void Resolve_EachLayerOff_OnlyThatOne()
    {
        var compare = new AtmosphereCompare();
        AtmosphereValues live = Live();

        compare.NextLayer();   // sin exposición y ambiente
        AtmosphereShown shown = compare.Resolve(live, Before);
        Assert.Equal(live.WithLight(Before), shown.Values);
        Assert.True(shown.OwnLut);

        compare.NextLayer();   // sin LUT
        shown = compare.Resolve(live, Before);
        Assert.False(shown.OwnLut);
        Assert.Equal(live.Light, shown.Values.Light);
        AssertNeutralGrade(shown.Values);
        Assert.Equal(live.VignetteStrength, shown.Values.VignetteStrength);
        Assert.Equal(live.GrainStrength, shown.Values.GrainStrength);
        Assert.Equal(live.HeightFogDensity, shown.Values.HeightFogDensity);

        compare.NextLayer();   // sin viñeta
        AtmosphereValues expected = live;
        expected.VignetteStrength = 0f;
        shown = compare.Resolve(live, Before);
        Assert.Equal(expected, shown.Values);
        Assert.True(shown.OwnLut);

        compare.NextLayer();   // sin grano
        expected = live;
        expected.GrainStrength = 0f;
        Assert.Equal(expected, compare.Resolve(live, Before).Values);

        compare.NextLayer();   // sin niebla de altura
        expected = live;
        expected.HeightFogDensity = 0f;
        Assert.Equal(expected, compare.Resolve(live, Before).Values);

        compare.NextLayer();   // ninguna
        Assert.Equal(AtmosphereShown.All(live), compare.Resolve(live, Before));
    }

    [Fact]
    public void Resolve_WithoutBaseline_LightStaysNew()
    {
        var compare = new AtmosphereCompare();
        compare.Toggle();

        AtmosphereShown shown = compare.Resolve(Live(), null);

        Assert.Equal(Live().Light, shown.Values.Light);
        Assert.Equal(0f, shown.Values.VignetteStrength);
    }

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
                "brightness 1.00 vignette 0.00 softness 0.50 grain 0.000 grainsize 1.5 fogheight -70 fogdensity 0.000",
                v.DumpLine("d2"));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    private static void AssertNeutralGrade(AtmosphereValues v)
    {
        Assert.Equal(1f, v.GradeContrast);
        Assert.Equal(1f, v.GradeSaturation);
        Assert.Equal(1f, v.GradeBrightness);
    }
}
