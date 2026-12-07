using System.Numerics;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Kit de circuito, etapa 3 (spec docs/circuito-kit-base.md, 4.4): reparto del grupo de luces entre los puntos L_* y
// doblado de un punto suelto
public class KitLightPoolTests
{
    private const float Lap = 1000f;

    private static KitLightPool Pool(int slots, params float[] s)
    {
        var points = new KitLightPoint[s.Length];
        for (int i = 0; i < s.Length; i++)
            points[i] = new KitLightPoint(new Vector3(s[i], 0f, 0f), s[i], 1f, 8f, "Cyan");
        return new KitLightPool(points, slots, Lap);
    }

    private static HashSet<float> Lit(KitLightPool pool)
    {
        var lit = new HashSet<float>();
        for (int i = 0; i < pool.Slots; i++)
        {
            int p = pool.PointOf(i);
            if (p >= 0)
                Assert.True(lit.Add(pool.Points[p].S), "un punto con dos luces");
        }
        return lit;
    }

    [Fact]
    public void Assign_TakesTheNearestPointsAheadAndBehind()
    {
        KitLightPool pool = Pool(3, 0f, 100f, 200f, 300f, 400f, 500f);

        pool.Assign(260f);

        Assert.Equal(new HashSet<float> { 200f, 300f, 400f }, Lit(pool));
    }

    [Fact]
    public void Assign_WrapsAroundTheFinishLine()
    {
        KitLightPool pool = Pool(3, 0f, 100f, 500f, 900f, 950f);

        pool.Assign(980f);

        Assert.Equal(new HashSet<float> { 0f, 900f, 950f }, Lit(pool));
    }

    [Fact]
    public void Assign_WithFewerPointsThanLights_LightsEachOnce()
    {
        KitLightPool pool = Pool(6, 10f, 600f);

        pool.Assign(300f);

        Assert.Equal(new HashSet<float> { 10f, 600f }, Lit(pool));
    }

    [Fact]
    public void Fade_RisesOverTheFadeTimeAndStaysAtOne()
    {
        KitLightPool pool = Pool(1, 100f);
        pool.Assign(100f);
        Assert.Equal(0f, pool.WeightOf(0));

        pool.Fade(0.125f, 0.25f);
        Assert.Equal(0.5f, pool.WeightOf(0), 4);
        pool.Fade(0.25f, 0.25f);
        Assert.Equal(1f, pool.WeightOf(0), 4);
    }

    // Una luz no salta: la que sale se apaga del todo antes de pasar a otro punto
    [Fact]
    public void Fade_TheLeavingLightFadesOutBeforeTakingTheNewPoint()
    {
        KitLightPool pool = Pool(1, 100f, 500f);
        pool.Assign(100f);
        pool.Fade(1f, 0.25f);

        pool.Assign(500f);
        Assert.Equal(0, pool.PointOf(0));   // sigue en el de s = 100, apagándose
        pool.Fade(0.125f, 0.25f);
        Assert.Equal(0.5f, pool.WeightOf(0), 4);
        pool.Fade(0.125f, 0.25f);
        Assert.Equal(-1, pool.PointOf(0));

        pool.Assign(500f);
        Assert.Equal(1, pool.PointOf(0));
        Assert.Equal(0f, pool.WeightOf(0));
    }

    [Fact]
    public void Fade_APointWantedAgainFadesBackIn()
    {
        KitLightPool pool = Pool(1, 100f, 500f);
        pool.Assign(100f);
        pool.Fade(1f, 0.25f);
        pool.Assign(500f);
        pool.Fade(0.1f, 0.25f);

        pool.Assign(100f);
        pool.Fade(0.1f, 0.25f);

        Assert.Equal(0, pool.PointOf(0));
        Assert.Equal(1f, pool.WeightOf(0), 4);
    }

    [Fact]
    public void Pool_WithoutPointsOrLights_DoesNothing()
    {
        KitLightPool empty = Pool(6);
        empty.Assign(10f);
        empty.Fade(0.1f, 0.25f);
        Assert.Equal(-1, empty.PointOf(0));

        KitLightPool none = Pool(0, 10f);
        none.Assign(10f);
        none.Fade(0.1f, 0.25f);
        Assert.Equal(0, none.Slots);
    }

    // El punto doblado cae donde caería un vértice en esa posición
    [Fact]
    public void BendPoint_MatchesTheBentVertex()
    {
        TrackFrame frame = TrackFile.Load("circuit_tunnel_test").Frame();
        var bend = KitBend.Kit(400f, 0.99f, KitAnchor.Edge, 20f, 1f, -1f);
        var p = new Vector3(0.5f, 3.1f, 2f);
        var piece = new KitSurface
        {
            Positions = new[] { p, p + Vector3.UnitZ, p + Vector3.UnitX },
            Normals = new[] { Vector3.UnitY, Vector3.UnitY, Vector3.UnitY },
            Indices = new[] { 0, 1, 2 }
        };
        var data = new KitMeshData();
        TrackBender.Bend(piece, bend, frame.At, data);

        Vector3 point = TrackBender.BendPoint(p, bend, frame.At, out float s);

        Assert.True(Vector3.Distance(data.Positions[0], point) < 1e-4f);
        Assert.Equal(data.S[0], s, 4);
    }
}
