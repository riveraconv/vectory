using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Luz pintada y haces de los postes (spec docs/circuito-postes.md, 6): la malla de los charcos, los conos y que el shader
// de los charcos calcula el mismo peso que LightPostLights.
public class LightPostPaintTests
{
    private static readonly LightPostPaintSettings Settings = new();
    private static readonly LightPostLightSettings Window = new();

    private static List<LightPostPoint> Points(TrackFrame frame, PostStyle style, params LightPostSpot[] spots)
    {
        KitManifest manifest = KitManifest.Parse(File.ReadAllText(Path.Combine(Root(), "assets", "track_kit", "light_posts", "light_posts.manifest.json")))!;
        return LightPostPaint.Points(manifest.Lights, "Post" + style, style, spots, frame.At, 20f);
    }

    private static LightPostPoolMesh Mesh(TrackFrame frame, PostStyle style, TrackVisualSurface surface, params LightPostSpot[] spots) =>
        LightPostPaint.PoolMesh(Points(frame, style, spots), style, frame, surface, Settings);

    private static float Angle(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f));

    // ---- Charcos ----

    // Centro 2 m hacia la pista desde la luz, en los dos lados: x del L_* − 2 desde el borde
    [Theory]
    [InlineData(PostStyle.Mast, 13.35f)]
    [InlineData(PostStyle.Halo, 18.46f)]
    [InlineData(PostStyle.LedArm, 15.9f)]
    public void Pool_IsTwoMetersTowardsTheTrackOnBothSides(PostStyle style, float lateral)
    {
        TrackFrame frame = TrackFile.Load("circuit_01").Frame();
        foreach (KitSide side in new[] { KitSide.Right, KitSide.Left })
        {
            LightPostPoint light = Assert.Single(Points(frame, style, new LightPostSpot(100f, side, false)));
            SurfacePoint hit = LightPostPaint.Hit(frame, light);
            Assert.Equal(side == KitSide.Right ? lateral : -lateral, hit.Lateral, 2);
            Assert.InRange(LightPostLights.Distance(hit.Distance, 100f, frame.LapLength), -0.05f, 0.05f);
        }
    }

    [Fact]
    public void Gantry_HasFourPoolsRightBelowItsLuminaires()
    {
        TrackFrame frame = TrackFile.Load("circuit_01").Frame();
        List<LightPostPoint> points = Points(frame, PostStyle.Gantry, new LightPostSpot(100f, KitSide.Both, false));

        Assert.Equal(4, points.Count);
        float[] laterals = points.Select(p => LightPostPaint.Hit(frame, p).Lateral).Order().ToArray();
        float[] expected = { -13.85f, -4.35f, 4.35f, 13.85f };
        for (int i = 0; i < 4; i++)
            Assert.Equal(expected[i], laterals[i], 2);
        Assert.Equal(4, LightPostPaint.Beams(points, frame, Settings).Count);

        LightPostPoolMesh mesh = Mesh(frame, PostStyle.Gantry, TrackVisualSurface.Empty, new LightPostSpot(100f, KitSide.Both, false));
        Assert.Equal(4 * 13 * 11, mesh.Vertices.Count);
        Assert.Equal(4 * 12 * 10 * 6, mesh.Indices.Count);
    }

    // El recorte, la altura sobre el suelo con peralte y pendiente, y la s del poste en todo el parche
    [Theory]
    [InlineData("circuit_01", 100f)]
    [InlineData("circuit_01", 1200f)]
    [InlineData("test_hills", 650f)]    // peralte de 25°
    [InlineData("test_hills", 1500f)]
    [InlineData("test_oval", 400f)]
    public void Pool_FollowsTheTrackAndIsClipped(string circuit, float s)
    {
        TrackFrame frame = TrackFile.Load(circuit).Frame();
        foreach (PostStyle style in new[] { PostStyle.Mast, PostStyle.Halo, PostStyle.LedArm })
        {
            foreach (KitSide side in new[] { KitSide.Right, KitSide.Left })
            {
                LightPostPoolMesh mesh = Mesh(frame, style, TrackVisualSurface.Empty, new LightPostSpot(s, side, false));
                Assert.Equal(13 * 11, mesh.Vertices.Count);
                Assert.Equal(mesh.Vertices.Count, mesh.Uv.Count);
                Assert.Equal(mesh.Vertices.Count, mesh.Uv2.Count);
                Assert.All(mesh.Uv2, uv2 => Assert.Equal(s, uv2.X));
                Assert.All(mesh.Uv, uv => Assert.True(MathF.Abs(uv.X) <= 1.001f && MathF.Abs(uv.Y) <= 1.001f));
                foreach (Vector3 v in mesh.Vertices)
                {
                    SurfacePoint p = frame.Closest(v);
                    Assert.Equal(Settings.PoolLift, p.Height, 2);
                    Assert.InRange(MathF.Abs(p.Lateral), 0f, Settings.PoolLateralMax + 0.02f);
                }
                // A lo largo mide 15 m por su centro, también en curva
                float center = LightPostPaint.Hit(frame, Points(frame, style, new LightPostSpot(s, side, false))[0]).Lateral;
                float length = Enumerable.Range(0, 11).Select(r => mesh.Vertices.GetRange(r * 13, 13).MinBy(v => MathF.Abs(frame.Closest(v).Lateral - center)))
                    .Pairwise((a, b) => Vector3.Distance(a, b)).Sum();
                Assert.InRange(length, 14.2f, 15.8f);
            }
        }
    }

    [Theory]
    [InlineData(KitSide.Right, 97f, 300f)]   // tapa de entrada
    [InlineData(KitSide.Left, 97f, 300f)]
    [InlineData(KitSide.Right, 40f, 103f)]   // tapa de salida
    [InlineData(KitSide.Left, 40f, 103f)]
    public void Pool_RisesOnTheKerbsWithoutCuttingThem(KitSide side, float from, float to)
    {
        KitSide opposite = side == KitSide.Right ? KitSide.Left : KitSide.Right;
        TrackFrame frame = TrackFile.Load("circuit_01").Frame();
        var surface = new TrackVisualSurface(new[] { new KerbSpan(from, to, side) }, 20f, frame.LapLength);
        LightPostPoolMesh mesh = Mesh(frame, PostStyle.Mast, surface, new LightPostSpot(100f, side, false));
        LightPostPoolMesh other = Mesh(frame, PostStyle.Mast, surface, new LightPostSpot(100f, opposite, false));

        Assert.Equal(13 * 11, other.Vertices.Count);   // al otro lado no hay piano
        Assert.True(mesh.Vertices.Count > 13 * 11);
        Assert.Contains(mesh.Vertices, v => frame.Closest(v).Height > 0.14f);
        // El centro y los lados de cada triángulo quedan por encima del suelo con su piano. En las tapas,
        // que se tuercen, el margen baja de los 2 cm hasta unos 2 mm
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            Vector3 a = mesh.Vertices[mesh.Indices[i]], b = mesh.Vertices[mesh.Indices[i + 1]], c = mesh.Vertices[mesh.Indices[i + 2]];
            foreach (Vector3 v in new[] { (a + b + c) / 3f, (a + b) / 2f, (b + c) / 2f, (a + c) / 2f })
            {
                SurfacePoint p = frame.Closest(v);
                Assert.True(p.Height > surface.Extra(p.Distance, p.Lateral), $"s={p.Distance} lateral={p.Lateral} height={p.Height}");
            }
        }
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(-2f)]
    public void Pool_CrossesTheFinishLine(float offset)
    {
        TrackFrame frame = TrackFile.Load("circuit_01").Frame();
        float s = offset < 0f ? frame.LapLength + offset : offset;
        var surface = new TrackVisualSurface(new[] { new KerbSpan(frame.LapLength - 20f, frame.LapLength + 20f, KitSide.Right) }, 20f, frame.LapLength);
        LightPostPoolMesh mesh = Mesh(frame, PostStyle.Mast, surface, new LightPostSpot(s, KitSide.Right, false));

        Assert.All(mesh.Uv2, uv2 => Assert.Equal(s, uv2.X));
        Assert.Contains(mesh.Vertices, v => frame.Closest(v).Distance < 15f);
        Assert.Contains(mesh.Vertices, v => frame.Closest(v).Distance > frame.LapLength - 15f);
        // Sin triángulos que den la vuelta al circuito
        for (int i = 0; i < mesh.Indices.Count; i += 3)
            Assert.True(Vector3.Distance(mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]]) < 3f);
    }

    // ---- Haces ----

    [Theory]
    [InlineData("circuit_01", 100f)]
    [InlineData("test_hills", 650f)]
    [InlineData("test_hills", 1500f)]
    public void Beam_GoesFromTheLightToTheTrackAlongItsDirection(string circuit, float s)
    {
        TrackFrame frame = TrackFile.Load(circuit).Frame();
        foreach (PostStyle style in new[] { PostStyle.Mast, PostStyle.Halo, PostStyle.LedArm })
        {
            foreach (KitSide side in new[] { KitSide.Right, KitSide.Left })
            {
                List<LightPostPoint> points = Points(frame, style, new LightPostSpot(s, side, false));
                LightPostBeam beam = Assert.Single(LightPostPaint.Beams(points, frame, Settings));

                Assert.Equal(s, beam.S);
                Assert.Equal(points[0].Position, beam.Origin);
                Assert.InRange(Angle(-beam.Y, points[0].Direction), 0f, 0.01f);
                Assert.Equal(0f, frame.Closest(beam.Origin - beam.Y).Height, 2);   // la base, en la pista
                Assert.Equal(7.5f, beam.X.Length(), 3);
                Assert.Equal(7.5f, beam.Z.Length(), 3);
                Assert.Equal(0f, Vector3.Dot(beam.X, beam.Y), 2);
                Assert.Equal(0f, Vector3.Dot(beam.Z, beam.Y), 2);
                Assert.True(Vector3.Dot(Vector3.Cross(beam.X, beam.Y), beam.Z) > 0f);   // sin reflejo
            }
        }
    }

    // ---- w del shader ----

    // No hay GPU en los tests: se comprueba que el texto del shader es la fórmula de LightPostLights.Weight y Distance, y que
    // su ventana sale de los mismos valores, en el mismo orden
    [Fact]
    public void PoolShader_UsesTheWeightOfTheRealLights()
    {
        string code = Regex.Replace(Regex.Replace(Shader("post_pool"), @"//.*", ""), @"\s+", " ");

        Assert.Contains("float d = post_s - vectory_player.x;", code);
        Assert.Contains("d = vectory_player.y > 0.0 ? d - floor(d / vectory_player.y + 0.5) * vectory_player.y : d;", code);
        Assert.Contains("return smooth_step(-window.x, -window.y, d) * (1.0 - smooth_step(window.z, window.w, d));", code);
        Assert.Contains("if (to <= from) { return x < from ? 0.0 : 1.0; } float t = clamp((x - from) / (to - from), 0.0, 1.0); return t * t * (3.0 - 2.0 * t);", code);
        Assert.Contains("if (vectory_player.w <= 0.0) { return 0.0; }", code);
        Assert.Contains("v_painted = 1.0 - post_weight(UV2.x);", code);

        Match m = Regex.Match(code, @"uniform vec4 window = vec4\(([^)]*)\)");
        float[] v = m.Groups[1].Value.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(Window.Window, new Vector4(v[0], v[1], v[2], v[3]));
        var custom = new LightPostLightSettings { Behind = 1f, FullBehind = 2f, FullAhead = 3f, Ahead = 4f };
        Assert.Equal(new Vector4(1f, 2f, 3f, 4f), custom.Window);
    }

    private static string Shader(string name) => File.ReadAllText(Path.Combine(Root(), "shaders", "track_kit", name + ".gdshader"));

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        return dir!.FullName;
    }
}

internal static class PairwiseExtensions
{
    public static IEnumerable<TOut> Pairwise<T, TOut>(this IEnumerable<T> source, Func<T, T, TOut> selector) =>
        source.Zip(source.Skip(1), selector);
}
