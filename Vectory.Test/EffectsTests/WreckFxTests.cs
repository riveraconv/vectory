using System;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Effects;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Efectos del siniestro (spec docs/naves-12-choques.md, 10.1)
public class WreckFxTests
{
    private const float Barrier = 500f;
    private static readonly TrackFrame Flat = new(Enumerable.Range(0, 800).Select(i => new Vector3(0f, 0f, -5f * i))
        .Concat(Enumerable.Range(0, 800).Select(i => new Vector3(1000f, 0f, -4000f + 5f * i))).ToArray());
    private static readonly CrashImpulse Hit = new(new Vector2(2f, -3f), new Vector2(-50f, 0f), 69f, ImpactLevel.Strong, 0f);

    private static CrashEvent Event(CrashKind kind, ImpactLevel level, bool wreck) =>
        new(kind, level, GrazeKind.None, true, 1, new Vector3(0f, 0.75f, 0f), -Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(0f, 0f, -60f), 0f, Wreck: wreck);

    private static CollisionFx Create(float quality = 1f)
    {
        var fx = new CollisionFx(CollisionFxSettings.Default, new Random(1));
        fx.SetQuality(quality);
        return fx;
    }

    private static (ShipPhysics Physics, Vector3 Position) Ship()
    {
        var physics = new ShipPhysics();
        physics.SetTrack(Flat, Barrier);
        Vector3 position = Flat.At(1500f).PointAt(0f, 0f) + Vector3.UnitY * ShipPhysicsSettings.Default.Vertical.Hover;
        physics.Place(position, 0f, 70f, ShipPhysicsSettings.Default.Boost);
        return (physics, position);
    }

    private static void Move(ShipPhysics physics, ref Vector3 position, float dt) => physics.Move(ref position, default, false, true,
        VectorShip.Definition.Technical, 2.6f, ShipPhysicsSettings.Default, dt, VectorShip.Definition.Visual.CollisionShape);

    // Al golpear: 420 chispas de hasta 20 m/s y 22 bocanadas, contra el muro y entre naves, al 25, 50 y 100 %
    [Theory]
    [InlineData(1f)]
    [InlineData(0.5f)]
    [InlineData(0.25f)]
    public void The_hit_throws_more_of_everything(float quality)
    {
        foreach (CrashKind kind in new[] { CrashKind.Barrier, CrashKind.Ships })
        {
            CollisionFx fx = Create(quality);
            fx.Crash(Event(kind, ImpactLevel.Strong, true), 1f / 60f);
            Assert.InRange(fx.Sparks.Count, 420f * quality - 2f, 420f * quality + 2f);
            Assert.InRange(fx.Smoke.Count, 22f * quality - 1f, 22f * quality + 1f);
            CollisionFx strong = Create(quality);
            strong.Crash(Event(kind, ImpactLevel.Strong, false), 1f / 60f);
            Assert.True(strong.Sparks.Count < fx.Sparks.Count && strong.Smoke.Count < fx.Smoke.Count);
        }
    }

    [Fact]
    public void The_light_is_3_6()
    {
        var lights = new CrashLights(4);
        lights.Hit(Event(CrashKind.Ships, ImpactLevel.Strong, true), 1f);
        Assert.Equal(3.6f, lights.StrengthOf(0), 4);
        lights = new CrashLights(4);
        lights.Hit(Event(CrashKind.Barrier, ImpactLevel.Strong, true), 1f);
        Assert.Equal(3.6f * 0.45f, lights.StrengthOf(0), 4);
    }

    // En el aire, 45 bocanadas por segundo; en cada caída, 202 chispas en 0,45 s. Lo mismo a cualquier fps
    [Theory]
    [InlineData(60, 1f)]
    [InlineData(144, 1f)]
    [InlineData(240, 1f)]
    [InlineData(60, 0.5f)]
    [InlineData(60, 0.25f)]
    public void It_leaves_smoke_in_the_air_and_sparks_when_it_falls(int fps, float quality)
    {
        var settings = CollisionFxSettings.Default;
        var wrecks = new WreckFx(settings.WreckFx, new Random(1));
        var sparks = new SparkField(settings);
        var smoke = new CrashSmoke(settings, new Random(3));
        (ShipPhysics physics, Vector3 position) = Ship();
        Move(physics, ref position, 1f / fps);
        wrecks.Step(0, physics, position, 2.6f, quality, 1f / fps, sparks, smoke);
        Assert.Equal((0, 0), (sparks.Count, smoke.Count));
        physics.Hit(Hit);
        float air = 0f;
        for (int i = 0; i < 4 * fps; i++)
        {
            Move(physics, ref position, 1f / fps);
            air += physics.Vertical.Airborne ? 1f / fps : 0f;
            wrecks.Step(0, physics, position, 2.6f, quality, 1f / fps, sparks, smoke);
            wrecks.Step(0, physics, position, 2.6f, quality, 0f, sparks, smoke);   // en pausa, nada
        }
        Assert.False(physics.Spin.Wreck.Active);
        Assert.InRange(smoke.Count, 45f * air * quality - 2f, 45f * air * quality + 2f);
        Assert.InRange(sparks.Count, 2f * 202.5f * quality - 3f, 2f * 202.5f * quality + 3f);
        for (int i = 0; i < sparks.Count; i++)
            Assert.InRange(sparks[i].Position.Y, 0f, 0.1f);
    }

    // Dos naves a la vez, con otros golpes por medio: cabe todo y no se reserva nada en marcha
    [Fact]
    public void Two_wrecks_at_once_fit()
    {
        (int Sparks, int Puffs, long Bytes) Play()
        {
            CollisionFx fx = Create();
            (ShipPhysics a, Vector3 pa) = Ship();
            (ShipPhysics b, Vector3 pb) = Ship();
            Move(a, ref pa, 1f / 60f);
            Move(b, ref pb, 1f / 60f);
            a.Hit(Hit);
            b.Hit(Hit);
            fx.Crash(Event(CrashKind.Ships, ImpactLevel.Strong, true), 1f / 60f);
            fx.Crash(Event(CrashKind.Ships, ImpactLevel.Strong, true), 1f / 60f);
            int sparks = 0, puffs = 0;
            long before = 0;
            for (int i = 0; i < 240; i++)
            {
                if (i == 1)
                    before = GC.GetAllocatedBytesForCurrentThread();
                Move(a, ref pa, 1f / 60f);
                Move(b, ref pb, 1f / 60f);
                fx.Wreck(0, a, pa, 2.6f, 1f / 60f);
                fx.Wreck(1, b, pb, 2.6f, 1f / 60f);
                fx.Sparks.Update(1f / 60f, null);
                fx.Smoke.Update(1f / 60f);
                sparks = Math.Max(sparks, fx.Sparks.Count);
                puffs = Math.Max(puffs, fx.Smoke.Count);
            }
            return (sparks, puffs, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Play();
        (int sparks, int puffs, long bytes) = Play();
        Assert.InRange(sparks, 840, CollisionFxSettings.Default.MaxSparks - 1000);
        Assert.InRange(puffs, 100, CollisionFxSettings.Default.MaxPuffs - 60);
        // Lo que reserve el compilador en una pasada suelta no cuenta: lo del juego saldría en todas
        for (int i = 0; i < 5 && bytes > 0; i++)
            bytes = Play().Bytes;
        Assert.Equal(0, bytes);
    }
}
