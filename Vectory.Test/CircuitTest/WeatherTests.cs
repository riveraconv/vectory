using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Test.CircuitTest;

// Estrellas y lluvia de las ambientaciones (spec docs/circuito-luz-ambiente.md, 5.4)
public class WeatherTests
{
    [Fact]
    public void MockupRandom_IsParkMiller()
    {
        var r = new MockupRandom(31);
        Assert.Equal(31.0 * 16807 / 2147483647.0, r.Next(), 12);
        Assert.Equal(31.0 * 16807 * 16807 % 2147483647 / 2147483647.0, r.Next(), 12);
    }

    [Fact]
    public void MockupRandom_SeedZeroIsOne()
    {
        Assert.Equal(new MockupRandom(1).Next(), new MockupRandom(0).Next());
    }

    [Fact]
    public void Stars_SameSeed_SameStars()
    {
        Vector3[] a = StarField.Generate();
        Vector3[] b = StarField.Generate();
        Assert.Equal(a, b);
        Assert.NotEqual(a, StarField.Generate(StarField.DefaultCount, 32));
    }

    [Fact]
    public void Stars_CountIsTheRequested()
    {
        Assert.Equal(2500, StarField.Generate().Length);
        Assert.Equal(10, StarField.Generate(10).Length);
        Assert.Empty(StarField.Generate(0));
    }

    [Fact]
    public void Stars_AreOnTheSphere_AboveTheHorizon()
    {
        foreach (Vector3 p in StarField.Generate())
        {
            Assert.Equal(StarField.DefaultRadius, p.Length(), 1);
            Assert.True(p.Y >= StarField.MinHeight * StarField.DefaultRadius - 0.01f, $"{p}");
        }
    }

    [Fact]
    public void Stars_FirstIsTheMockupFormula()
    {
        var r = new MockupRandom(31);
        double a = r.Next() * Math.PI * 2.0;
        double y = Math.Pow(r.Next(), 0.7) * 0.98 + 0.02;
        double rr = Math.Sqrt(1.0 - y * y);
        Vector3 first = StarField.Generate(1)[0];

        Assert.Equal(Math.Cos(a) * rr * 3800.0, first.X, 2);
        Assert.Equal(y * 3800.0, first.Y, 2);
        Assert.Equal(Math.Sin(a) * rr * 3800.0, first.Z, 2);
    }

    [Theory]
    [InlineData(0, 1200)]
    [InlineData(1, 3200)]
    [InlineData(2, 5000)]
    [InlineData(-1, 1200)]
    [InlineData(7, 5000)]
    public void Rain_CountByParticles(int level, int expected)
    {
        Assert.Equal(expected, RainField.CountFor(level));
    }

    [Fact]
    public void Rain_SameSeed_SameSeeds()
    {
        Assert.Equal(RainField.Seeds(5000), RainField.Seeds(5000));
        Assert.Equal(5000, RainField.Seeds(5000).Length);
        // Las de un nivel más bajo son las primeras de las del más alto
        Assert.Equal(RainField.Seeds(1200), RainField.Seeds(5000)[..1200]);
    }

    [Fact]
    public void Rain_SeedsAreInsideTheBox()
    {
        foreach (Vector3 p in RainField.Seeds(5000))
        {
            Assert.InRange(p.X, -35f, 35f);
            Assert.InRange(p.Z, -35f, 35f);
            Assert.InRange(p.Y, -8f, 34f);
        }
    }

    [Fact]
    public void Rain_Stroke_LeansWithTheShip()
    {
        Assert.Equal(new Vector3(0f, 0.9f, 0f), RainField.Stroke(Vector2.Zero));
        Vector3 s = RainField.Stroke(new Vector2(100f, -50f));
        Assert.Equal(1.2f, s.X, 4);
        Assert.Equal(0.9f, s.Y, 4);
        Assert.Equal(-0.6f, s.Z, 4);
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(0.25f, 0.75f)]
    [InlineData(1f, 0f)]
    [InlineData(-0.5f, 1f)]
    [InlineData(1.5f, 0f)]
    public void Rain_Amount_GoesOffInTheTunnel(float u, float expected)
    {
        Assert.Equal(expected, RainField.Amount(u), 5);
    }

    [Fact]
    public void Rain_Offset_StaysInTheBoxAroundTheCamera()
    {
        var camera = new Vector3(1234.5f, 87f, -2210.25f);
        foreach (Vector3 seed in RainField.Seeds(500))
        {
            for (float t = 0f; t < 30f; t += 3.7f)
            {
                Vector3 o = RainField.Offset(seed, camera, t);
                Assert.InRange(o.X, -35f, 35f);
                Assert.InRange(o.Z, -35f, 35f);
                Assert.InRange(o.Y, -8f, 34f);
            }
        }
    }

    [Fact]
    public void Rain_Offset_FallsAt26AndStaysStillInTheWorld()
    {
        var seed = new Vector3(3f, 20f, -4f);
        Vector3 a = RainField.Offset(seed, Vector3.Zero, 0f);
        Vector3 b = RainField.Offset(seed, Vector3.Zero, 0.5f);
        Assert.Equal(a.Y - 13f, b.Y, 3);

        // La cámara avanza 10 m en x: la gota queda en el mismo sitio del mundo
        Vector3 c = RainField.Offset(seed, new Vector3(10f, 0f, 0f), 0f);
        Assert.Equal(a.X - 10f, c.X, 3);
        Assert.Equal(a.Z, c.Z, 3);

        // Al salir de la caja por detrás, vuelve por delante
        Vector3 d = RainField.Offset(seed, new Vector3(40f, 0f, 0f), 0f);
        Assert.Equal(a.X - 40f + 70f, d.X, 3);
    }
}
