using System.Numerics;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Kit de circuito, base (spec docs/circuito-kit-base.md, 9): reparto, cierre de vuelta, anclaje, espejo, curvas, UV2,
// trozos, validación, suelo aleatorio y manifiesto. Las firmas (10) las vigila TunnelTestCircuitTests y el túnel sobre
// TrackBender (11), TunnelWipeoutTests.
public class TrackKitTests
{
    private const string Circuit = "circuit_tunnel_test";

    private static TrackFrame Frame() => TrackFile.Load(Circuit).Frame();

    // Una pieza de prueba: los puntos (x, y) en z = 0 y en z = length, unidos en tiras (dos triángulos por tramo con el
    // criterio de Godot) y con la normal dada
    private static KitSurface Rows(float length, Vector3 normal, params (float X, float Y)[] points)
    {
        int n = points.Length;
        var s = new KitSurface
        {
            Positions = new Vector3[n * 2],
            Normals = new Vector3[n * 2],
            Uvs = new Vector2[n * 2],
            Colors = new Vector4[n * 2]
        };
        for (int r = 0; r < 2; r++)
        {
            for (int i = 0; i < n; i++)
            {
                int k = r * n + i;
                s.Positions[k] = new Vector3(points[i].X, points[i].Y, r * length);
                s.Normals[k] = normal;
                s.Uvs[k] = new Vector2(r, points[i].Y);
                s.Colors[k] = new Vector4(0f, 0f, 1f, 0f);
            }
        }
        var idx = new List<int>();
        for (int i = 0; i < n - 1; i++)
        {
            int a = i, b = i + 1, c = n + i, d = n + i + 1;
            idx.AddRange(new[] { a, b, c, b, d, c });
        }
        s.Indices = idx.ToArray();
        return s;
    }

    // La tira de calibración: cara hacia la pista (−x) a 0,5 m del borde, de 0 a 1,48 m
    private static KitSurface Strip(float length) =>
        Rows(length, -Vector3.UnitX, (0.5f, 0f), (0.5f, 0.74f), (0.5f, 1.48f));

    // Con el criterio de Godot, el producto (b − a) × (c − a) va en contra de la normal de la cara (horario de frente)
    private static bool GodotFront(Vector3 a, Vector3 b, Vector3 c, Vector3 normal) =>
        Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f;

    // ---- 1. Reparto ----

    [Fact]
    public void Layout_ContinuousLapOfModulesOfFourMetres()
    {
        KitRun run = TrackKitLayout.Continuous(2142f, 4f);

        Assert.Equal(536, run.Count);
        Assert.Equal(3.9963f, run.ModuleLength, 4);
        Assert.Equal(2142f, run.ModuleStart(run.Count - 1) + run.ModuleLength, 3);
        Assert.Equal(0f, run.ModuleStart(0));
        Assert.Equal(run.ModuleLength / 4f, run.Scale, 6);
    }

    [Fact]
    public void Layout_SpanOfThirtyMetresWithModulesOfEight()
    {
        var span = new TrackSpan(100f, 130f);
        KitRun run = TrackKitLayout.Span(span, 8f);

        Assert.Equal(4, run.Count);
        Assert.Equal(7.5f, run.ModuleLength, 4);
        Assert.Equal(100f, run.ModuleStart(0));
        Assert.Equal(130f, run.End, 4);
        Assert.Equal(98.4f, TrackKitLayout.CapInStart(span, 1.6f), 4);
        Assert.Equal(130f, TrackKitLayout.CapOutStart(span));
    }

    [Fact]
    public void Layout_NeverLessThanOneModule()
    {
        Assert.Equal(1, TrackKitLayout.Run(0f, 1f, 8f).Count);
    }

    // ---- 2. Cierre de vuelta ----

    [Fact]
    public void Continuous_TheLastModuleMeetsTheFirstAtTheFinishLine()
    {
        TrackFrame frame = Frame();
        KitRun run = TrackKitLayout.Continuous(frame.LapLength, 4f);
        KitSurface strip = Strip(4f);

        foreach (float side in new[] { 1f, -1f })
        {
            var last = new KitMeshData();
            var first = new KitMeshData();
            TrackBender.Bend(strip, KitBend.Kit(run.ModuleStart(run.Count - 1), run.Scale, KitAnchor.Edge, 20f, 1f, side), frame.At, last);
            TrackBender.Bend(strip, KitBend.Kit(run.ModuleStart(0), run.Scale, KitAnchor.Edge, 20f, 1f, side), frame.At, first);
            for (int i = 0; i < 3; i++)
                Assert.True(Vector3.Distance(last.Positions[3 + i], first.Positions[i]) < 0.001f, $"lado {side}, punto {i}");
        }
    }

    // ---- 3. Anclaje ----

    [Fact]
    public void Anchor_EdgeOnBothSides()
    {
        TrackFrame frame = Frame();
        var piece = new KitSurface { Positions = new[] { new Vector3(0.5f, 0f, 0f) }, Normals = new[] { -Vector3.UnitX } };
        FramePoint f = frame.At(100f);

        var right = new KitMeshData();
        var left = new KitMeshData();
        TrackBender.Bend(piece, KitBend.Kit(100f, 1f, KitAnchor.Edge, 20f, 1f, 1f), frame.At, right);
        TrackBender.Bend(piece, KitBend.Kit(100f, 1f, KitAnchor.Edge, 20f, 1f, -1f), frame.At, left);

        Assert.True(Vector3.Distance(f.Position + f.Right * 20.5f, right.Positions[0]) < 1e-3f);
        Assert.True(Vector3.Distance(f.Position - f.Right * 20.5f, left.Positions[0]) < 1e-3f);
    }

    [Fact]
    public void Anchor_OnAWiderTrackEdgeStaysAtTheEdgeAndAxisScales()
    {
        TrackFrame frame = Frame();
        var piece = new KitSurface { Positions = new[] { new Vector3(0.5f, 0f, 0f) }, Normals = new[] { -Vector3.UnitX } };
        FramePoint f = frame.At(100f);
        float scale = TrackBender.AxisScale(25f, 20f, 0f);

        var edge = new KitMeshData();
        var axis = new KitMeshData();
        TrackBender.Bend(piece, KitBend.Kit(100f, 1f, KitAnchor.Edge, 25f, 1f, 1f), frame.At, edge);
        TrackBender.Bend(piece, KitBend.Kit(100f, 1f, KitAnchor.Axis, 25f, scale, 1f), frame.At, axis);

        Assert.Equal(1.25f, scale, 5);
        Assert.True(Vector3.Distance(f.Position + f.Right * 25.5f, edge.Positions[0]) < 1e-3f);
        Assert.True(Vector3.Distance(f.Position + f.Right * 0.625f, axis.Positions[0]) < 1e-3f);
    }

    [Fact]
    public void AxisScale_WithReferenceAndMargin()
    {
        Assert.Equal(1f, TrackBender.AxisScale(20f, 20f, 1.6f), 6);
        Assert.Equal(22f / 14f, TrackBender.AxisScale(20f, 12f, 2f), 6);   // el túnel: (medio ancho + 2) / 14
    }

    // ---- 4. Espejo ----

    [Fact]
    public void Mirror_BothSidesFaceTheTrackWithGodotWinding()
    {
        TrackFrame frame = Frame();
        KitSurface strip = Strip(4f);
        Assert.True(GodotFront(strip.Positions[strip.Indices[0]], strip.Positions[strip.Indices[1]],
            strip.Positions[strip.Indices[2]], strip.Normals[0]));

        foreach (float side in new[] { 1f, -1f })
        {
            var data = new KitMeshData();
            TrackBender.Bend(strip, KitBend.Kit(200f, 1f, KitAnchor.Edge, 20f, 1f, side), frame.At, data);
            FramePoint f = frame.At(200f);
            for (int t = 0; t < data.Indices.Count; t += 3)
            {
                int a = data.Indices[t], b = data.Indices[t + 1], c = data.Indices[t + 2];
                Vector3 n = data.Normals[a];
                // Hacia dentro de la pista: en contra del lado en que está
                Assert.True(Vector3.Dot(n, f.Right) * side < -0.99f, $"lado {side}: normal {n}");
                Assert.True(GodotFront(data.Positions[a], data.Positions[b], data.Positions[c], n), $"lado {side}, triángulo {t / 3}");
            }
        }
    }

    [Fact]
    public void MirrorX_KeepsTheWinding()
    {
        KitSurface strip = Strip(4f);
        KitSurface m = strip.MirrorX();

        Assert.Equal(-strip.Positions[1].X, m.Positions[1].X);
        Assert.Equal(-strip.Normals[1].X, m.Normals[1].X);
        Assert.True(GodotFront(m.Positions[m.Indices[0]], m.Positions[m.Indices[1]], m.Positions[m.Indices[2]], m.Normals[0]));
    }

    [Fact]
    public void Point_AlignedFrameIsARotationThatPlacesThePieceLikeTheBend()
    {
        TrackFrame frame = Frame();
        FramePoint f = frame.At(1021f);
        TrackBender.PointFrame(f, 22f, 0f, false, out Vector3 origin, out Vector3 x, out Vector3 y, out Vector3 z);

        // Sin reflejo: determinante +1
        Assert.Equal(1f, Vector3.Dot(x, Vector3.Cross(y, z)), 4);
        // Un punto (px, py, pz) de la pieza, cargada reflejada (−px), cae en origen + B·px + N·py + T·pz
        var p = new Vector3(0.3f, 2f, 0.1f);
        Vector3 world = origin + x * -p.X + y * p.Y + z * p.Z;
        Vector3 want = f.Position + f.Right * (22f + p.X) + f.Normal * p.Y + f.Tangent * p.Z;
        Assert.True(Vector3.Distance(want, world) < 1e-4f);
    }

    [Fact]
    public void Point_VerticalStaysUpright()
    {
        TrackFrame frame = Frame();
        TrackBender.PointFrame(frame.At(400f), 22f, 0f, true, out _, out Vector3 x, out Vector3 y, out Vector3 z);

        Assert.Equal(Vector3.UnitY, y);
        Assert.Equal(0f, x.Y, 6);
        Assert.Equal(0f, z.Y, 6);
        Assert.Equal(1f, Vector3.Dot(x, Vector3.Cross(y, z)), 4);
    }

    // ---- 5. Sin huecos en curva ----

    [Fact]
    public void Curve_ConsecutiveModulesMeetOnBothSides()
    {
        TrackFrame frame = Frame();
        KitRun run = TrackKitLayout.Continuous(frame.LapLength, 4f);
        KitSurface strip = Strip(4f);
        int checkedModules = 0;

        for (int k = 0; k < run.Count - 1; k++)
        {
            // Curva 1 de Circuit_Tunnel-Test (radio 150 m)
            if (run.ModuleStart(k) < 320f || run.ModuleStart(k) > 700f)
                continue;
            foreach (float side in new[] { 1f, -1f })
            {
                var a = new KitMeshData();
                var b = new KitMeshData();
                TrackBender.Bend(strip, KitBend.Kit(run.ModuleStart(k), run.Scale, KitAnchor.Edge, 20f, 1f, side), frame.At, a);
                TrackBender.Bend(strip, KitBend.Kit(run.ModuleStart(k + 1), run.Scale, KitAnchor.Edge, 20f, 1f, side), frame.At, b);
                for (int i = 0; i < 3; i++)
                    Assert.True(Vector3.Distance(a.Positions[3 + i], b.Positions[i]) < 0.001f, $"módulo {k}, lado {side}");
            }
            checkedModules++;
        }
        Assert.True(checkedModules > 80);
    }

    // ---- 6. UV2 ----

    [Fact]
    public void Uv2_AbsoluteSAndLateralAfterTheAnchor()
    {
        TrackFrame frame = Frame();
        KitSurface strip = Strip(4f);
        var right = new KitMeshData();
        var left = new KitMeshData();

        TrackBender.Bend(strip, KitBend.Kit(1000f, 0.5f, KitAnchor.Edge, 20f, 1f, 1f), frame.At, right);
        TrackBender.Bend(strip, KitBend.Kit(1000f, 0.5f, KitAnchor.Edge, 20f, 1f, -1f), frame.At, left);

        Assert.Equal(1000f, right.Uvs2[0].X, 3);
        Assert.Equal(1002f, right.Uvs2[3].X, 3);   // z = 4 con la z a la mitad
        Assert.Equal(20.5f, right.Uvs2[0].Y, 4);
        Assert.Equal(-20.5f, left.Uvs2[0].Y, 4);
        Assert.Equal(strip.Uvs[4], right.Uvs[4]);
        Assert.Equal(strip.Colors[2], right.Colors[2]);
    }

    // ---- 7. Trozos ----

    [Fact]
    public void Chunks_AWholeLapInPiecesOfOneHundredMetres()
    {
        TrackFrame frame = Frame();
        KitRun run = TrackKitLayout.Continuous(frame.LapLength, 4f);
        KitSurface strip = Strip(4f);
        var data = new KitMeshData();
        for (int k = 0; k < run.Count; k++)
            TrackBender.Bend(strip, KitBend.Kit(run.ModuleStart(k), run.Scale, KitAnchor.Edge, 20f, 1f, 1f), frame.At, data);

        List<KitChunk> chunks = TrackChunker.Split(data, frame.LapLength, 100f);

        Assert.InRange(frame.LapLength, 2142f, 2143f);
        Assert.Equal(22, TrackChunker.ChunkCount(frame.LapLength, 100f));
        Assert.Equal(22, chunks.Count);
        Assert.Equal(data.Indices.Count, chunks.Sum(c => c.Mesh.Indices.Count));
        foreach (KitChunk c in chunks)
        {
            for (int t = 0; t < c.Mesh.Indices.Count; t += 3)
            {
                float s = 0f;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = c.Mesh.Positions[c.Mesh.Indices[t + k]];
                    Assert.True(p.X >= c.Min.X && p.Y >= c.Min.Y && p.Z >= c.Min.Z && p.X <= c.Max.X && p.Y <= c.Max.Y && p.Z <= c.Max.Z);
                    s += c.Mesh.S[c.Mesh.Indices[t + k]] / 3f;
                }
                Assert.InRange(s, c.Index * 100f, (c.Index + 1) * 100f);
            }
        }
    }

    [Fact]
    public void Chunks_KeepEveryAttribute()
    {
        TrackFrame frame = Frame();
        var data = new KitMeshData();
        TrackBender.Bend(Strip(4f), KitBend.Kit(98f, 1f, KitAnchor.Edge, 20f, 1f, 1f), frame.At, data);   // 98–102: dos trozos

        List<KitChunk> chunks = TrackChunker.Split(data, frame.LapLength, 100f);

        Assert.Equal(new[] { 0, 1 }, chunks.Select(c => c.Index));
        foreach (KitChunk c in chunks)
        {
            int n = c.Mesh.Positions.Count;
            Assert.Equal(n, c.Mesh.Normals.Count);
            Assert.Equal(n, c.Mesh.Uvs.Count);
            Assert.Equal(n, c.Mesh.Uvs2.Count);
            Assert.Equal(n, c.Mesh.Colors.Count);
            Assert.Equal(n, c.Mesh.S.Count);
        }
    }

    // ---- 8. Validación ----

    private static KitPieceKind? Kinds(string id) => id switch
    {
        "strip" => KitPieceKind.Continuous,
        "kerb" => KitPieceKind.Spans,
        "post" => KitPieceKind.Point,
        _ => null
    };

    [Fact]
    public void Validate_KeepsWhatIsRightAndIgnoresTheRestWithWarnings()
    {
        var warnings = new List<string>();
        var raw = new List<KitPlacementInput>
        {
            new() { PieceId = "strip", Side = KitSide.Both },                                              // 0 bien
            new() { PieceId = "nope" },                                                                    // 1 desconocida
            new() { PieceId = "strip", Spans = new[] { new Vector2(0f, 10f) } },                            // 2 tipo
            new() { PieceId = "strip", Side = KitSide.Left },                                              // 3 ya puesta
            new() { PieceId = "kerb", Side = KitSide.Right, Spans = new[] { new Vector2(100f, 150f), new Vector2(50f, 40f),
                new Vector2(140f, 160f), new Vector2(2100f, 2200f) } },                                    // 4: 1 de 4
            new() { PieceId = "kerb", Side = KitSide.Both, Spans = new[] { new Vector2(120f, 130f), new Vector2(300f, 320f) } },   // 5: solape
            new() { PieceId = "kerb", Side = KitSide.Left },                                               // 6 sin tramos
            new() { PieceId = "post", At = 0f, Lateral = 22f },                                            // 7 bien
            new() { PieceId = "post", At = 5000f },                                                        // 8 fuera
            new() { PieceId = "post", Spans = new[] { new Vector2(0f, 1f) } },                              // 9 tipo
        };

        List<KitPlacement> ok = TrackKitLayout.Validate(raw, Kinds, 2142f, warnings);

        Assert.Equal(new[] { "strip", "kerb", "kerb", "post" }, ok.Select(p => p.PieceId));
        Assert.Equal(KitPieceKind.Continuous, ok[0].Kind);
        Assert.Equal(new[] { 100f }, ok[1].Spans.Select(s => s.Start));
        Assert.Equal(new[] { 300f }, ok[2].Spans.Select(s => s.Start));
        Assert.Equal(22f, ok[3].Lateral);
        Assert.Contains(warnings, w => w.Contains("Pieces[1]") && w.Contains("unknown"));
        Assert.Contains(warnings, w => w.Contains("Pieces[2]") && w.Contains("no Spans"));
        Assert.Contains(warnings, w => w.Contains("Pieces[3]") && w.Contains("already placed"));
        Assert.Contains(warnings, w => w.Contains("Pieces[4]") && w.Contains("start must be before end"));
        Assert.Contains(warnings, w => w.Contains("Pieces[4]") && w.Contains("overlaps"));
        Assert.Contains(warnings, w => w.Contains("Pieces[4]") && w.Contains("crosses the finish line"));
        Assert.Contains(warnings, w => w.Contains("Pieces[5]") && w.Contains("same piece"));
        Assert.Contains(warnings, w => w.Contains("Pieces[6]") && w.Contains("needs Spans"));
        Assert.Contains(warnings, w => w.Contains("Pieces[8]") && w.Contains("outside the lap"));
        Assert.Contains(warnings, w => w.Contains("Pieces[9]") && w.Contains("not Spans"));
    }

    [Fact]
    public void Validate_EmptyListChangesNothing()
    {
        var warnings = new List<string>();

        Assert.Empty(TrackKitLayout.Validate(new List<KitPlacementInput>(), Kinds, 2142f, warnings));
        Assert.Empty(warnings);
    }

    [Fact]
    public void Replaces_BarrierLinesOnlyOnTheSidesOfThePlacement()
    {
        var warnings = new List<string>();
        var items = new List<(IReadOnlyList<string>, KitSide)>
        {
            (new[] { KitVisuals.BarrierLinesRight }, KitSide.Both),
            (new[] { KitVisuals.BarrierLinesLeft }, KitSide.Right),
            (new[] { "barrier_lines" }, KitSide.Both),
        };

        HashSet<string> removed = KitVisuals.Collect(items, warnings);

        Assert.Equal(new[] { KitVisuals.BarrierLinesRight }, removed);
        Assert.Single(warnings);
        Assert.Contains(KitVisuals.TrackLines, KitVisuals.Collect(new List<(IReadOnlyList<string>, KitSide)>
            { (new[] { KitVisuals.TrackLines }, KitSide.Left) }, null));
    }

    // ---- 9. Suelo aleatorio ----

    [Fact]
    public void Floor_RandomGivesBothStylesAndAFixedOneAlwaysItself()
    {
        var random = new Random(1234);
        int wet = 0;
        for (int i = 0; i < 1000; i++)
        {
            FloorStyle s = new FloorStyleResolver(FloorStyle.Random, random).Style;
            Assert.NotEqual(FloorStyle.Random, s);
            if (s == FloorStyle.WetComposite)
                wet++;
        }
        Assert.InRange(wet, 400, 600);
        for (int i = 0; i < 50; i++)
        {
            Assert.Equal(FloorStyle.WipeoutHD, new FloorStyleResolver(FloorStyle.WipeoutHD, random).Style);
            Assert.Equal(FloorStyle.WetComposite, new FloorStyleResolver(FloorStyle.WetComposite, random).Style);
        }
    }

    [Fact]
    public void Floor_TheStyleOfARaceDoesNotChange()
    {
        var resolver = new FloorStyleResolver(FloorStyle.Random, new Random(7));
        FloorStyle first = resolver.Style;

        for (int i = 0; i < 100; i++)
            Assert.Equal(first, resolver.Style);
    }

    // ---- Manifiesto ----

    private static KitManifest ProbeManifest()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        string path = Path.Combine(dir!.FullName, "assets", "track_kit", "kit_probe", "kit_probe.manifest.json");
        return KitManifest.Parse(File.ReadAllText(path))!;
    }

    [Fact]
    public void Manifest_TheCalibrationPiece()
    {
        KitManifest m = ProbeManifest();

        Assert.Empty(m.Problems());
        Assert.Equal("kit_probe", m.Piece);
        Assert.Equal(KitAnchor.Edge, m.AnchorOf("M_KitProbePanel"));
        Assert.Equal(4f, m.ModuleLength);
        Assert.Equal(20f, m.ReferenceHalfWidth);
        Assert.Equal("KitProbeModule", m.ByRole(KitManifestObject.Module).Name);
        Assert.Equal("KitProbe", m.ByRole(KitManifestObject.Point).Name);
        Assert.Equal(new[] { "M_KitProbePanel", "M_KitProbeMark" }, m.Object("KitProbeModule").Surfaces.Select(s => s.Material));
        KitManifestLight light = Assert.Single(m.Lights);
        Assert.Equal("L_probe", light.Name);
        Assert.Equal("KitProbe", light.Object);
        Assert.Equal("Cyan", light.Color);
        Assert.Equal(3.1f, light.Position[1], 4);
    }

    [Fact]
    public void Manifest_SurfaceAnchorOverridesThePieceAnchor()
    {
        KitManifest m = KitManifest.Parse("{\"anchor\":\"axis\",\"surfaceAnchors\":{\"M_FloorEdge\":\"edge\"},\"objects\":[]}")!;

        Assert.Equal(KitAnchor.Axis, m.AnchorOf("M_FloorPanel"));
        Assert.Equal(KitAnchor.Edge, m.AnchorOf("M_FloorEdge"));
        Assert.Null(KitManifest.Parse("{ no"));
        Assert.Contains("anchor 'side'", KitManifest.Parse("{\"anchor\":\"side\"}")!.Problems());
    }
}
