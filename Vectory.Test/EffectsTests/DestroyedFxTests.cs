using System;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Effects;
using Vectory.Ship;
using Vectory.Test.ShipTests;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Efectos de la nave destruida (spec docs/naves-13-destruccion.md, 7)
public class DestroyedFxTests
{
    private const float Barrier = 22f;
    private static readonly DestroyedFxSettings S = DestroyedFxSettings.Default;

    private sealed class Fall
    {
        public DestroyedBody Body = null!;
        public CollisionFx Fx = new(CollisionFxSettings.Default, new Random(1));
        public CrashLights Lights = new(4);
        public DestroyedFx Destroyed = new(S, new Random(2));
        public DestroyedGrooves Grooves = new(4000, new Random(3));
        public TrackFrame Frame = null!;
        public float Time, LastHit = -1f, ShortestWait = 99f;
        public int Hits, ExpectedHitSparks;
        public float ExpectedDrag;

        public void Step(float dt)
        {
            Body.Step(dt);
            for (int i = 0; i < Body.HitCount; i++)
            {
                Hits++;
                ExpectedHitSparks += (int)MathF.Round(60 + 320 * Body.Hit(i).Strength);
            }
            for (int i = 0; i < Body.ContactCount; i++)
                if (Body.Contact(i).Touching)
                    ExpectedDrag += DestroyedFx.DragRate(Body.Contact(i).Velocity.Length(), S) * DestroyedBody.StepTime;
            Destroyed.Step(Body, Barrier, Fx, Lights, 1f);
            Grooves.Step(Body, Time);
            Time += dt;
        }
    }

    private static Fall Start(DestroyedBodyTests.Crash crash, string place = "circuit_01 straight", string? ship = null, float quality = 1f)
    {
        (TrackFrame frame, float distance) = DestroyedBodyTests.Place(place);
        var fall = new Fall { Frame = frame };
        fall.Body = DestroyedBodyTests.Falling(ship ?? ShipDefinitions.All.First().Id, crash, frame, distance);
        fall.Fx.SetQuality(quality);
        return fall;
    }

    [Theory]
    [InlineData(1f, 520, 20)]
    [InlineData(0.5f, 260, 10)]
    [InlineData(0.25f, 130, 5)]
    public void It_breaks_once_with_the_sparks_and_smoke_of_the_spec(float quality, int sparks, int puffs)
    {
        Fall f = Start(DestroyedBodyTests.Crash.Wall, quality: quality);
        f.Destroyed.Step(f.Body, Barrier, f.Fx, f.Lights, 1f);
        Assert.Equal(sparks, f.Destroyed.SparksOut);
        Assert.Equal(sparks, f.Fx.Sparks.Count);
        Assert.Equal(puffs, f.Destroyed.PuffsOut);
        Assert.Single(f.Fx.Flashes.All);
        Assert.True(f.Fx.Flashes.All[0].Ring);
        f.Destroyed.Step(f.Body, Barrier, f.Fx, f.Lights, 1f);
        Assert.Equal(sparks, f.Destroyed.SparksOut);
    }

    [Theory]
    [InlineData(1f / 30f)]
    [InlineData(1f / 60f)]
    [InlineData(1f / 144f)]
    public void Every_hit_and_the_drag_leave_what_the_spec_says_at_any_frame_rate(float dt)
    {
        foreach (DestroyedBodyTests.Crash crash in Enum.GetValues<DestroyedBodyTests.Crash>())
        {
            Fall f = Start(crash);
            for (int i = 0; i < 12f / dt; i++)
                f.Step(dt);
            Assert.True(f.Body.Stopped);
            Assert.InRange(f.Hits, 1, 40);
            Assert.True(f.ExpectedDrag > 10f, $"{crash}: {f.ExpectedDrag}");
            Assert.InRange(f.Destroyed.SparksOut - 520 - f.ExpectedHitSparks - f.ExpectedDrag, -2f, 2f);
            Assert.InRange(f.Destroyed.PuffsOut, 20 + 5 * f.Hits, 20 + 14 * f.Hits);
        }
    }

    [Fact]
    public void The_fall_leaves_the_same_at_30_60_and_144_fps()
    {
        (int, int, int) Run(float dt)
        {
            Fall f = Start(DestroyedBodyTests.Crash.Wreck);
            while (!f.Body.Stopped)
                f.Step(dt);
            return (f.Hits, f.Destroyed.SparksOut, f.Grooves.Added);
        }
        (int, int, int) at60 = Run(1f / 60f);
        Assert.Equal(at60, Run(1f / 30f));
        Assert.Equal(at60, Run(1f / 144f));
    }

    [Fact]
    public void Two_hits_are_never_closer_than_013_s_and_strength_is_0_to_1()
    {
        foreach (DestroyedBodyTests.Crash crash in Enum.GetValues<DestroyedBodyTests.Crash>())
        {
            Fall f = Start(crash);
            float last = -1f;
            for (int i = 0; i < 2400; i++)
            {
                f.Step(DestroyedBody.StepTime);
                Assert.InRange(f.Body.HitCount, 0, 1);
                if (f.Body.HitCount == 0)
                    continue;
                DestroyedHit hit = f.Body.Hit(0);
                Assert.InRange(hit.Strength, 2.6f / 9f, 1f);
                Assert.Equal(1f, hit.Normal.Length(), 3);
                Assert.True(last < 0f || f.Body.Time - last > 0.128f);
                last = f.Body.Time;
            }
        }
    }

    [Fact]
    public void Drag_sparks_go_from_60_to_1100_per_second()
    {
        Assert.Equal(0, DestroyedFx.DragRate(1f, S));
        Assert.Equal(94, DestroyedFx.DragRate(2f, S));
        Assert.Equal(1100, DestroyedFx.DragRate(90f, S));
    }

    [Fact]
    public void Paused_nothing_comes_out()
    {
        Fall f = Start(DestroyedBodyTests.Crash.Wall);
        for (int i = 0; i < 60; i++)
            f.Step(1f / 60f);
        int sparks = f.Destroyed.SparksOut, puffs = f.Destroyed.PuffsOut, grooves = f.Grooves.Added;
        for (int i = 0; i < 60; i++)
            f.Step(0f);
        Assert.Equal((sparks, puffs, grooves), (f.Destroyed.SparksOut, f.Destroyed.PuffsOut, f.Grooves.Added));
    }

    [Theory]
    [InlineData("circuit_01 straight")]
    [InlineData("banked curve")]
    [InlineData("crest")]
    public void Grooves_lie_on_the_track_and_never_join_far_points(string place)
    {
        Fall f = Start(DestroyedBodyTests.Crash.Wall, place);
        while (!f.Body.Stopped)
            f.Step(1f / 60f);
        Assert.InRange(f.Grooves.Added, 20, 2000);
        for (int i = 0; i < f.Grooves.Added; i++)
        {
            Groove g = f.Grooves[i];
            Assert.InRange(Vector3.Distance(g.From, g.To), 0.2f, 1.3f);
            Assert.InRange(g.HalfWidth, 0.02f, 0.05f);
            SurfacePoint s = f.Frame.SurfaceUnder(g.To.X, g.To.Z, g.To.Y);
            Assert.InRange(s.Height, 0.02f, 0.08f);
        }
    }

    [Fact]
    public void Scars_last_90_seconds_and_the_scorch_takes_2()
    {
        Assert.Equal(0.8f, DestroyedGrooves.ScarAt(0f));
        Assert.Equal(0.4f, DestroyedGrooves.ScarAt(45f), 3);
        Assert.Equal(0f, DestroyedGrooves.ScarAt(90f));
        Assert.Equal(0f, DestroyedScorch.Shown(0f));
        Assert.Equal(1f, DestroyedScorch.Shown(2f));
    }

    [Fact]
    public void Next_to_the_wall_the_light_is_low()
    {
        Fall wall = Start(DestroyedBodyTests.Crash.Wall), open = Start(DestroyedBodyTests.Crash.Rear);
        wall.Destroyed.Step(wall.Body, Barrier, wall.Fx, wall.Lights, 1f);
        open.Destroyed.Step(open.Body, Barrier, open.Fx, open.Lights, 1f);
        float Most(CrashLights l) => Enumerable.Range(0, l.Count).Max(l.StrengthOf);
        Assert.InRange(Most(wall.Lights), 0.1f, 1.62f);   // la del siniestro contra el muro
        Assert.Equal(3.2f, Most(open.Lights), 3);
    }

    [Fact]
    public void The_fall_effects_do_not_allocate()
    {
        long Run()
        {
            Fall f = Start(DestroyedBodyTests.Crash.Wreck);
            var ground = new TrackCrashGround(f.Frame, Barrier);
            f.Destroyed.Step(f.Body, Barrier, f.Fx, f.Lights, 1f);   // el destello sí crea el suyo, como el de cualquier golpe
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++)
            {
                f.Step(1f / 60f);
                f.Fx.Update(1f / 60f, ground);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Run();
        Assert.Equal(0, Run());
    }

    // ---------------------------------------------------------------
    // Fuego de la chatarra
    // ---------------------------------------------------------------

    private static readonly Vector3[] Foci = { new(1f, 0.6f, 2f), new(0f, 0.4f, 0.3f), new(-0.4f, 0.1f, 2.5f), new(0.2f, 0.2f, -2f) };

    private static SevereShip Scrap(float speed, float age) => new(0, true, true, ShipPose.Flat(Vector3.Zero), default, new Vector3(0f, 0f, -speed),
        Vector3.UnitY, 0f, 0f, Foci, age);

    [Theory]
    [InlineData(1f / 30f)]
    [InlineData(1f / 144f)]
    public void Full_grown_it_smokes_30_or_44_per_second_with_18_embers(float dt)
    {
        (int, int) Run(float speed)
        {
            var fx = new SevereDamageFx(SevereDamageSettings.Default, 1500, new Random(1));
            for (int i = 0; i < MathF.Round(1f / dt); i++)
                fx.Step(Scrap(speed, 5f), 1f, 0, null, dt);
            return (fx.PuffCount, fx.EmberCount);
        }
        Assert.InRange(Run(40f).Item1, 29, 30);
        Assert.InRange(Run(0f).Item1, 43, 44);
        Assert.InRange(Run(0f).Item2, 17, 18);
    }

    [Fact]
    public void The_fire_has_7_short_sheets_and_grows_from_half()
    {
        var fx = new SevereDamageFx(SevereDamageSettings.Default, 1500, new Random(1));
        Assert.Equal(0.5f, fx.GrowOf(Scrap(0f, 0f)));
        Assert.Equal(1f, fx.GrowOf(Scrap(0f, 2f)));
        var sheets = new SevereFlame[fx.MostSheets];
        fx.Step(Scrap(0f, 0f), 1f, 0, null, 1f / 60f);
        Assert.Equal(7, fx.Flames(0, sheets));
        float young = sheets[0].Width, light = fx.LightStrength(0);
        fx.Step(Scrap(0f, 5f), 1f, 0, null, 1f / 60f);
        fx.Flames(0, sheets);
        Assert.True(young < 0.8f * sheets[0].Width);
        Assert.Equal(0.5f, light / fx.LightStrength(0), 3);
        Assert.All(sheets, s => Assert.InRange(s.Height, 0.2f, 0.9f));
    }

    // 17.5: un rival suelta la mitad desde 80 m, solo humo desde 200 m, y deja sitio a tu nave
    [Theory]
    [InlineData(50f, 520, 20)]
    [InlineData(120f, 260, 10)]
    [InlineData(300f, 0, 10)]
    public void A_rival_gives_less_from_afar(float distance, int sparks, int puffs)
    {
        Fall f = Start(DestroyedBodyTests.Crash.Wall);
        f.Destroyed.Step(f.Body, Barrier, f.Fx, f.Lights, 1f, false, distance);
        Assert.Equal(sparks, f.Destroyed.SparksOut);
        Assert.Equal(puffs, f.Destroyed.PuffsOut);
        Assert.Equal(distance > 200f, f.Lights.StrengthOf(0) == 0f && f.Lights.StrengthOf(1) == 0f);
    }

    [Fact]
    public void Rivals_falling_never_take_the_room_of_your_ship()
    {
        Fall f = Start(DestroyedBodyTests.Crash.Wall);
        for (int i = 0; i < 10; i++)
            new DestroyedFx(S, new Random(i)).Step(f.Body, Barrier, f.Fx, f.Lights, 1f, false, 10f);
        Assert.Equal(2100, f.Fx.Sparks.Count);
        int puffs = f.Fx.Smoke.Count;
        f.Destroyed.Step(f.Body, Barrier, f.Fx, f.Lights, 1f);
        Assert.Equal(2620, f.Fx.Sparks.Count);
        Assert.Equal(puffs + 20, f.Fx.Smoke.Count);
    }

    private static SevereShip Rest(int id, bool own, float eye) => new(id, own, true, ShipPose.Flat(Vector3.Zero), default, Vector3.Zero,
        Vector3.UnitY, eye, 0f, new[] { Vector3.Zero, Vector3.UnitX }, 5f);

    // 17.5: sin sitio, el humo de tu chatarra quita el del rival más lejano, y el de los rivales nunca el tuyo ni el de uno más cerca
    [Fact]
    public void With_no_room_the_smoke_goes_to_your_ship_and_then_to_the_nearest()
    {
        var fx = new SevereDamageFx(SevereDamageSettings.Default, 200, new Random(1));
        int Of(int id)
        {
            int count = 0;
            for (int i = 0; i < fx.PuffCount; i++)
                if (fx.Puff(i).Slot == fx.SlotOf(id))
                    count++;
            return count;
        }
        for (int i = 0; i < 600; i++)
        {
            fx.Step(Rest(2, false, 60f), 1f, 0, null, 1f / 60f);
            fx.Step(Rest(1, false, 30f), 1f, 0, null, 1f / 60f);
        }
        Assert.Equal(200, fx.PuffCount);
        Assert.Equal(0, Of(2));
        for (int i = 0; i < 120; i++)
        {
            fx.Step(Rest(1, false, 30f), 1f, 0, null, 1f / 60f);
            fx.Step(Rest(0, true, 90f), 1f, 0, null, 1f / 60f);
        }
        Assert.Equal(200, fx.PuffCount);
        Assert.InRange(Of(0), 40, 90);
    }

    [Fact]
    public void Remains_out_of_sight_cost_nothing()
    {
        var fx = new SevereDamageFx(SevereDamageSettings.Default, 1500, new Random(1));
        var sheets = new SevereFlame[fx.MostSheets];
        for (int i = 0; i < 60; i++)
            fx.Step(Rest(1, false, 700f), 1f, 0, null, 1f / 60f);
        Assert.Equal(0, fx.PuffCount + fx.EmberCount + fx.Flames(0, sheets));
        Assert.Equal(0f, fx.LightStrength(0));
        fx.Step(Rest(1, false, 300f), 1f, 0, null, 1f / 60f);
        Assert.True(fx.Flames(0, sheets) > 0);
        Assert.True(fx.LightStrength(0) > 0f);
    }
}
