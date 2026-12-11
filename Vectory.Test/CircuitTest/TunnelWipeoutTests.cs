using System.Numerics;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Túnel 2.0 del kit, montaje (spec docs/circuito-tunel-wipeout.md, 11, pruebas 1–9, con las decisiones del usuario:
// sección entera colocada una vez como lado derecho y sondas por trozos de 100 m desde la boca). La prueba 8 (firmas de
// los 4 circuitos) la vigila TunnelTestCircuitTests.Signatures_OfTheOtherCircuitsAreUnchanged: el túnel no entra en ella.
public class TunnelWipeoutTests
{
    private const string Circuit = "circuit_tunnel_test";
    private const float CapLength = 3.5f;

    private static TrackFrame Frame() => TrackFile.Load(Circuit).Frame();

    // La sección de la spec (2.2), entera: la mitad derecha del suelo al centro del techo y su espejo
    private static readonly (float X, float Y)[] RightHalf = { (22f, 0f), (22f, 4.5f), (18.5f, 12.5f), (8f, 14.8f), (0f, 14.8f) };

    private static (float X, float Y)[] WholeProfile()
    {
        var points = new List<(float, float)>(RightHalf);
        for (int i = RightHalf.Length - 2; i >= 0; i--)
            points.Add((-RightHalf[i].X, RightHalf[i].Y));
        return points.ToArray();
    }

    // El perfil en z = 0 y z = length, en tiras (como TrackKitTests.Rows)
    private static KitSurface Rows(float length, (float X, float Y)[] points)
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
                s.Normals[k] = Vector3.UnitY;
                s.Colors[k] = new Vector4(0f, 0f, 0f, 1f);
            }
        }
        var idx = new List<int>();
        for (int i = 0; i < n - 1; i++)
            idx.AddRange(new[] { i, i + 1, n + i, i + 1, n + i + 1, n + i });
        s.Indices = idx.ToArray();
        return s;
    }

    private static KitManifest TunnelManifest()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        string path = Path.Combine(dir!.FullName, "assets", "track_kit", "tunnel_wipeout", "tunnel_wipeout.manifest.json");
        return KitManifest.Parse(File.ReadAllText(path))!;
    }

    // ---- 1. Reparto ----

    [Fact]
    public void Layout_ModulesOf24MetresAndCaps()
    {
        var tunnel = new TrackSpan(821f, 1221f);
        KitRun run = TrackKitLayout.Span(tunnel, 24f);
        Assert.Equal(17, run.Count);
        Assert.Equal(23.529f, run.ModuleLength, 3);
        Assert.Equal(1221f, run.End, 3);

        KitRun r480 = TrackKitLayout.Run(0f, 480f, 24f);
        Assert.Equal(20, r480.Count);
        Assert.Equal(24f, r480.ModuleLength, 4);

        KitRun r30 = TrackKitLayout.Run(0f, 30f, 24f);
        Assert.Equal(1, r30.Count);
        Assert.Equal(30f, r30.ModuleLength, 4);

        Assert.Equal(817.5f, TrackKitLayout.CapInStart(tunnel, CapLength), 4);
        Assert.Equal(1221f, TrackKitLayout.CapOutStart(tunnel));
    }

    // ---- 2. Sin huecos en la curva de 150 m ----

    [Fact]
    public void Curve_ConsecutiveModulesMeetOnTheWholeSection()
    {
        TrackFrame frame = Frame();
        KitSurface section = Rows(24f, WholeProfile());
        // Un túnel imaginario por la curva 1 de Circuit_Tunnel-Test (radio 150 m)
        KitRun run = TrackKitLayout.Span(new TrackSpan(320f, 700f), 24f);
        int n = section.Positions.Length / 2;

        for (int k = 0; k < run.Count - 1; k++)
        {
            var a = new KitMeshData();
            var b = new KitMeshData();
            TrackBender.Bend(section, KitBend.Kit(run.ModuleStart(k), run.Scale, KitAnchor.Axis, 20f, 1f, 1f), frame.At, a);
            TrackBender.Bend(section, KitBend.Kit(run.ModuleStart(k + 1), run.Scale, KitAnchor.Axis, 20f, 1f, 1f), frame.At, b);
            for (int i = 0; i < n; i++)
                Assert.True(Vector3.Distance(a.Positions[n + i], b.Positions[i]) < 0.001f, $"módulo {k}, punto {i}");
        }
        Assert.True(run.Count > 10);
    }

    // ---- 3. Anclaje y escala ----

    [Fact]
    public void Anchor_TheFloorVertexAt22mWithHalfWidth20And27mWith25()
    {
        TrackFrame frame = Frame();
        var piece = new KitSurface { Positions = new[] { new Vector3(22f, 0f, 0f), new Vector3(-22f, 0f, 0f) } };
        FramePoint f = frame.At(900f);

        foreach ((float half, float want) in new[] { (20f, 22f), (25f, 27f) })
        {
            float scale = TrackBender.AxisScale(half, 20f, 2f);
            var data = new KitMeshData();
            TrackBender.Bend(piece, KitBend.Kit(900f, 1f, KitAnchor.Axis, half, scale, 1f), frame.At, data);
            Assert.True(Vector3.Distance(f.Position + f.Right * want, data.Positions[0]) < 1e-3f, $"medio ancho {half}");
            Assert.True(Vector3.Distance(f.Position - f.Right * want, data.Positions[1]) < 1e-3f, $"medio ancho {half}");
        }
        Assert.Equal(27f / 22f, TrackBender.AxisScale(25f, 20f, 2f), 6);
    }

    [Fact]
    public void Lights_OfAWholeSectionTakeTheSideOfTheirX()
    {
        KitBend right = KitBend.Kit(821f, 1f, KitAnchor.Axis, 20f, 1f, 1f);

        Assert.Equal(1, TrackBender.LightSide(18.2463f, right));
        Assert.Equal(-1, TrackBender.LightSide(-18.2463f, right));
        // La barrera (Borde): el lado es el de la colocación, como antes
        Assert.Equal(-1, TrackBender.LightSide(0.4f, KitBend.Kit(0f, 1f, KitAnchor.Edge, 20f, 1f, -1f)));
    }

    // ---- KitAutoPlace.Tunnels ----

    [Fact]
    public void AutoPlace_TheModulesGoOnceOnTheTunnelsAsTheRightSide()
    {
        var tunnels = new List<TrackSpan> { new(821f, 1221f) };
        KitPlacementInput input = TrackKitPlanning.TunnelModules("tunnel_wipeout", tunnels)!;

        Assert.Equal(KitSide.Right, input.Side);
        Assert.Equal(new[] { new Vector2(821f, 1221f) }, input.Spans);

        var warnings = new List<string>();
        List<KitPlacement> placements = TrackKitLayout.Validate(new[] { input }, _ => KitPieceKind.Spans, 2142f, warnings);
        Assert.Empty(warnings);
        KitPlacement p = Assert.Single(placements);
        Assert.Equal(new TrackSpan(821f, 1221f), Assert.Single(p.Spans));

        Assert.Null(TrackKitPlanning.TunnelModules("tunnel_wipeout", new List<TrackSpan>()));
    }

    // ---- 4. Balizas ----

    [Fact]
    public void Beacons_TenPerSideFrom811_5To721_5()
    {
        var warnings = new List<string>();
        List<float> spots = TunnelBeaconLayout.Spots(new List<TrackSpan> { new(821f, 1221f) }, CapLength,
            new[] { 500f, 1600f }, 2142f, TunnelBeaconSettings.Default, warnings);

        Assert.Empty(warnings);
        Assert.Equal(10, spots.Count);
        Assert.Equal(811.5f, spots[0], 4);
        Assert.Equal(721.5f, spots[9], 4);

        List<KitPlacementInput> plan = TunnelBeaconLayout.Plan("tunnel_wipeout_beacon", spots, 20f);
        Assert.Equal(20, plan.Count);
        Assert.Equal(10, plan.Count(p => p.Side == KitSide.Right && p.Lateral == 20f));
        Assert.Equal(10, plan.Count(p => p.Side == KitSide.Left && p.Lateral == -20f));
    }

    [Fact]
    public void Beacons_InsideAnotherTunnelAcrossTheFinishOrByACheckpointAreDroppedWithAWarning()
    {
        var warnings = new List<string>();
        var tunnels = new List<TrackSpan> { new(40f, 100f), new(400f, 700f), new(760f, 900f) };
        List<float> spots = TunnelBeaconLayout.Spots(tunnels, CapLength, new[] { 340f }, 2142f, TunnelBeaconSettings.Default,
            warnings);

        // Túnel 1 (40): de la 0,5 hacia atrás cruzan la meta (7 fuera). Túnel 2 (400): la de 340,5 queda a 0,5 m del
        // pórtico en 340. Túnel 3 (760): de la 700,5 hacia atrás caen en el túnel 2 con su tapa de salida (hasta 703,5)
        float[] want =
        {
            30.5f, 20.5f, 10.5f,
            390.5f, 380.5f, 370.5f, 360.5f, 350.5f, 330.5f, 320.5f, 310.5f, 300.5f,
            750.5f, 740.5f, 730.5f, 720.5f, 710.5f
        };
        Assert.Equal(want.Length, spots.Count);
        for (int i = 0; i < want.Length; i++)
            Assert.Equal(want[i], spots[i], 3);
        Assert.Equal(7, warnings.Count(w => w.Contains("tunnel 1") && w.Contains("crosses the finish")));
        Assert.Equal(1, warnings.Count(w => w.Contains("tunnel 2") && w.Contains("checkpoint")));
        Assert.Equal(5, warnings.Count(w => w.Contains("tunnel 3") && w.Contains("inside a tunnel")));
        Assert.Equal(13, warnings.Count);
    }

    [Fact]
    public void Beacons_OnTheLeftTheBeaconIsMirroredOverTheLeftBarrier()
    {
        TrackFrame frame = Frame();
        // La baliza de la spec (3.7): de 0,62 a 0,98 m fuera del borde
        var beacon = new KitSurface
        {
            Positions = new[] { new Vector3(0.62f, 2.97f, -0.6f), new Vector3(0.98f, 3.14f, 0.6f) },
            Normals = new[] { Vector3.UnitY, Vector3.UnitY }
        };
        FramePoint f = frame.At(800f);

        foreach ((bool left, float lateral) in new[] { (false, 20f), (true, -20f) })
        {
            KitSurface m = TrackBender.PointSurface(beacon, left);
            TrackBender.PointFrame(f, lateral, 0f, false, out Vector3 origin, out Vector3 x, out Vector3 y, out Vector3 z);
            Vector3 inner = origin + x * m.Positions[0].X + y * m.Positions[0].Y + z * m.Positions[0].Z;
            Vector3 outer = origin + x * m.Positions[1].X + y * m.Positions[1].Y + z * m.Positions[1].Z;
            float sign = left ? -1f : 1f;
            Assert.Equal(sign * 20.62f, Vector3.Dot(inner - f.Position, f.Right), 3);
            Assert.Equal(sign * 20.98f, Vector3.Dot(outer - f.Position, f.Right), 3);
            // Y el punto de luz, con el mismo lado
            Vector3 p = TrackBender.PointLocal(new Vector3(0.62f, 2.97f, -0.6f), origin, x, y, z, left);
            Assert.True(Vector3.Distance(inner, p) < 1e-4f);
        }
    }

    // ---- 5. Rótulo: quitado (decisión del usuario), sin prueba ----

    // ---- 6. Sondas ----

    [Fact]
    public void Probes_FourInTheCentreOfTheirHundredMetrePiecesFromTheMouth()
    {
        List<TunnelProbe> probes = TunnelProbeLayout.Layout(new List<TrackSpan> { new(821f, 1221f) }, 100f);

        Assert.Equal(new[] { 871f, 971f, 1071f, 1171f }, probes.Select(p => p.S));
        Assert.All(probes, p => Assert.Equal(104f, TunnelProbeLayout.BoxLength(p), 4));

        // 247 m: dos de 100 y una de 47
        List<TunnelProbe> shorter = TunnelProbeLayout.Layout(new List<TrackSpan> { new(2000f, 2247f) }, 100f);
        Assert.Equal(new[] { 2050f, 2150f, 2223.5f }, shorter.Select(p => p.S));
        Assert.Equal(47f, shorter[2].Length, 4);
    }

    [Fact]
    public void Probes_TheTrackOnesInsideOrNearAMouthAreNotPlaced()
    {
        var tunnels = new List<TrackSpan> { new(821f, 1221f) };
        const float lap = 2142f;

        // Las dos de 250 m que caían dentro en Circuit_Tunnel-Test (952 y 1190)
        Assert.False(TunnelProbeLayout.KeepsTrackProbe(952f, tunnels, lap));
        Assert.False(TunnelProbeLayout.KeepsTrackProbe(1190f, tunnels, lap));
        // A menos de 20 m de una boca, tampoco; más lejos, sí
        Assert.False(TunnelProbeLayout.KeepsTrackProbe(805f, tunnels, lap));
        Assert.False(TunnelProbeLayout.KeepsTrackProbe(1235f, tunnels, lap));
        Assert.True(TunnelProbeLayout.KeepsTrackProbe(714f, tunnels, lap));
        Assert.True(TunnelProbeLayout.KeepsTrackProbe(0f, tunnels, lap));
        // Sin túneles, todas
        Assert.True(TunnelProbeLayout.KeepsTrackProbe(952f, new List<TrackSpan>(), lap));
    }

    // ---- 7. Replaces ----

    [Fact]
    public void Replaces_ThePieceRemovesThePanelTunnelOnly()
    {
        string[] replaces = TrackKitMountTests.FichaReplaces("tunnel_wipeout", "tunnel_wipeout");
        Assert.Equal(new[] { KitVisuals.TunnelPanels }, replaces);
        Assert.Empty(TrackKitMountTests.FichaReplaces("tunnel_wipeout", "tunnel_wipeout_beacon"));

        var warnings = new List<string>();
        HashSet<string> removed = KitVisuals.Collect(new List<(IReadOnlyList<string>, KitSide)> { (replaces, KitSide.Right) },
            warnings);
        Assert.Empty(warnings);
        Assert.Equal(new HashSet<string> { KitVisuals.TunnelPanels }, removed);

        // Sin túneles no hay colocación del túnel: nada se sustituye
        Assert.Empty(KitVisuals.Collect(new List<(IReadOnlyList<string>, KitSide)>(), warnings));
    }

    // ---- 9. Manifiesto ----

    [Fact]
    public void Manifest_ObjectsMaterialsLightsAndSection()
    {
        KitManifest m = TunnelManifest();

        Assert.Empty(m.Problems());
        Assert.Equal(KitAnchor.Axis, m.AnchorOf(null));
        Assert.Equal(KitAnchor.Edge, m.AnchorOf("M_TunnelBeacon"));
        Assert.Equal(24f, m.ModuleLength);
        Assert.Equal(20f, m.ReferenceHalfWidth);
        Assert.Equal(2f, m.Margin);
        Assert.Equal("TunnelWipeoutModule", m.ByRole(KitManifestObject.Module).Name);
        Assert.Equal("TunnelWipeoutCapIn", m.ByRole(KitManifestObject.CapIn).Name);
        Assert.Equal("TunnelWipeoutCapOut", m.ByRole(KitManifestObject.CapOut).Name);
        Assert.Equal("TunnelWipeoutBeacon", m.ByRole(KitManifestObject.Point).Name);
        Assert.Equal(CapLength, m.ByRole(KitManifestObject.CapIn).Length);
        Assert.Equal(CapLength, m.ByRole(KitManifestObject.CapOut).Length);
        Assert.Equal(new[]
        {
            "M_TunnelPanel", "M_TunnelPanelSector", "M_TunnelGap", "M_TunnelChannel", "M_TunnelLine", "M_TunnelLineCenter",
            "M_TunnelOuter", "M_TunnelMouth", "M_TunnelMouthEdge", "M_TunnelBeacon"
        }, m.Materials);
        Assert.Equal(6, m.Lights.Count(l => l.Name.StartsWith("L_TunnelLight_") && l.Object == "TunnelWipeoutModule"));
        Assert.Equal(3, m.Lights.Count(l => l.Position[0] > 0f));

        Assert.True(m.IsWholeSection);
        Assert.Equal(63.962f, m.Section.Perimeter, 2);
        Assert.Equal(14.8f, m.Section.Apex, 4);
        Assert.Equal(5, m.Section.ProfileRightHalf.Count);
        Assert.Equal(7, m.Section.Edges.Length);
    }

    [Fact]
    public void Manifest_WithoutSectionIsNotWhole()
    {
        KitManifest m = KitManifest.Parse("{\"anchor\":\"axis\",\"objects\":[]}")!;

        Assert.Null(m.Section);
        Assert.False(m.IsWholeSection);
    }

    // ---- Fichas y materiales (4.1 y decisiones del usuario 2, 4 y 5) ----

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        return File.ReadAllText(Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray()));
    }

    private static string Field(string tres, string key)
    {
        var m = System.Text.RegularExpressions.Regex.Match(tres, $"^{key} = (.*)$", System.Text.RegularExpressions.RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value.Trim() : "";
    }

    [Fact]
    public void Fichas_ModuleBySpansAndBeaconPointBothAutoPlacedOnTunnelsWithoutRealLights()
    {
        string module = RepoFile("assets", "track_kit", "tunnel_wipeout", "tunnel_wipeout.tres");
        string beacon = RepoFile("assets", "track_kit", "tunnel_wipeout", "tunnel_wipeout_beacon.tres");

        Assert.Equal("\"tunnel_wipeout\"", Field(module, "Id"));
        Assert.Equal(((int)KitPieceKind.Spans).ToString(), Field(module, "Kind"));
        Assert.Equal(((int)KitAutoPlace.Tunnels).ToString(), Field(module, "AutoPlace"));
        Assert.Equal("\"TunnelWipeoutModule\"", Field(module, "Object"));
        Assert.Equal("false", Field(module, "RealLights"));

        Assert.Equal("\"tunnel_wipeout_beacon\"", Field(beacon, "Id"));
        Assert.Equal(((int)KitPieceKind.Point).ToString(), Field(beacon, "Kind"));
        Assert.Equal(((int)KitAutoPlace.Tunnels).ToString(), Field(beacon, "AutoPlace"));
        Assert.Equal("\"TunnelWipeoutBeacon\"", Field(beacon, "Object"));
        Assert.Equal("false", Field(beacon, "RealLights"));
    }

    [Theory]
    [InlineData("M_TunnelLine")]
    [InlineData("M_TunnelLineCenter")]
    [InlineData("M_TunnelMouthEdge")]
    [InlineData("M_TunnelBeacon")]
    public void Materials_TheEmissiveOnesAreKitEmissiveInTheBarrierBlue(string name)
    {
        string tres = RepoFile("assets", "track_kit", "tunnel_wipeout", "materials", name + ".tres");
        Assert.Contains("res://shaders/track_kit/kit_emissive.gdshader", tres);
        Assert.Contains("\"light_color\": \"KitBarrierGlow\"", tres);
        Assert.DoesNotContain("Orange", tres);
        Assert.DoesNotContain("\"Cyan\"", tres);
    }

    [Fact]
    public void Materials_TheTunnelBlueIs4A7DFF()
    {
        string palette = RepoFile("scripts", "Core", "Palette.cs");
        Assert.Matches("KitBarrierGlow = new Color\\(\"4A7DFF\"\\)", palette);
    }

    // ---- Sin túneles, nada ----

    [Fact]
    public void WithoutTunnels_NoBeaconsNorProbesAndEveryTrackProbeStays()
    {
        var none = new List<TrackSpan>();
        var warnings = new List<string>();

        Assert.Empty(TunnelBeaconLayout.Spots(none, CapLength, new[] { 500f }, 2142f, TunnelBeaconSettings.Default, warnings));
        Assert.Empty(TunnelBeaconLayout.Plan("tunnel_wipeout_beacon", new List<float>(), 20f));
        Assert.Empty(warnings);
        Assert.Empty(TunnelProbeLayout.Layout(none, 100f));
        for (float s = 0f; s < 2142f; s += 250f)
            Assert.True(TunnelProbeLayout.KeepsTrackProbe(s, none, 2142f));
    }

    [Fact]
    public void Probes_TheMouthMarginWorksAcrossTheFinish()
    {
        // Túnel que empieza a 5 m de la meta: la sonda de la pista en 2135 (7 m antes de la meta) está a 17 m de la boca
        var tunnels = new List<TrackSpan> { new(5f, 100f) };
        Assert.False(TunnelProbeLayout.KeepsTrackProbe(2135f, tunnels, 2142f));
        Assert.True(TunnelProbeLayout.KeepsTrackProbe(2100f, tunnels, 2142f));
    }

    [Fact]
    public void Lights_OnTheTunnelBendTheRightHalfGoesRightAndTheLeftHalfLeft()
    {
        TrackFrame frame = Frame();
        KitManifest m = TunnelManifest();
        KitBend b = KitBend.Kit(900f, 1f, m.AnchorOf(null), 20f, 1f, 1f);
        foreach (KitManifestLight l in m.Lights)
        {
            var local = new Vector3(l.Position[0], l.Position[1], l.Position[2]);
            Vector3 world = TrackBender.BendPoint(local, b, frame.At, out float s);
            FramePoint f = frame.At(s);
            float lateral = Vector3.Dot(world - f.Position, f.Right);
            int side = TrackBender.LightSide(local.X, b);
            Assert.Equal(MathF.Sign(l.Position[0]), side);
            Assert.Equal(side, MathF.Sign(lateral));
            Assert.Equal(MathF.Abs(l.Position[0]), MathF.Abs(lateral), 2);
        }
    }
}
