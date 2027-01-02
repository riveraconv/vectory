using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Señal de cresta del kit (spec docs/circuito-cresta.md, 11, pruebas 5–6, y 3 y 8): celdas, cruce en el aire,
// colocación, marco, avisos y Replaces de la ficha. La prueba 7 (firmas) la vigila TunnelTestCircuitTests: la franja no
// entra en la firma.
public class CrestBandLayoutTests
{
    private const float Lap = 2000f;

    // CrestWarnings del .tres real (TrackFile no lo lee)
    private static float[] Crests(string circuit)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        string text = File.ReadAllText(Path.Combine(dir!.FullName, "circuits", circuit + ".tres"));
        Match m = Regex.Match(text, @"^CrestWarnings = PackedFloat32Array\(([^)]*)\)", RegexOptions.Multiline);
        return m.Success
            ? m.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray()
            : Array.Empty<float>();
    }

    // ---- 5. Celdas ----

    [Fact]
    public void CellCenters_25PerRowFromMinus19_2To19_2()
    {
        List<float> centers = CrestBandLayout.CellCenters();

        Assert.Equal(25, centers.Count);
        Assert.Equal(-19.2f, centers[0], 3);
        Assert.Equal(19.2f, centers[^1], 3);
        foreach (float xc in centers)
            Assert.True(MathF.Abs(xc) + 0.4f * CrestBandLayout.CellWidth <= 19.9f + 1e-4f, $"celda en {xc}");
    }

    // ---- 6. Cruce en el aire ----

    // Una nave que salta la cresta de TEST HILLS (5 m por encima del suelo, a 100 m/s y 60 pasos por segundo) cruza la
    // muestra del labio una vez: el detector va en planta, la altura no cuenta. En el eje y pegada a una barrera
    [Theory]
    [InlineData(0f)]
    [InlineData(17f)]
    [InlineData(-17f)]
    public void AShipJumpingTheCrestCrossesTheLipOnce(float lateral)
    {
        TrackFrame frame = TrackFile.Load("test_hills").Frame();
        float lip = Crests("test_hills")[0];
        int lipIndex = CrestBandLayout.LipIndex(frame.Cumulative, frame.Count, lip);
        var detector = new LineCrossingDetector(frame.Count);

        int crossings = 0;
        for (float s = lip - 150f; s <= lip + 150f; s += 100f / 60f)
        {
            FramePoint f = frame.At(s);
            Vector3 p = f.PointAt(lateral, 5f);
            detector.Update(frame.NearestIndex(p.X, p.Z, p.Y));
            if (detector.Crossed(lipIndex))
                crossings++;
        }

        Assert.Equal(1, crossings);
    }

    [Fact]
    public void LipIndex_IsTheSampleNearestToTheCrest()
    {
        TrackFrame frame = TrackFile.Load("test_hills").Frame();
        float lip = Crests("test_hills")[0];

        int index = CrestBandLayout.LipIndex(frame.Cumulative, frame.Count, lip);

        Assert.InRange(MathF.Abs(frame.Cumulative[index] - lip), 0f, 5f);
    }

    // ---- Colocación (3.1 y 8) ----

    [Fact]
    public void Crests_OnlyTestHillsHasOneAndItIsTheLip()
    {
        Assert.Empty(Crests("circuit_01"));
        Assert.Empty(Crests("test_oval"));
        Assert.Empty(Crests("circuit_tunnel_test"));
        float[] crests = Crests("test_hills");
        Assert.Single(crests);

        // El labio: la cima del perfil, donde deja de subir y empieza a caer, casi plano (menos de 3°)
        TrackFrame frame = TrackFile.Load("test_hills").Frame();
        float lip = crests[0];
        Assert.True(frame.At(lip - 20f).Slope > 0f);
        Assert.True(frame.At(lip + 20f).Slope < 0f);
        Assert.InRange(MathF.Atan(MathF.Abs(frame.At(lip).Slope)) * 180f / MathF.PI, 0f, 3f);
    }

    [Fact]
    public void Plan_OneVerticalBandPerCrestOnTheAxis()
    {
        List<KitPlacementInput> plan = CrestBandLayout.Plan("crest_chevron_band", new[] { 300f, 996.3f });

        Assert.Equal(2, plan.Count);
        Assert.Equal(new[] { 300f, 996.3f }, plan.Select(p => p.At));
        Assert.All(plan, p =>
        {
            Assert.Equal("crest_chevron_band", p.PieceId);
            Assert.Equal(0f, p.Lateral);
            Assert.True(p.Vertical);
        });
        Assert.Empty(CrestBandLayout.Plan("crest_chevron_band", Array.Empty<float>()));
    }

    // Gira en planta y se ladea con el peralte, sin inclinarse con la pendiente
    [Fact]
    public void Orientation_ForwardIsFlatAndRightFollowsTheBank()
    {
        float bank = 20f * MathF.PI / 180f;
        var planTangent = new Vector3(0f, 0f, -1f);
        var planRight = new Vector3(1f, 0f, 0f);
        // Pista que sube un 10 % con 20° de peralte (borde derecho más alto)
        Vector3 tangent = Vector3.Normalize(new Vector3(0f, 0.1f, -1f));
        Vector3 right = Vector3.Normalize(new Vector3(MathF.Cos(bank), MathF.Sin(bank), 0f));
        Vector3 normal = Vector3.Normalize(Vector3.Cross(right, tangent));
        var f = new FramePoint(0f, Vector3.Zero, tangent, normal, right, planTangent, planRight, 0.1f, 0f, bank);

        CrestBandLayout.Orientation(f, out Vector3 x, out Vector3 y, out Vector3 z);

        Assert.Equal(0f, z.Y, 4);
        Assert.Equal(0f, Vector3.Dot(x, z), 4);
        Assert.Equal(0f, Vector3.Dot(y, z), 4);
        Assert.Equal(0f, Vector3.Dot(x, y), 4);
        Assert.True(y.Y > 0f);
        // Las dos puntas a la misma altura sobre la superficie: x sigue la derecha de la pista
        Assert.Equal(MathF.Sin(bank), x.Y, 3);
    }

    // ---- Avisos (8) ----

    private static List<string> Check(float[] crests, float[]? checkpoints = null, TrackSpan[]? tunnels = null,
        float slope = 0f, float width = 40f)
    {
        var warnings = new List<string>();
        CrestBandLayout.Check(crests, checkpoints ?? Array.Empty<float>(), true, tunnels ?? Array.Empty<TrackSpan>(),
            _ => slope, Lap, width, warnings);
        return warnings;
    }

    [Fact]
    public void Check_AWellPlacedCrestHasNoWarnings()
    {
        Assert.Empty(Check(new[] { 996.3f }, new[] { 500f, 1500f }));
    }

    [Fact]
    public void Check_WarnsInsideOrNearATunnel()
    {
        Assert.Single(Check(new[] { 1000f }, tunnels: new[] { new TrackSpan(900f, 1100f) }));
        Assert.Single(Check(new[] { 1000f }, tunnels: new[] { new TrackSpan(1005f, 1100f) }));
        Assert.Empty(Check(new[] { 1000f }, tunnels: new[] { new TrackSpan(1015f, 1100f) }));
    }

    [Fact]
    public void Check_WarnsNearTheFinishACheckpointOrAnotherCrest()
    {
        Assert.Single(Check(new[] { 20f }));
        Assert.Single(Check(new[] { Lap - 20f }));
        Assert.Single(Check(new[] { 1000f }, new[] { 1025f }));
        Assert.Single(Check(new[] { 1000f, 1020f }));
        Assert.Empty(Check(new[] { 1000f, 1040f }, new[] { 1080f }));
    }

    [Fact]
    public void Check_WarnsASteepLipAndAnotherTrackWidth()
    {
        Assert.Single(Check(new[] { 1000f }, slope: MathF.Tan(4f * MathF.PI / 180f)));
        Assert.Empty(Check(new[] { 1000f }, slope: MathF.Tan(2f * MathF.PI / 180f)));
        Assert.Single(Check(new[] { 1000f }, width: 28f));
    }

    // ---- Lo que se quita (7) ----

    [Fact]
    public void Replaces_TheBandRemovesTheLineBeaconsOnly()
    {
        var warnings = new List<string>();
        string[] replaces = TrackKitMountTests.FichaReplaces("crest_chevron_band", "crest_chevron_band");

        HashSet<string> removed = KitVisuals.Collect(new List<(IReadOnlyList<string>, KitSide)> { (replaces, KitSide.Both) }, warnings);

        Assert.Empty(warnings);
        Assert.Equal(new HashSet<string> { KitVisuals.CrestBeaconsLines }, removed);
    }
}
