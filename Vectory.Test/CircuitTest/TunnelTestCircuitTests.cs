using System.Numerics;
using Vectory.Circuit;
using Vectory.Ghost;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Circuito de pruebas de túneles, circuit_tunnel_test (spec docs/sonido-9-tuneles.md, 2.4)
public class TunnelTestCircuitTests
{
    private const string Name = "circuit_tunnel_test";

    // Firmas de los otros circuitos, para comprobar que no cambian con el nuevo (2.4, prueba 3).
    // La de circuit_01 ya la vigila CenterlineBuilderTests; aquí, con el mismo cálculo que Track.ComputeSignature.
    private const string Circuit01Signature = "57dfd23466f3c04b";
    private const string TestOvalSignature = "6c12e71554827e1b";
    private const string TestHillsSignature = "6799b548b08beb9f";
    private const string TunnelTestSignature = "113fd53c6b53585f";

    private static TrackData Analyze(TrackFile file)
    {
        TrackFrame frame = file.Frame();
        return TrackAnalysis.Analyze(frame.Points, file.TrackWidth, Array.Empty<float>(), 8, maxBanking: frame.MaxAbsBank);
    }

    [Fact]
    public void File_IsATestCircuitWithItsId()
    {
        TrackFile file = TrackFile.Load(Name);

        Assert.Equal("circuit_tunnel_test", file.Id);
        Assert.True(file.IsTest);
        Assert.Equal(40f, file.TrackWidth);
        Assert.Equal(2, file.CheckpointCount);
    }

    // Dos checkpoints, no tres: así ninguno cae dentro del túnel (decisión del usuario en circuito-tunel, etapa 2)
    [Fact]
    public void Checkpoints_AreOutsideTheTunnel()
    {
        TrackFile file = TrackFile.Load(Name);
        List<Vector3> plan = file.Centerline();
        float[] cumulative = CenterlineBuilder.CumulativeDistances(plan);

        List<int> indices = CenterlineBuilder.CheckpointIndices(plan, file.CheckpointCount);

        Assert.Equal(2, indices.Count);
        foreach (int index in indices)
            Assert.False(cumulative[index] >= 821f && cumulative[index] <= 1221f, $"checkpoint en {cumulative[index]} m");
    }

    [Fact]
    public void Data_LengthClockwiseTwoTurnsAndLongestStraight()
    {
        TrackData data = Analyze(TrackFile.Load(Name));

        Assert.InRange(data.Length, 2137f, 2147f);
        Assert.True(data.Clockwise);
        Assert.Equal(2, data.Turns);
        Assert.InRange(data.LongestStraight, 590f, 610f);
    }

    [Fact]
    public void Plan_IsFlatWithoutBanking()
    {
        TrackFile file = TrackFile.Load(Name);
        TrackFrame frame = file.Frame();

        Assert.Empty(file.ElevationKeys);
        Assert.Empty(file.BankKeys);
        Assert.True(frame.IsFlat);
    }

    [Fact]
    public void Tunnel_From821To1221PassesValidationWithoutWarnings()
    {
        TrackFile file = TrackFile.Load(Name);
        List<Vector3> plan = file.Centerline();
        float lap = CenterlineBuilder.CumulativeDistances(plan)[plan.Count];
        var warnings = new List<string>();

        List<TrackSpan> tunnels = TrackElementValidation.ValidateSpans(file.Tunnels, lap, "Tunnels", 40f, warnings);
        TrackElementValidation.CheckCrestsNearTunnels(Array.Empty<float>(), tunnels, 50f, warnings);

        Assert.Equal(new[] { (821f, 1221f) }, tunnels.Select(t => (t.Start, t.End)));
        Assert.Empty(warnings);
    }

    // El túnel va en la recta 2: empieza 50 m después de salir de la curva 1 y acaba 150 m antes de la curva 2
    [Fact]
    public void Tunnel_IsInsideStraight2()
    {
        TrackFile file = TrackFile.Load(Name);
        List<TrackSegment> segments = TrackAnalysis.Segments(file.Centerline());

        TrackSegment straight = segments.Single(s => !s.IsCurve && s.Start > 600f && s.Start < 900f);

        Assert.InRange(straight.Start, 760f, 790f);
        Assert.InRange(straight.Start + straight.Length, 1350f, 1390f);
        Assert.True(821f > straight.Start && 1221f < straight.Start + straight.Length);
    }

    [Fact]
    public void Signatures_OfTheOtherCircuitsAreUnchanged()
    {
        Assert.Equal(Circuit01Signature, Signature("circuit_01"));
        Assert.Equal(TestOvalSignature, Signature("test_oval"));
        Assert.Equal(TestHillsSignature, Signature("test_hills"));
        // Y la suya, que tampoco cambia al ponerle piezas del kit (spec docs/circuito-kit-base.md, 5.2 y prueba 10)
        Assert.Equal(TunnelTestSignature, Signature(Name));
    }

    private static string Signature(string name)
    {
        TrackFile file = TrackFile.Load(name);
        TrackFrame frame = file.Frame();
        return TrackSignature.Compute(frame.Points, file.TrackWidth, frame.SampleBanks);
    }
}
