using System.Globalization;
using System.Numerics;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Luces reales de los postes (spec docs/circuito-postes.md, 5.3 y 9, pruebas 6, 7, 9 y 10): peso, reparto de las 6 luces en
// una vuelta a los 4 circuitos, valores de las ambientaciones y focos del manifiesto.
public class LightPostLightsTests
{
    private static readonly LightPostLightSettings Defaults = new();

    private static KitManifest Manifest() =>
        KitManifest.Parse(File.ReadAllText(Path.Combine(Root(), "assets", "track_kit", "light_posts", "light_posts.manifest.json")))!;

    private static string ObjectOf(PostStyle style) => "Post" + style;

    // Los puntos de luz de un circuito con ese tipo, como los monta Track.BuildLightPosts
    internal static List<LightPostPoint> Points(string name, PostStyle style, out float lap)
    {
        TrackFile file = TrackFile.Load(name);
        TrackFrame frame = file.Frame();
        List<Vector3> line = file.Centerline();
        float[] cumulative = CenterlineBuilder.CumulativeDistances(line);
        LightPostTrack track = LightPostTrack.From(frame);
        track.Tunnels = file.Tunnels.Select(t => new TrackSpan(t.X, t.Y)).ToList();
        track.Checkpoints = CenterlineBuilder.CheckpointIndices(line, file.CheckpointCount).Select(i => cumulative[i]).ToList();
        track.Crests = file.CrestWarnings;
        track.Exclusions = LightPostLayout.ValidateExclusions(file.PostExclusions, frame.LapLength, null);
        lap = frame.LapLength;
        LightPostPlan plan = LightPostLayout.Plan(style, track, new LightPostSettings());
        return LightPostLights.Points(Manifest().Lights, ObjectOf(style), style, plan.Spots, frame.At, file.TrackWidth * 0.5f);
    }

    // ---- 6. w(d) ----

    [Theory]
    [InlineData(-200f, 0f)]
    [InlineData(-30f, 0f)]
    [InlineData(-22.5f, 0.5f)]
    [InlineData(-15f, 1f)]
    [InlineData(0f, 1f)]
    [InlineData(95f, 1f)]
    [InlineData(115f, 0.5f)]
    [InlineData(135f, 0f)]
    [InlineData(300f, 0f)]
    public void Weight_FollowsTheWindow(float d, float expected) =>
        Assert.Equal(expected, LightPostLights.Weight(d, Defaults), 5);

    [Theory]
    [InlineData(10f, 1990f, 20f)]
    [InlineData(1990f, 10f, -20f)]
    [InlineData(500f, 480f, 20f)]
    [InlineData(5f, 1905f, 100f)]
    public void Distance_WrapsAtTheFinishLine(float post, float ship, float expected) =>
        Assert.Equal(expected, LightPostLights.Distance(post, ship, 2000f), 3);

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(15f, 1f)]
    [InlineData(-15f, 1f)]
    [InlineData(22.5f, 0.5f)]
    [InlineData(30f, 0f)]
    [InlineData(-30f, 0f)]
    [InlineData(60f, 0f)]
    public void ShadowOpacity_IsZeroWhereTheLightChanges(float d, float expected) =>
        Assert.Equal(expected, LightPostLights.ShadowOpacity(d, Defaults), 5);

    // ---- 7. Las 6 luces en una vuelta entera ----

    public static TheoryData<string, PostStyle, float> Laps()
    {
        var data = new TheoryData<string, PostStyle, float>();
        foreach (string name in new[] { "circuit_01", "test_oval", "test_hills", "circuit_tunnel_test", "amber_city_layout" })
            foreach (PostStyle style in new[] { PostStyle.Mast, PostStyle.Gantry, PostStyle.Halo, PostStyle.LedArm })
                foreach (float step in new[] { 1f, 3f, -1f })
                    data.Add(name, style, step);
        return data;
    }

    [Theory]
    [MemberData(nameof(Laps))]
    public void Lap_SixLightsAreEnoughAndOnlyChangeAtTheShadowZone(string name, PostStyle style, float step)
    {
        List<LightPostPoint> points = Points(name, style, out float lap);
        var lights = new LightPostLights(points, lap, Defaults);
        var before = new int[points.Count];
        var after = new int[points.Count];
        Array.Fill(before, -1);
        int changes = 0, most = 0;

        int steps = (int)(lap / MathF.Abs(step)) + 200;   // la vuelta y algo más: cruza la meta
        for (int k = 0; k < steps; k++)
        {
            float s = ((k * step) % lap + lap) % lap;
            lights.Update(s);
            Assert.Equal(0, lights.Unserved);

            Array.Fill(after, -1);
            for (int i = 0; i < LightPostLights.Slots; i++)
            {
                int p = lights.PointOf(i);
                if (p < 0)
                    continue;
                Assert.Equal(-1, after[p]);   // un punto, una luz
                after[p] = i;
                float d = LightPostLights.Distance(points[p].S, s, lap);
                Assert.Equal(LightPostLights.Weight(d, Defaults), lights.WeightOf(i));
                if (i >= LightPostLights.ShadowSlots)
                    Assert.Equal(0f, lights.ShadowOpacityOf(i));
            }

            int lit = 0;
            for (int p = 0; p < points.Count; p++)
            {
                float d = LightPostLights.Distance(points[p].S, s, lap);
                bool hasWeight = LightPostLights.Weight(d, Defaults) > 0f;
                Assert.Equal(hasWeight, after[p] >= 0);
                if (hasWeight)
                    lit++;
                if (before[p] < 0 || after[p] < 0 || before[p] == after[p])
                    continue;
                // Cambia de luz: solo entre una sin sombra y otra con ella, en el paso en que cruza |d| = 30, donde la
                // opacidad es 0; en ese paso no ha podido subir más que la pendiente de la curva (0,1 por m)
                changes++;
                bool wasShadow = before[p] < LightPostLights.ShadowSlots;
                bool isShadow = after[p] < LightPostLights.ShadowSlots;
                Assert.NotEqual(wasShadow, isShadow);
                Assert.InRange(MathF.Abs(MathF.Abs(d) - 30f), 0f, MathF.Abs(step) + 0.01f);
                Assert.InRange(lights.ShadowOpacityOf(after[p]), 0f, 0.1f * MathF.Abs(step));
            }
            most = Math.Max(most, lit);
            (before, after) = (after, before);
        }
        Assert.InRange(most, 1, LightPostLights.Slots);
        Assert.True(changes > 0);
    }

    // La sombra de cada luz sale siempre de su d, también tras un salto de s (recolocación) a cualquier punto de la vuelta
    [Theory]
    [MemberData(nameof(Laps))]
    public void Jumps_EveryLitPointKeepsALightAndItsShadowOpacity(string name, PostStyle style, float step)
    {
        List<LightPostPoint> points = Points(name, style, out float lap);
        var lights = new LightPostLights(points, lap, Defaults);
        var random = new Random(1234);
        float s = 0f;

        for (int k = 0; k < 4000; k++)
        {
            // Unos pasos seguidos y, de vez en cuando, un salto
            s = k % 7 == 0 ? (float)random.NextDouble() * lap : ((s + step) % lap + lap) % lap;
            lights.Update(s);
            Assert.Equal(0, lights.Unserved);

            int assigned = 0;
            for (int i = 0; i < LightPostLights.Slots; i++)
            {
                int p = lights.PointOf(i);
                if (p < 0)
                {
                    Assert.Equal(0f, lights.WeightOf(i));
                    Assert.Equal(0f, lights.ShadowOpacityOf(i));
                    continue;
                }
                assigned++;
                float d = LightPostLights.Distance(points[p].S, s, lap);
                Assert.True(lights.WeightOf(i) > 0f);
                Assert.Equal(LightPostLights.Weight(d, Defaults), lights.WeightOf(i));
                bool shadow = i < LightPostLights.ShadowSlots;
                Assert.Equal(shadow, MathF.Abs(d) < Defaults.ShadowDistance);
                Assert.Equal(shadow ? LightPostLights.ShadowOpacity(d, Defaults) : 0f, lights.ShadowOpacityOf(i));
            }
            int withWeight = points.Count(p => LightPostLights.Weight(LightPostLights.Distance(p.S, s, lap), Defaults) > 0f);
            Assert.Equal(withWeight, assigned);
        }
    }

    [Fact]
    public void Update_DoesNotAllocate()
    {
        List<LightPostPoint> points = Points("circuit_01", PostStyle.Mast, out float lap);
        var lights = new LightPostLights(points, lap, Defaults);
        lights.Update(0f);

        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 3000; k++)
            lights.Update(k);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);
    }

    // ---- Posición y dirección en los dos lados ----

    [Theory]
    [InlineData(KitSide.Right)]
    [InlineData(KitSide.Left)]
    public void Points_FollowThePostOnBothSides(KitSide side)
    {
        TrackFrame frame = TrackFile.Load("test_hills").Frame();
        FramePoint f = frame.At(650f);   // peralte de 25°
        var spots = new List<LightPostSpot> { new(650f, side, true) };
        float sign = side == KitSide.Left ? -1f : 1f;

        LightPostPoint p = LightPostLights.Points(Manifest().Lights, "PostMast", PostStyle.Mast, spots, frame.At, 20f).Single();

        // L_mast: 4,65 m hacia la pista desde el borde y 12,75 sobre el pie del poste, que sigue vertical
        LightPostFrame post = LightPostLayout.PostFrame(f, PostStyle.Mast, side, 20f);
        Assert.True(Vector3.Distance(post.Origin - f.PlanRight * (sign * 4.65f) + Vector3.UnitY * 12.75f, p.Position) < 0.01f);
        Vector3 down = Vector3.Normalize(f.PlanRight * (-2f * sign) - Vector3.UnitY * 12.75f);
        Assert.True(Vector3.Distance(down, p.Direction) < 1e-4f);
        Assert.Equal(0f, Vector3.Dot(p.Direction, p.Up), 4);
    }

    // ---- 9. Los 5 .tres ----

    [Theory]
    [InlineData("n1_clear_night", 1f, 0.05f)]
    [InlineData("n2_rain_night", 1.1f, 0.1f)]
    [InlineData("d1_amber_haze", 0.35f, 0.06f)]
    [InlineData("d2_clear_day", 0.08f, 0f)]
    [InlineData("d3_sunset", 0.65f, 0.04f)]
    public void Ambiences_PostValues(string file, float light, float beam)
    {
        string[] lines = File.ReadAllLines(Path.Combine(Root(), "circuits", "ambience", file + ".tres"));
        float Field(string name) => float.Parse(lines.Single(l => l.StartsWith(name + " = "))[(name.Length + 3)..], CultureInfo.InvariantCulture);

        Assert.InRange(Field("PostLight"), 0f, 1.5f);
        Assert.InRange(Field("PostBeam"), 0f, 1f);
        Assert.Equal(light, Field("PostLight"));
        Assert.Equal(beam, Field("PostBeam"));
    }

    // ---- 10. El manifiesto con y sin datos de foco ----

    [Theory]
    [InlineData("L_mast", "PostMast", 52f, -2f, -12.75f)]
    [InlineData("L_gantry_1", "PostGantry", 60f, 0f, -1f)]
    [InlineData("L_gantry_2", "PostGantry", 60f, 0f, -1f)]
    [InlineData("L_halo", "PostHalo", 52f, -2f, -8.95f)]
    [InlineData("L_ledarm", "PostLedArm", 60f, -2f, -9.95f)]
    public void Manifest_ReadsTheSpotData(string name, string obj, float angle, float x, float y)
    {
        KitManifestLight l = Manifest().Lights.Single(m => m.Name == name);

        Assert.True(l.IsSpot);
        Assert.Equal(obj, l.Object);
        Assert.Equal(angle, l.SpotAngle);
        Assert.Equal(new[] { x, y, 0f }, l.Direction);
        Assert.Equal(70f, l.Range);
    }

    [Fact]
    public void Manifest_WithoutSpotDataStaysAsBefore()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(Root(), "assets", "track_kit"), "*.manifest.json", SearchOption.AllDirectories))
        {
            if (file.EndsWith("light_posts.manifest.json"))
                continue;
            KitManifest manifest = KitManifest.Parse(File.ReadAllText(file))!;
            Assert.NotNull(manifest);
            Assert.Empty(manifest.Problems());
            Assert.All(manifest.Lights, l =>
            {
                Assert.False(l.IsSpot);
                Assert.Equal(0f, l.SpotAngle);
                Assert.Null(l.Direction);
            });
        }

        KitManifestLight plain = KitManifest.Parse(
            "{\"lights\":[{\"name\":\"L_a\",\"object\":\"A\",\"position\":[1,2,3],\"color\":\"Cyan\",\"energy\":8,\"range\":16,\"every\":3}]}")!.Lights[0];
        Assert.False(plain.IsSpot);
        Assert.Equal(new[] { 1f, 2f, 3f }, plain.Position);
        Assert.Equal(8f, plain.Energy);
        Assert.Equal(3, plain.Every);
        Assert.Empty(LightPostLights.Points(new[] { plain }, "A", PostStyle.Mast,
            new[] { new LightPostSpot(0f, KitSide.Right, true) }, TrackFile.Load("test_oval").Frame().At, 20f));
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        return dir!.FullName;
    }
}
