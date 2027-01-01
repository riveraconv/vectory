using System;
using System.Numerics;
using Vectory.Effects;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Efectos del aterrizaje: chispas desde la panza (spec docs/efectos-3-aterrizaje.md). El agua y el polvo, en BurstTests
public class LandingFxTests
{
    private static readonly LandingSettings Thresholds = new() { MediumSpeed = 3f, StrongSpeed = 8f };

    // VECTOR a 2 m de una pista plana, sin inclinar, a 270 km/h hacia −Z
    private const float HalfWidth = 2.63f, Back = 3.31f, Belly = -0.31f, Hover = 2f;
    private static readonly ShipPose Pose = ShipPose.Flat(new Vector3(0f, Hover, 0f));
    private static readonly Vector2 Velocity = new(0f, -75f);

    private static CollisionFx Fx(int seed = 1, float quality = 1f)
    {
        var fx = new CollisionFx(CollisionFxSettings.Default, new Random(seed));
        fx.SetQuality(quality);
        return fx;
    }

    private static LandingBurst Land(CollisionFx fx, LandingLevel level) =>
        fx.Land(level, null, Pose, Velocity, HalfWidth, Back, Belly);

    [Fact]
    public void Level_follows_the_pista3d_thresholds()
    {
        Assert.Equal(LandingLevel.None, LandingImpact.Level(2.9f, Thresholds));
        Assert.Equal(LandingLevel.Medium, LandingImpact.Level(3f, Thresholds));
        Assert.Equal(LandingLevel.Medium, LandingImpact.Level(7.9f, Thresholds));
        Assert.Equal(LandingLevel.Strong, LandingImpact.Level(8f, Thresholds));
        Assert.Equal(default, Land(Fx(), LandingLevel.None));
    }

    [Fact]
    public void High_counts_by_level()
    {
        Assert.Equal(new LandingBurst(20, 0), Land(Fx(), LandingLevel.Medium));
        Assert.Equal(new LandingBurst(70, 12), Land(Fx(), LandingLevel.Strong));
    }

    [Fact]
    public void Low_counts_with_their_minimums()
    {
        var emitter = new LandingEmitter(LandingFxSettings.Default, new Random(1));
        Assert.Equal(new LandingBurst(5, 0), emitter.CountFor(LandingLevel.Medium, 0.25f));
        Assert.Equal(new LandingBurst(18, 3), emitter.CountFor(LandingLevel.Strong, 0.25f));
        Assert.Equal(new LandingBurst(18, 3), Land(Fx(quality: 0.25f), LandingLevel.Strong));

        var few = LandingFxSettings.Default;
        few.Medium.Sparks = 1;
        var low = new LandingEmitter(few, new Random(1));
        Assert.Equal(1, low.CountFor(LandingLevel.Medium, 0.25f).Sparks);
    }

    [Fact]
    public void Sparks_start_under_the_belly_and_go_out_by_their_side()
    {
        var fx = Fx();
        Land(fx, LandingLevel.Strong);
        LandingFxSettings s = LandingFxSettings.Default;
        Assert.Equal(82, fx.Sparks.Count);
        Assert.Equal(0, fx.Smoke.Count);   // el polvo ya no es humo de los choques
        for (int i = 0; i < fx.Sparks.Count; i++)
        {
            Spark p = fx.Sparks[i];
            Assert.InRange(p.Position.X, -s.SparkWidthFraction * HalfWidth, s.SparkWidthFraction * HalfWidth);
            Assert.InRange(p.Position.Z, -s.SparkAhead, Back);
            Assert.Equal(Hover + Belly - s.SparkBellyDrop, p.Position.Y, 4);
            Assert.True(p.Velocity.Y > 0f);
            if (!p.Ember)
            {
                Assert.True(MathF.Sign(p.Position.X) * p.Velocity.X > 0f);
                Assert.InRange(p.Life, s.SparkLifeMin, s.SparkLifeMax);
            }
            else
                Assert.InRange(p.Life, s.EmberLifeMin, s.EmberLifeMax);
            // A lo largo, el 70 % de la nave (−52,5 m/s) de 4 menos a 2 más
            Assert.InRange(p.Velocity.Z, -52.5f - 2f, -52.5f + 4f);
        }
    }

    [Fact]
    public void Sparks_follow_the_ship_bank()
    {
        // Inclinada 20° a la derecha: la panza de la izquierda queda más alta que la de la derecha
        float a = 20f * MathF.PI / 180f;
        var pose = new ShipPose(new Vector3(0f, Hover, 0f), new Vector3(MathF.Cos(a), -MathF.Sin(a), 0f),
            new Vector3(MathF.Sin(a), MathF.Cos(a), 0f), Vector3.UnitZ);
        var fx = Fx();
        fx.Land(LandingLevel.Strong, null, pose, Velocity, HalfWidth, Back, Belly);
        for (int i = 0; i < fx.Sparks.Count; i++)
        {
            Spark p = fx.Sparks[i];
            float lateral = Vector3.Dot(p.Position - pose.Origin, pose.Right);
            Assert.Equal(Belly - LandingFxSettings.Default.SparkBellyDrop, Vector3.Dot(p.Position - pose.Origin, pose.Up), 3);
            if (lateral < -0.5f)
                Assert.True(p.Position.Y > Hover + Belly - 0.06f);
        }
    }

    [Fact]
    public void Same_seed_same_effects()
    {
        var a = Fx(7);
        var b = Fx(7);
        Land(a, LandingLevel.Strong);
        Land(b, LandingLevel.Strong);
        Assert.Equal(a.Sparks.Count, b.Sparks.Count);
        for (int i = 0; i < a.Sparks.Count; i++)
        {
            Assert.Equal(a.Sparks[i].Position, b.Sparks[i].Position);
            Assert.Equal(a.Sparks[i].Velocity, b.Sparks[i].Velocity);
        }
    }

    [Fact]
    public void Nothing_changes_with_zero_delta()
    {
        var fx = Fx();
        Land(fx, LandingLevel.Strong);
        var ground = new FlatCrashGround(11.5f);
        Spark spark = fx.Sparks[0];
        fx.Update(0f, ground);
        Assert.Equal(spark.Position, fx.Sparks[0].Position);
        Assert.Equal(spark.Age, fx.Sparks[0].Age);
    }

    [Fact]
    public void Belly_heights_match_the_hull_manifests()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        foreach ((string id, string hull) in new[] { (ShipCatalog.Ship01, "hull_vector"), (ShipCatalog.Ship02, "hull_blade"), (ShipCatalog.Ship03, "hull_hammer") })
        {
            string path = System.IO.Path.Combine(dir!.FullName, "assets", "ships", hull + ".manifest.json");
            HullManifest manifest = HullManifest.Parse(System.IO.File.ReadAllText(path))!;
            Assert.Equal(manifest.Bounds.Min[1], ShipDefinitions.Find(id).Visual.BellyY, 2);
        }
    }
}
