using System.Numerics;
using Vectory.Circuit;
using Xunit.Abstractions;

namespace Vectory.Test.CircuitTest;

// Escenografía de las ambientaciones (spec docs/circuito-luz-ambiente.md, 5.1 a 5.3): ciudad, anclajes y polvo
public class SceneryTests
{
    private static readonly string[] Circuits = { "circuit_01", "test_oval", "test_hills", "circuit_tunnel_test", "amber_city_layout" };

    private readonly ITestOutputHelper _output;

    public SceneryTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static CityPlan CityOf(string name, out TrackFrame frame)
    {
        TrackFile file = TrackFile.Load(name);
        frame = file.Frame();
        CityGenerator.PlanBox(frame.Plan, out Vector2 min, out Vector2 max);
        float lowest = TrackFile.TrackY + frame.MinElevation;
        return CityGenerator.Generate(min, max, lowest, CityGenerator.SeedFor(file.Id, 0));
    }

    // ---------- Semilla ----------

    [Fact]
    public void Fnv1a_KnownValues()
    {
        Assert.Equal(0x811C9DC5u, CityGenerator.Fnv1a(""));
        Assert.Equal(0xE40C292Cu, CityGenerator.Fnv1a("a"));
        Assert.Equal(0xBF9CF968u, CityGenerator.Fnv1a("foobar"));
    }

    [Fact]
    public void Seed_ZeroUsesTheIdHash_OtherwiseItsOwn()
    {
        Assert.Equal(unchecked((int)CityGenerator.Fnv1a("circuit_01")), CityGenerator.SeedFor("circuit_01", 0));
        Assert.Equal(1234, CityGenerator.SeedFor("circuit_01", 1234));
        Assert.NotEqual(CityGenerator.SeedFor("circuit_01", 0), CityGenerator.SeedFor("test_oval", 0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void StreamSeeds_AreValidForParkMiller(int seed)
    {
        foreach (int stream in new[] { 1, 9, 13 })
        {
            int s = CityGenerator.StreamSeed(seed, stream);
            Assert.InRange(s, 1, 2147483646);
        }
        Assert.NotEqual(CityGenerator.StreamSeed(seed, 1), CityGenerator.StreamSeed(seed, 9));
    }

    // ---------- Ciudad ----------

    [Fact]
    public void City_SameSeed_SameCity()
    {
        CityPlan a = CityOf("circuit_01", out _);
        CityPlan b = CityOf("circuit_01", out _);

        Assert.Equal(a.Buildings, b.Buildings);
        Assert.Equal(a.Tiers, b.Tiers);
        Assert.Equal(a.Roofs, b.Roofs);
        Assert.Equal(a.Antennas, b.Antennas);
        Assert.Equal(a.Beacons, b.Beacons);
        Assert.Equal(a.Neons, b.Neons);
    }

    [Fact]
    public void City_OtherSeed_OtherCity()
    {
        var min = new Vector2(-300f, -500f);
        var max = new Vector2(300f, 500f);
        CityPlan a = CityGenerator.Generate(min, max, -2f, 1);
        CityPlan b = CityGenerator.Generate(min, max, -2f, 2);

        Assert.NotEqual(a.Buildings[0].X, b.Buildings[0].X);
    }

    [Fact]
    public void City_GroundAndCeiling_FromTheLowestPoint()
    {
        CityPlan plan = CityGenerator.Generate(new Vector2(-100f), new Vector2(100f), -12f, 5);

        Assert.Equal(-272f, plan.GroundY, 3);
        Assert.Equal(-112f, plan.Ceiling, 3);
        Assert.Equal(Vector2.Zero, plan.Center);
    }

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_oval")]
    [InlineData("test_hills")]
    [InlineData("circuit_tunnel_test")]
    [InlineData("amber_city_layout")]
    public void City_NothingInsideTheBoxGoesAboveTheCeiling(string name)
    {
        CityPlan plan = CityOf(name, out _);

        foreach (CityBox b in plan.Tiers.Concat(plan.Roofs).Concat(plan.Antennas))
        {
            if (CityGenerator.TouchesZone(plan, b.Base.X, b.Base.Z, b.Size.X * 0.5f, b.Size.Z * 0.5f))
                Assert.True(b.Top <= plan.Ceiling + 1e-3f, $"{name}: caja en ({b.Base.X:0}, {b.Base.Z:0}) hasta {b.Top:0.0}");
        }
        foreach (CityNeon n in plan.Neons)
        {
            float halfX = n.Turned ? 0f : 6f;
            float halfZ = n.Turned ? 6f : 0f;
            if (CityGenerator.TouchesZone(plan, n.Center.X, n.Center.Z, halfX, halfZ))
                Assert.True(n.Top <= plan.Ceiling + 1e-3f, $"{name}: neón hasta {n.Top:0.0}");
        }
        foreach (Vector3 p in plan.Beacons)
        {
            if (CityGenerator.TouchesZone(plan, p.X, p.Z, 3.5f, 3.5f))
                Assert.True(p.Y <= plan.Ceiling, $"{name}: baliza a {p.Y:0.0}");
        }
    }

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_hills")]
    public void City_KeepsTheMinimumGap(string name)
    {
        CityPlan plan = CityOf(name, out _);
        List<CityBuilding> all = plan.Buildings;

        for (int i = 0; i < all.Count; i++)
        {
            for (int j = i + 1; j < all.Count; j++)
            {
                CityBuilding a = all[i], b = all[j];
                bool overlapX = MathF.Abs(a.X - b.X) < (a.Width + b.Width) * 0.5f + 6f - 1e-3f;
                bool overlapZ = MathF.Abs(a.Z - b.Z) < (a.Depth + b.Depth) * 0.5f + 6f - 1e-3f;
                Assert.False(overlapX && overlapZ, $"{name}: {i} y {j} a menos de 6 m");
            }
        }
    }

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_oval")]
    [InlineData("test_hills")]
    [InlineData("circuit_tunnel_test")]
    [InlineData("amber_city_layout")]
    public void City_CountsAreTheExpected(string name)
    {
        CityPlan plan = CityOf(name, out _);
        int outside = plan.Buildings.Count(b => !b.Under);
        int tall = plan.Buildings.Count(b => !b.Under && !b.Tower && b.Height > 200f);
        _output.WriteLine($"{name}: buildings={plan.Buildings.Count} under={plan.Buildings.Count - outside} " +
            $"towers={plan.Towers} tall={tall} tiers={plan.Tiers.Count} roofs={plan.Roofs.Count} " +
            $"antennas={plan.Antennas.Count} neons={plan.Neons.Count}");

        Assert.Equal(900, plan.Buildings.Count);
        Assert.InRange(plan.Towers, (int)(outside * 0.025f), (int)(outside * 0.08f));
        // Torres y el 35 % de los de más de 200 m (de ±40 %)
        Assert.InRange(plan.Antennas.Count, plan.Towers + (int)(tall * 0.2f), plan.Towers + (int)(tall * 0.5f) + 1);
        Assert.Equal(plan.Antennas.Count, plan.Beacons.Count);
        Assert.InRange(plan.Roofs.Count, plan.Buildings.Count, plan.Buildings.Count * 3);
        Assert.InRange(plan.Tiers.Count, plan.Buildings.Count, plan.Buildings.Count * 3);
        Assert.NotEmpty(plan.Neons);
    }

    [Fact]
    public void City_HeightsAndBodiesFollowTheSpec()
    {
        CityPlan plan = CityOf("circuit_01", out _);

        foreach (CityBuilding b in plan.Buildings)
        {
            if (b.Under)
                Assert.InRange(b.Height, 30f, 160f);
            else if (b.Tower)
                Assert.InRange(b.Height, 380f, 560f);
            else
                Assert.InRange(b.Height, 60f, 300f * 1.4f);
            Assert.InRange(b.Width, 30f, 80f);
            Assert.InRange(b.Depth, 30f, 80f);
            Assert.InRange(MathF.Sqrt((b.X - plan.Center.X) * (b.X - plan.Center.X) + (b.Z - plan.Center.Y) * (b.Z - plan.Center.Y)), 0f, 2600f);
        }
        // Cada edificio, sus cuerpos de abajo arriba hasta su altura, cada uno más estrecho que el de abajo
        int t = 0;
        foreach (CityBuilding b in plan.Buildings)
        {
            int n = b.Height > 220f ? 3 : b.Height > 120f ? 2 : 1;
            float y = plan.GroundY;
            for (int k = 0; k < n; k++, t++)
            {
                CityBox tier = plan.Tiers[t];
                Assert.True(MathF.Abs(y - tier.Base.Y) < 0.01f);
                if (k > 0)
                {
                    Assert.InRange(tier.Size.X / plan.Tiers[t - 1].Size.X, 0.74f - 1e-4f, 0.82f + 1e-4f);
                    Assert.InRange(tier.Size.Z / plan.Tiers[t - 1].Size.Z, 0.74f - 1e-4f, 0.82f + 1e-4f);
                }
                y = tier.Top;
            }
            Assert.True(MathF.Abs(plan.GroundY + b.Height - y) < 0.01f);
        }
        Assert.Equal(plan.Tiers.Count, t);
    }

    // La caja de cada circuito del catálogo, con su margen, cabe en el disco de 2,6 km
    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_oval")]
    [InlineData("test_hills")]
    [InlineData("circuit_tunnel_test")]
    [InlineData("amber_city_layout")]
    public void CatalogCircuits_TheirBoxFitsInTheDisc(string name)
    {
        TrackFile file = TrackFile.Load(name);
        TrackFrame frame = file.Frame();
        CityGenerator.PlanBox(frame.Plan, out Vector2 min, out Vector2 max);
        Vector2 half = (max - min) * 0.5f + new Vector2(80f);
        _output.WriteLine($"{name}: box {max.X - min.X:0} x {max.Y - min.Y:0} m, corner +80 at {half.Length():0} m");

        Assert.True(half.Length() < 2600f, $"{name}: la esquina de la caja + 80 m está a {half.Length():0} m");
    }

    [Fact]
    public void Sectors_CoverTheDisc()
    {
        var c = new Vector2(10f, 20f);
        Assert.Equal(0, CityGenerator.SectorOf(c.X - 100f, c.Y - 1f, c, 8));
        Assert.Equal(7, CityGenerator.SectorOf(c.X - 100f, c.Y + 1f, c, 8));
        Assert.Equal(4, CityGenerator.SectorOf(c.X + 100f, c.Y + 1f, c, 8));
        Assert.Equal(0, CityGenerator.SectorOf(5f, 5f, c, 1));
    }

    // ---------- Anclajes ----------

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_hills")]
    public void Anchors_Every45m_OnBothSides_FollowingTheSlab(string name)
    {
        TrackFrame frame = TrackFile.Load(name).Frame();
        Vector3[] tops = AnchorField.Tops(frame.At, frame.LapLength, 21.6f);
        int stations = (int)MathF.Ceiling(frame.LapLength / 45f);

        Assert.Equal(stations * 2, tops.Length);
        for (int k = 0; k < stations; k++)
        {
            FramePoint f = frame.At(k * 45f);
            Assert.True(Vector3.Distance(f.PointAt(21.6f, -1.2f), tops[2 * k]) < 1e-3f);
            Assert.True(Vector3.Distance(f.PointAt(-21.6f, -1.2f), tops[2 * k + 1]) < 1e-3f);
            Assert.True(Vector3.Dot(tops[2 * k] - f.Position, f.Right) > 0f);
            Assert.True(Vector3.Dot(tops[2 * k + 1] - f.Position, f.Right) < 0f);
        }
    }

    [Fact]
    public void Anchors_HangStraightDown_FadingWithThePower()
    {
        Vector3[] tops = { new(1f, 2f, 3f) };
        AnchorField.Segments(tops, out Vector3[] p, out float[] w);

        Assert.Equal(16, p.Length);
        Assert.Equal(new Vector3(1f, 2f, 3f), p[0]);
        Assert.Equal(new Vector3(1f, 2f - 160f, 3f), p[15]);
        Assert.Equal(1f, w[0], 5);
        Assert.Equal(0f, w[15], 5);
        Assert.Equal(MathF.Pow(1f - 1f / 8f, 1.8f), w[1], 5);
        for (int i = 0; i < p.Length; i++)
            Assert.Equal(1f, p[i].X);
    }

    [Fact]
    public void Anchors_Stations()
    {
        Assert.Equal(3, AnchorField.StationCount(90.5f));
        Assert.Equal(2, AnchorField.StationCount(90f));
        Assert.Equal(0, AnchorField.StationCount(0f));
    }

    // ---------- Polvo ----------

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_hills")]
    public void Dust_OneEvery1_5m_OnRandomSides_InRange(string name)
    {
        TrackFrame frame = TrackFile.Load(name).Frame();
        Vector3[] motes = DustField.Generate(frame.At, frame.LapLength);
        int expected = (int)MathF.Ceiling(frame.LapLength / 1.5f);

        Assert.InRange(motes.Length, expected - 1, expected + 1);
        int right = 0;
        for (int i = 0; i < motes.Length; i++)
        {
            FramePoint f = frame.At(i * 1.5f);
            Vector3 d = motes[i] - f.Position;
            float lateral = Vector3.Dot(d, f.Right);
            float height = Vector3.Dot(d, f.Normal);
            Assert.InRange(MathF.Abs(lateral), 26f - 1e-2f, 96f + 1e-2f);
            Assert.InRange(height, -40f - 1e-2f, 50f + 1e-2f);
            if (lateral > 0f)
                right++;
        }
        Assert.InRange(right, motes.Length * 0.45f, motes.Length * 0.55f);
    }

    [Fact]
    public void Dust_SameSeed_SameMotes()
    {
        TrackFrame frame = TrackFile.Load("circuit_01").Frame();
        Assert.Equal(DustField.Generate(frame.At, frame.LapLength), DustField.Generate(frame.At, frame.LapLength));
    }

    [Fact]
    public void Dust_ParticlesFractions()
    {
        Assert.Equal(0.5f, DustField.Fraction(0));
        Assert.Equal(0.75f, DustField.Fraction(1));
        Assert.Equal(1f, DustField.Fraction(2));
        Assert.Equal(0.5f, DustField.Fraction(-3));
        Assert.Equal(1f, DustField.Fraction(7));
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(0.75f)]
    [InlineData(1f)]
    public void Dust_CutByRank_KeepsTheFraction_AllAlongTheLap(float fraction)
    {
        const int count = 4000;
        Assert.InRange(DustField.Drawn(count, fraction), (int)(count * fraction) - 2, (int)(count * fraction) + 2);
        // En cada décimo de la vuelta, también la fracción
        for (int part = 0; part < 10; part++)
        {
            int kept = 0;
            for (int i = part * 400; i < (part + 1) * 400; i++)
            {
                if (DustField.Rank(i) < fraction)
                    kept++;
            }
            Assert.InRange(kept, 400 * fraction - 4, 400 * fraction + 4);
        }
    }
}
