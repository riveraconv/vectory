using System.Globalization;
using System.Text.RegularExpressions;
using Vectory.Circuit;

namespace Vectory.Test.CircuitTest;

// Ambientaciones (spec docs/circuito-luz-ambiente.md, 2 y 8): catálogo, sorteo, resolución al montar y los 5 .tres
public class AmbienceTests
{
    // ---- AmbiencePicker (2.3) ----

    [Fact]
    public void Pick_HalfNightsHalfDays_In10000Draws()
    {
        var random = new Random(1234);
        var counts = new Dictionary<string, int>();
        int nights = 0;
        for (int i = 0; i < 10000; i++)
        {
            string id = AmbiencePicker.Pick(random, Array.Empty<string>());
            counts[id] = counts.GetValueOrDefault(id) + 1;
            if (AmbienceCatalog.IsNight(id))
                nights++;
        }

        Assert.InRange(nights, 4800, 5200);
        // Dentro de cada mitad, cada variante igual de probable: 2500 cada noche y 1667 cada día (±2 % del total)
        Assert.InRange(counts[AmbienceCatalog.ClearNight], 2300, 2700);
        Assert.InRange(counts[AmbienceCatalog.RainNight], 2300, 2700);
        Assert.InRange(counts[AmbienceCatalog.AmberHaze], 1467, 1867);
        Assert.InRange(counts[AmbienceCatalog.ClearDay], 1467, 1867);
        Assert.InRange(counts[AmbienceCatalog.Sunset], 1467, 1867);
    }

    [Fact]
    public void Pick_AllFiveComeOut()
    {
        var random = new Random(7);
        var seen = new HashSet<string>();
        for (int i = 0; i < 200; i++)
            seen.Add(AmbiencePicker.Pick(random, Array.Empty<string>()));

        Assert.Equal(AmbienceCatalog.Ids.OrderBy(x => x), seen.OrderBy(x => x));
    }

    [Fact]
    public void Pick_EmptyOrNullList_IsAllFive()
    {
        Assert.Equal(AmbienceCatalog.Ids, AmbienceCatalog.Allowed(Array.Empty<string>()));
        Assert.Equal(AmbienceCatalog.Ids, AmbienceCatalog.Allowed(null!));

        var random = new Random(3);
        var seen = new HashSet<string>();
        for (int i = 0; i < 200; i++)
            seen.Add(AmbiencePicker.Pick(random, null!));
        Assert.Equal(5, seen.Count);
    }

    [Fact]
    public void Pick_OneHalfEmpty_ComesFromTheOther()
    {
        var random = new Random(11);
        string[] days = { AmbienceCatalog.AmberHaze, AmbienceCatalog.ClearDay, AmbienceCatalog.Sunset };
        string[] rain = { AmbienceCatalog.RainNight };
        var seenDays = new HashSet<string>();
        for (int i = 0; i < 300; i++)
        {
            string day = AmbiencePicker.Pick(random, days);
            Assert.False(AmbienceCatalog.IsNight(day));
            seenDays.Add(day);
            Assert.Equal(AmbienceCatalog.RainNight, AmbiencePicker.Pick(random, rain));
        }
        Assert.Equal(3, seenDays.Count);
    }

    [Fact]
    public void Pick_FixedSeed_FixedResult()
    {
        var a = new Random(42);
        var b = new Random(42);
        for (int i = 0; i < 50; i++)
            Assert.Equal(AmbiencePicker.Pick(a, Array.Empty<string>()), AmbiencePicker.Pick(b, Array.Empty<string>()));
    }

    [Fact]
    public void Allowed_UnknownIdsIgnored_CatalogOrder()
    {
        Assert.Equal(new[] { "n1", "d2" }, AmbienceCatalog.Allowed(new[] { "d2", "x9", "n1", "d2" }));
        Assert.Equal(AmbienceCatalog.Ids, AmbienceCatalog.Allowed(new[] { "x9" }));
    }

    // ---- Mapa de CONDITIONS (2.4) ----

    [Fact]
    public void Choices_MapToTheirIds()
    {
        Assert.Null(AmbienceCatalog.IdOf(AmbienceChoice.Random));
        Assert.Equal("d2", AmbienceCatalog.IdOf(AmbienceChoice.Day));
        Assert.Equal("d3", AmbienceCatalog.IdOf(AmbienceChoice.Sunset));
        Assert.Equal("n1", AmbienceCatalog.IdOf(AmbienceChoice.Night));
        Assert.Equal("d1", AmbienceCatalog.IdOf(AmbienceChoice.Haze));
        Assert.Equal("n2", AmbienceCatalog.IdOf(AmbienceChoice.Rain));
    }

    [Fact]
    public void Choices_NamesRoundTrip()
    {
        Assert.Equal(new[] { "RANDOM", "DAY", "SUNSET", "NIGHT", "HAZE", "RAIN" },
            AmbienceCatalog.Choices.Select(AmbienceCatalog.NameOf));
        foreach (AmbienceChoice choice in AmbienceCatalog.Choices)
        {
            Assert.True(AmbienceCatalog.TryParse(AmbienceCatalog.NameOf(choice), out AmbienceChoice parsed));
            Assert.Equal(choice, parsed);
        }
        Assert.False(AmbienceCatalog.TryParse("night", out _));
        Assert.False(AmbienceCatalog.TryParse(null!, out _));
    }

    [Fact]
    public void DefaultChoice_IsNight()
    {
        Assert.Equal(AmbienceChoice.Night, AmbienceCatalog.DefaultChoice);
    }

    // ---- Resolución al montar la carrera (2.3, 2.4) ----

    [Fact]
    public void Resolve_ChosenOption()
    {
        Assert.Equal("d3", AmbienceResolver.Resolve("", AmbienceChoice.Sunset, null!, Array.Empty<string>(), new Random(1)));
    }

    [Fact]
    public void Resolve_ForceAmbienceBeatsEverything()
    {
        Assert.Equal("n2", AmbienceResolver.Resolve("n2", AmbienceChoice.Day, "d3", new[] { "d2" }, new Random(1)));
    }

    [Fact]
    public void Resolve_UnknownForce_Ignored()
    {
        Assert.Equal("d2", AmbienceResolver.Resolve("zz", AmbienceChoice.Day, null!, null!, new Random(1)));
    }

    [Fact]
    public void Resolve_Retry_RepeatsTheSameEvenWithRandom()
    {
        for (int seed = 0; seed < 20; seed++)
            Assert.Equal("d1", AmbienceResolver.Resolve("", AmbienceChoice.Random, "d1", null!, new Random(seed)));
    }

    [Fact]
    public void Resolve_RetryNotAllowedInCircuit_ChoiceInstead()
    {
        Assert.Equal("n1", AmbienceResolver.Resolve("", AmbienceChoice.Night, "n2", new[] { "n1", "d2" }, new Random(1)));
    }

    [Fact]
    public void Resolve_RandomOrNotAllowed_PicksFromTheCircuit()
    {
        string[] circuit = { "d1", "d2" };
        for (int seed = 0; seed < 50; seed++)
        {
            Assert.Contains(AmbienceResolver.Resolve("", AmbienceChoice.Random, null!, circuit, new Random(seed)), circuit);
            Assert.Contains(AmbienceResolver.Resolve("", AmbienceChoice.Rain, null!, circuit, new Random(seed)), circuit);
        }
    }

    // ---- Los 5 .tres (8) ----

    public static IEnumerable<object[]> AmbienceIds() => AmbienceCatalog.Ids.Select(id => new object[] { id });

    [Theory]
    [MemberData(nameof(AmbienceIds))]
    public void Tres_ExistsAndFieldsInRange(string id)
    {
        string text = ReadTres(id);

        Assert.Equal(id, Regex.Match(text, "^Id = \"([^\"]*)\"", RegexOptions.Multiline).Groups[1].Value);
        Assert.False(string.IsNullOrWhiteSpace(Regex.Match(text, "^Name = \"([^\"]*)\"", RegexOptions.Multiline).Groups[1].Value));
        Assert.Equal(AmbienceCatalog.IsNight(id), Bool(text, "IsNight"));

        foreach (string field in new[] { "SkyTop", "SkyHorizon", "SkyBottom", "SunColor", "CloudColor", "AmbientSky",
                     "AmbientGround", "FogColor", "DustColor" })
        {
            float[] c = Color(text, field);
            Assert.Equal(4, c.Length);
            Assert.All(c, v => Assert.InRange(v, 0f, 1f));
            Assert.Equal(1f, c[3]);
        }

        Assert.InRange(Float(text, "SunElevationDeg"), 0f, 90f);
        Assert.InRange(Float(text, "SunAzimuthDeg"), 0f, 360f);
        Assert.True(Float(text, "FogBegin") < Float(text, "FogEnd"));
        Assert.True(Float(text, "FogBegin") >= 0f);
        Assert.InRange(Float(text, "Clouds"), 0f, 1f);
        Assert.InRange(Float(text, "DustOpacity"), 0f, 1f);
        Assert.InRange(Float(text, "CityConcrete"), 0f, 1f);
        foreach (string field in new[] { "SunEnergy", "SunDiscSize", "SunGlow", "AmbientEnergy", "Exposure", "Glow",
                     "TrackLights", "CityWindows", "CityNeons", "CityGlow", "HullLights" })
            Assert.True(Float(text, field) >= 0f, field);
        Assert.InRange(Float(text, "HullSun"), 0f, 3f);
        Assert.Equal(id == AmbienceCatalog.RainNight, Bool(text, "Rain"));
        Assert.Equal(id == AmbienceCatalog.RainNight, Bool(text, "Wet"));
        Assert.Equal(id == AmbienceCatalog.ClearNight, Bool(text, "Stars"));
    }

    [Fact]
    public void Tres_ValuesFromTheMockup()
    {
        string n1 = ReadTres(AmbienceCatalog.ClearNight);
        Assert.Equal(Hex("04060C"), Color(n1, "SkyTop").Take(3), new FloatComparer());
        Assert.Equal(2300f, Float(n1, "FogEnd"));

        string d3 = ReadTres(AmbienceCatalog.Sunset);
        Assert.Equal(Hex("FF7B3A"), Color(d3, "SkyHorizon").Take(3), new FloatComparer());
        Assert.Equal(5f, Float(d3, "SunElevationDeg"));
        Assert.Equal(250f, Float(d3, "SunAzimuthDeg"));
    }

    // ---- Atmósfera (spec docs/circuito-atmosfera.md, 2 y 10.1) ----

    [Theory]
    [MemberData(nameof(AmbienceIds))]
    public void Tres_AtmosphereFieldsInRange(string id)
    {
        string text = ReadTres(id);

        foreach (string field in new[] { "GradeContrast", "GradeSaturation", "GradeBrightness" })
            Assert.InRange(Float(text, field), 0.5f, 1.5f);
        Assert.InRange(Float(text, "VignetteStrength"), 0f, 0.8f);
        Assert.InRange(Float(text, "VignetteSoftness"), 0.2f, 1f);
        Assert.InRange(Float(text, "GrainStrength"), 0f, 0.15f);
        Assert.InRange(Float(text, "GrainSize"), 1f, 3f);
        Assert.InRange(Float(text, "HeightFogDensity"), 0f, 0.1f);
        Assert.InRange(Float(text, "HeightFogHeight"), -200f, 0f);
    }

    // ColorLut asignada, con la LUT de su ambientación, como Texture3D y con el archivo en circuits/ambience/lut/
    [Theory]
    [InlineData("n1", "lut_n1_clear_night.png")]
    [InlineData("n2", "lut_n2_rain_night.png")]
    [InlineData("d1", "lut_d1_amber_haze.png")]
    [InlineData("d2", "lut_d2_clear_day.png")]
    [InlineData("d3", "lut_d3_sunset.png")]
    public void Tres_ColorLutAssigned(string id, string lut)
    {
        string text = ReadTres(id);

        Match field = Regex.Match(text, "^ColorLut = ExtResource\\(\"([^\"]+)\"\\)\\s*$", RegexOptions.Multiline);
        Assert.True(field.Success, "ColorLut");
        string extId = Regex.Escape(field.Groups[1].Value);
        Match ext = Regex.Match(text, $"^\\[ext_resource type=\"([^\"]+)\"[^\\]]* path=\"([^\"]+)\" id=\"{extId}\"\\]\\s*$",
            RegexOptions.Multiline);
        Assert.True(ext.Success, "ext_resource de ColorLut");
        Assert.Equal("Texture3D", ext.Groups[1].Value);
        Assert.Equal("res://circuits/ambience/lut/" + lut, ext.Groups[2].Value);
        Assert.True(File.Exists(Path.Combine(ProjectRoot(), "circuits", "ambience", "lut", lut)), lut);
    }

    // La luz nueva de la tabla 2.2, en unidades de la maqueta (d3 sigue con el sol × 3)
    [Theory]
    [InlineData("n1", 0.90f, 0.30f, 0.35f, 0.95f)]
    [InlineData("n2", 0.95f, 0.26f, 0.08f, 1.10f)]
    [InlineData("d1", 0.78f, 0.55f, 2.2f, 0.45f)]
    [InlineData("d2", 0.82f, 0.60f, 3.0f, 0.22f)]
    [InlineData("d3", 0.95f, 0.42f, 6.6f, 0.85f)]
    public void Tres_NewLight(string id, float exposure, float ambient, float sun, float glow)
    {
        string text = ReadTres(id);

        Assert.Equal(exposure, Float(text, "Exposure"), 1e-6f);
        Assert.Equal(ambient, Float(text, "AmbientEnergy"), 1e-6f);
        Assert.Equal(sun, Float(text, "SunEnergy"), 1e-6f);
        Assert.Equal(glow, Float(text, "Glow"), 1e-6f);
    }

    // Viñeta y grano de la tabla 2.2 (etapa 3): fuerza y suavidad, fuerza y tamaño en px
    [Theory]
    [InlineData("n1", 0.38f, 0.55f, 0.045f, 1.5f)]
    [InlineData("n2", 0.45f, 0.60f, 0.060f, 1.5f)]
    [InlineData("d1", 0.32f, 0.60f, 0.045f, 1.5f)]
    [InlineData("d2", 0.22f, 0.50f, 0.022f, 1.5f)]
    [InlineData("d3", 0.32f, 0.55f, 0.035f, 1.5f)]
    public void Tres_VignetteAndGrain(string id, float vignette, float softness, float grain, float grainSize)
    {
        string text = ReadTres(id);

        Assert.Equal(vignette, Float(text, "VignetteStrength"), 1e-6f);
        Assert.Equal(softness, Float(text, "VignetteSoftness"), 1e-6f);
        Assert.Equal(grain, Float(text, "GrainStrength"), 1e-6f);
        Assert.Equal(grainSize, Float(text, "GrainSize"), 1e-6f);
    }

    // Niebla de altura de la tabla 2.2 (etapa 4): altura respecto a la cota más baja del trazado y densidad
    [Theory]
    [InlineData("n1", -45f, 0.028f)]
    [InlineData("n2", -30f, 0.040f)]
    [InlineData("d1", -35f, 0.022f)]
    [InlineData("d2", -70f, 0.012f)]
    [InlineData("d3", -50f, 0.020f)]
    public void Tres_HeightFog(string id, float height, float density)
    {
        string text = ReadTres(id);

        Assert.Equal(height, Float(text, "HeightFogHeight"), 1e-6f);
        Assert.Equal(density, Float(text, "HeightFogDensity"), 1e-6f);
    }

    // Prueba 10.4: la altura del manto en el mundo es la cota más baja del trazado + HeightFogHeight, en circuit_01, Amber City y
    // TEST HILLS (con pendientes), y la pista queda siempre fuera del manto, también en su punto más bajo
    public static IEnumerable<object[]> HeightFogCases() =>
        new[] { "circuit_01", "test_hills", "amber_city_layout" }.SelectMany(c => AmbienceCatalog.Ids.Select(id => new object[] { c, id }));

    [Theory]
    [MemberData(nameof(HeightFogCases))]
    public void HeightFog_WorldY_IsLowestSurfacePlusHeight(string circuit, string id)
    {
        TrackFrame frame = TrackFile.Load(circuit).Frame();
        float lowest = TrackFile.TrackY + frame.MinElevation;   // Track.LowestSurfaceY
        string text = ReadTres(id);
        float height = Float(text, "HeightFogHeight");
        float density = Float(text, "HeightFogDensity");

        float fogY = AmbienceLighting.HeightFogWorldY(lowest, height);

        Assert.Equal(lowest + height, fogY, 1e-4f);
        Assert.True(fogY < lowest, $"{circuit} {id}: manto a {fogY} con la pista a {lowest}");
        Assert.Equal(0f, AmbienceLighting.HeightFogAmount(lowest, fogY, density));
        // El suelo de la ciudad (cota más baja − 260 m) sí queda dentro (d2, la más clara: 0,9)
        Assert.True(AmbienceLighting.HeightFogAmount(lowest - 260f, fogY, density) > 0.85f);
    }

    // TEST HILLS baja por debajo de TrackY: su manto va más bajo que el de circuit_01 (si no, la prueba de arriba no
    // distinguiría la cota más baja de una altura fija)
    [Fact]
    public void HeightFog_FollowsTheLowestSurface_InTestHills()
    {
        float flat = TrackFile.TrackY + TrackFile.Load("circuit_01").Frame().MinElevation;
        float hills = TrackFile.TrackY + TrackFile.Load("test_hills").Frame().MinElevation;

        Assert.True(hills < flat, $"test_hills {hills}, circuit_01 {flat}");
        Assert.True(AmbienceLighting.HeightFogWorldY(hills, -45f) < AmbienceLighting.HeightFogWorldY(flat, -45f));
    }

    // La fórmula de Godot: 1 − exp(min(0, (y − altura) · densidad)); encima del manto o con densidad 0, nada
    [Fact]
    public void HeightFog_Amount()
    {
        Assert.Equal(0f, AmbienceLighting.HeightFogAmount(-100f, -50f, 0f));
        Assert.Equal(0f, AmbienceLighting.HeightFogAmount(-40f, -50f, 0.04f));
        Assert.Equal(1f - MathF.Exp(-0.4f), AmbienceLighting.HeightFogAmount(-60f, -50f, 0.04f), 1e-6f);
        Assert.Equal(0f, AmbienceLighting.HeightFogAmount(-60f, -50f, -0.04f));
    }

    private sealed class FloatComparer : IEqualityComparer<float>
    {
        public bool Equals(float a, float b) => Math.Abs(a - b) < 1e-6f;
        public int GetHashCode(float v) => 0;
    }

    private static float[] Hex(string hex) =>
        new[] { 0, 2, 4 }.Select(i => int.Parse(hex.Substring(i, 2), NumberStyles.HexNumber) / 255f).ToArray();

    private static string ReadTres(string id)
    {
        string path = AmbienceCatalog.PathOf(id);
        Assert.StartsWith("res://", path);
        string file = Path.Combine(ProjectRoot(), path.Substring("res://".Length));
        Assert.True(File.Exists(file), file);
        string text = File.ReadAllText(file);
        Assert.Contains("script_class=\"TrackAmbience\"", text);
        return text;
    }

    private static bool Bool(string text, string name)
    {
        Match m = Regex.Match(text, $@"^{name} = (true|false)\s*$", RegexOptions.Multiline);
        Assert.True(m.Success, name);
        return m.Groups[1].Value == "true";
    }

    private static float Float(string text, string name)
    {
        Match m = Regex.Match(text, $@"^{name} = ([-0-9.eE]+)\s*$", RegexOptions.Multiline);
        Assert.True(m.Success, name);
        return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private static float[] Color(string text, string name)
    {
        Match m = Regex.Match(text, $@"^{name} = Color\(([^)]*)\)\s*$", RegexOptions.Multiline);
        Assert.True(m.Success, name);
        return m.Groups[1].Value.Split(',').Select(v => float.Parse(v.Trim(), CultureInfo.InvariantCulture)).ToArray();
    }

    private static string ProjectRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("No se encuentra project.godot");
    }
}
