using System.Numerics;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Túnel de paneles (spec docs/circuito-tunel.md, 8): manifiesto, reparto, doblado y latido.
// La validación de los tramos (prueba 2) la cubren los ValidateSpans_* y CrestInsideOrJustBeforeATunnel_Warns de
// TrackElementsTests; el circuito y las firmas (8 y 9), TunnelTestCircuitTests.
public class TunnelPanelsTests
{
    private static TunnelManifest LoadManifest()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        string path = Path.Combine(dir!.FullName, "assets", "tunnels", "tunnel_panels.manifest.json");
        return TunnelManifest.Parse(File.ReadAllText(path))!;
    }

    // Una pieza de prueba: los puntos (x, y) dados en z = 0 y en z = 8, con UV = (u, y / 11)
    private static TunnelSurface Rows(params (float X, float Y, float U)[] points)
    {
        var s = new TunnelSurface
        {
            Positions = new Vector3[points.Length * 2],
            Normals = new Vector3[points.Length * 2],
            Uvs = new Vector2[points.Length * 2],
            Indices = Array.Empty<int>()
        };
        for (int i = 0; i < points.Length; i++)
        {
            for (int r = 0; r < 2; r++)
            {
                int k = r * points.Length + i;
                s.Positions[k] = new Vector3(points[i].X, points[i].Y, r * 8f);
                s.Normals[k] = Vector3.UnitY;
                s.Uvs[k] = new Vector2(points[i].U, points[i].Y / 11f);
            }
        }
        return s;
    }

    private static TrackFrame Frame() => TrackFile.Load("circuit_tunnel_test").Frame();

    // ---- 1. Manifiesto ----

    [Fact]
    public void Manifest_HasThePiecesMaterialsAndProfile()
    {
        TunnelManifest m = LoadManifest();

        Assert.Empty(m.Missing());
        Assert.Equal(3, m.Pieces.Count);
        Assert.Equal(6, m.Materials.Count);
        Assert.Equal(14f, m.Width);
        Assert.Equal(11f, m.Height);
        Assert.InRange(m.Perimeter, 42.229f, 42.249f);
        Assert.Equal(TunnelData.ModuleLength, m.ModuleLength);
        Assert.Equal(TunnelData.MouthLength, m.MouthLength, 4);
        Assert.Equal(TunnelData.ProfileHalfWidth, m.Width);
    }

    [Fact]
    public void Manifest_EachPieceHasItsSurfaces()
    {
        TunnelManifest m = LoadManifest();

        Assert.Equal(new[] { "M_TunnelShell", "M_TunnelSeam", "M_TunnelStrip", "M_TunnelOuter" },
            m.Piece(TunnelManifest.ModulePiece).Surfaces.Select(s => s.Material));
        foreach (string mouth in new[] { TunnelManifest.MouthInPiece, TunnelManifest.MouthOutPiece })
            Assert.Equal(new[] { "M_TunnelFrame", "M_TunnelEdge" }, m.Piece(mouth).Surfaces.Select(s => s.Material));
    }

    [Fact]
    public void Manifest_UnreadableIsNull()
    {
        Assert.Null(TunnelManifest.Parse("{ no"));
    }

    // ---- 3. Reparto ----

    [Theory]
    [InlineData(400f, 50, 8f)]
    [InlineData(403f, 50, 8.06f)]
    [InlineData(30f, 4, 7.5f)]
    [InlineData(4f, 1, 4f)]      // nunca menos de un módulo
    [InlineData(36f, 5, 7.2f)]   // 4,5 → 5, como Math.round de la maqueta
    public void Layout_ModulesOfAboutEightMetres(float length, int count, float moduleLength)
    {
        TunnelLayout layout = TunnelData.Layout(new TrackSpan(821f, 821f + length));

        Assert.Equal(count, layout.ModuleCount);
        Assert.Equal(moduleLength, layout.ModuleLength, 3);
        Assert.Equal(821f + (count - 1) * moduleLength, layout.ModuleStart(count - 1), 2);
    }

    [Fact]
    public void Layout_MouthsBeforeTheStartAndAtTheEnd()
    {
        TunnelLayout layout = TunnelData.Layout(new TrackSpan(821f, 1221f));

        Assert.Equal(821f - 1.6f, layout.MouthInStart, 4);
        Assert.Equal(1221f, layout.MouthOutStart);
    }

    [Fact]
    public void LateralScale_OneForTheMockupTrackAndWiderForWiderTracks()
    {
        Assert.Equal(1f, TunnelData.LateralScale(12f), 5);
        Assert.Equal(22f / 14f, TunnelData.LateralScale(20f), 5);
    }

    // ---- 4. Doblar en recta ----

    [Fact]
    public void Bend_OnAStraightFollowsTheFrame()
    {
        TrackFrame frame = Frame();
        TunnelLayout layout = TunnelData.Layout(new TrackSpan(821f, 1221f));
        var data = new TunnelMeshData();

        TunnelBender.Bend(Rows((14f, 0f, 0f), (0f, 11f, 0.5f)), layout.ModuleStart(0), layout.ModuleScale, 1f,
            layout.Start, frame.At, data);

        FramePoint a = frame.At(821f);
        FramePoint b = frame.At(829f);
        Assert.True(Vector3.Distance(a.Position + a.Right * 14f, data.Positions[0]) < 1e-3f);
        Assert.True(Vector3.Distance(b.Position + b.Normal * 11f, data.Positions[3]) < 1e-3f);
    }

    [Fact]
    public void Bend_ScalesTheSideButNotTheHeight()
    {
        TrackFrame frame = Frame();
        var data = new TunnelMeshData();

        TunnelBender.Bend(Rows((14f, 5f, 0f)), 900f, 1f, 22f / 14f, 821f, frame.At, data);

        FramePoint f = frame.At(900f);
        Assert.True(Vector3.Distance(f.Position + f.Right * 22f + f.Normal * 5f, data.Positions[0]) < 1e-3f);
    }

    // ---- 5. Sin huecos en curva ----

    [Fact]
    public void Bend_InTheCurveConsecutiveModulesShareTheirEdge()
    {
        TrackFrame frame = Frame();
        // Curva 1 de Circuit_Tunnel-Test (radio 150 m), 403 m: módulos de 8,06 m
        TunnelLayout layout = TunnelData.Layout(new TrackSpan(320f, 723f));
        TunnelSurface piece = Rows((14f, 0f, 0f), (9f, 9f, 0.2f), (0f, 11f, 0.5f), (-12f, 6f, 0.9f), (-14f, 0f, 1f));
        int rowLength = 5;

        for (int k = 0; k < layout.ModuleCount - 1; k++)
        {
            var a = new TunnelMeshData();
            var b = new TunnelMeshData();
            TunnelBender.Bend(piece, layout.ModuleStart(k), layout.ModuleScale, 1f, layout.Start, frame.At, a);
            TunnelBender.Bend(piece, layout.ModuleStart(k + 1), layout.ModuleScale, 1f, layout.Start, frame.At, b);
            for (int i = 0; i < rowLength; i++)
                Assert.True(Vector3.Distance(a.Positions[rowLength + i], b.Positions[i]) < 0.001f, $"módulo {k}, punto {i}");
        }
    }

    // ---- 6. UV2 ----

    [Fact]
    public void Uv2_DistanceFromTheEntranceAndTheProfileU()
    {
        TrackFrame frame = Frame();
        TunnelLayout layout = TunnelData.Layout(new TrackSpan(821f, 1224f));
        TunnelSurface piece = Rows((14f, 0f, 0f), (0f, 11f, 0.5f));
        var data = new TunnelMeshData();

        TunnelBender.BendTunnel(layout, 1f, piece, null, null, frame.At, data);

        Assert.Equal(0f, data.Uvs2[0].X, 3);
        Assert.Equal(layout.Length, data.Uvs2[^1].X, 2);
        for (int i = 0; i < data.Uvs.Count; i++)
            Assert.Equal(data.Uvs[i].X, data.Uvs2[i].Y);
        Assert.Equal(piece.Uvs[3], data.Uvs[3]);
    }

    [Fact]
    public void BendTunnel_ModulesAndMouths()
    {
        TrackFrame frame = Frame();
        TunnelLayout layout = TunnelData.Layout(new TrackSpan(821f, 1221f));
        TunnelSurface piece = Rows((14f, 0f, 0f));
        var data = new TunnelMeshData();

        TunnelBender.BendTunnel(layout, 1f, piece, piece, piece, frame.At, data);

        Assert.Equal((50 + 2) * 2, data.Positions.Count);
        Assert.Equal(-1.6f, data.Uvs2[100].X, 3);   // boca de entrada, su cara frontal
        Assert.Equal(400f, data.Uvs2[102].X, 3);    // boca de salida, desde el fin
    }

    // ---- 7. Latido ----

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(0.2f, 0.6f)]
    [InlineData(0.5f, 0f)]
    [InlineData(0.99f, 0.96f)]
    public void Beat_TwoBeatsPerCycle(float phase, float expected)
    {
        Assert.Equal(expected, TunnelBeat.Beat(phase), 2);
    }

    [Fact]
    public void Beat_AdvancesThroughTheTunnel()
    {
        // A 250 m de la entrada, el mismo latido llega 1 s más tarde
        Assert.Equal(TunnelBeat.Phase(1f, 0f), TunnelBeat.Phase(2f, 250f), 4);
        Assert.Equal(0f, TunnelBeat.Phase(0f, 0f));
    }
}
