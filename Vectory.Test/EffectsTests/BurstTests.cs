using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Effects;
using Vectory.Ship;
using Xunit;
using Xunit.Abstractions;

namespace Vectory.Test.EffectsTests;

// Explosiones de la pista (spec docs/naves-10-rastro.md, 4 y 11)
public class BurstTests
{
    private const float Dt = 1f / 60f;
    private const float Barrier = 20.35f;
    private const float Half = 3.7f;
    private static readonly WakeSurface Rain = new(1f), Dry = new(0f);

    private readonly ITestOutputHelper _output;

    public BurstTests(ITestOutputHelper output) => _output = output;

    private static TrackFrame Oval(float radius = 160f)
    {
        var points = new List<Vector3>();
        const float straight = 400f;
        for (float z = 0f; z < straight; z += 4f) points.Add(new(radius, 0f, -z));
        for (float a = 0f; a < MathF.PI; a += 4f / radius) points.Add(new(radius * MathF.Cos(a), 0f, -straight - radius * MathF.Sin(a)));
        for (float z = straight; z > 0f; z -= 4f) points.Add(new(-radius, 0f, -z));
        for (float a = MathF.PI; a < 2f * MathF.PI; a += 4f / radius) points.Add(new(radius * MathF.Cos(a), 0f, -radius * MathF.Sin(a)));
        return new TrackFrame(points);
    }

    private static BurstZones Zones(float lap, BurstSettings? s = null, int seed = 3, params float[] crests) =>
        new(lap, seed, crests, s ?? BurstSettings.Default);

    private sealed class Rig
    {
        public readonly TrackFrame Frame;
        public readonly WakeEmitter Wake;
        public readonly BurstEmitter Bursts;
        public readonly SparkField Sparks = new(new CollisionFxSettings());
        public readonly BurstTouch?[] Touches;

        public Rig(WakeSurface surface, BurstSettings? s = null, int ships = 1, TrackFrame? frame = null, float wakeAmount = 0f, int seed = 11)
        {
            Frame = frame ?? Oval();
            // Sin rastro, para contar solo lo de las explosiones
            Wake = new(ships, 5, surface, Frame, TrackVisualSurface.Empty, Barrier, new WakeSettings { Amount = wakeAmount, MarkOpacity = wakeAmount });
            Bursts = new(Wake, Zones(Frame.LapLength, s), ships, seed, s ?? BurstSettings.Default);
            Touches = new BurstTouch?[ships];
        }

        public WakeShip Ship(float s, float lateral, float kmh, int rank = 0, float altitude = 0f, bool cockpit = false)
        {
            FramePoint f = Frame.At(s);
            var forward = Vector2.Normalize(new Vector2(f.PlanTangent.X, f.PlanTangent.Z));
            return new WakeShip
            {
                Frame = f, Lateral = lateral, Forward = forward, Velocity = forward * kmh / 3.6f, HalfWidth = Half, Amount = 1f, BurstAmount = 1f,
                Rank = rank, Altitude = altitude, Cockpit = cockpit
            };
        }

        public void Step(int index, in WakeShip ship, float dt)
        {
            Wake.Step(index, ship, dt);
            Touches[index] = Bursts.Step(index, ship, dt, Sparks, out BurstTouch t) ? t : null;
        }

        public void Drive(float kmh, float seconds, float from, float lateral = 0f, float dt = Dt, bool cockpit = false)
        {
            int steps = (int)MathF.Round(seconds / dt);
            for (int i = 0; i < steps; i++)
            {
                Wake.Begin(dt);
                Bursts.Begin(dt);
                Step(0, Ship(from + kmh / 3.6f * dt * i, lateral, kmh, cockpit: cockpit), dt);
            }
        }
    }

    private static readonly BurstSettings None = new() { ZonesPerKm = 0f };

    // --- Zonas ---

    [Fact]
    public void Five_zones_per_km_outside_the_forbidden_stretches_and_the_seed_decides()
    {
        const float lap = 4860f, crest = 2760f;
        for (int seed = 0; seed < 50; seed++)
        {
            BurstZones a = Zones(lap, null, seed, crest), b = Zones(lap, null, seed, crest);
            Assert.InRange(a.Count, 23, 25);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.Equal(a[i], b[i]);
                Assert.True(a[i].Distance >= 150f);
                Assert.False(a[i].Distance > crest - 60f && a[i].Distance < crest + 200f);
                Assert.InRange(a[i].Lateral, -16f, 16f);
                Assert.InRange(a[i].Radius, 2.4f, 3.8f);
            }
        }
        Assert.NotEqual(Zones(lap, null, 1)[0], Zones(lap, null, 2)[0]);
    }

    // Un labio justo antes de la meta: sus 200 m siguen en la vuelta siguiente
    [Fact]
    public void The_crest_margin_wraps_around_the_lap()
    {
        for (int seed = 0; seed < 100; seed++)
        {
            BurstZones z = Zones(3000f, null, seed, 2990f);
            for (int i = 0; i < z.Count; i++)
                Assert.InRange(z[i].Distance, 190f, 2930f);
        }
    }

    [Fact]
    public void No_zone_is_skipped_at_594_kmh()
    {
        BurstZones zones = Zones(4860f);
        const float step = 594f / 3.6f * Dt;
        for (int i = 0; i < zones.Count; i++)
        {
            int hits = 0;
            for (float s = 0.37f; s < 4860f + 0.37f; s += step)
                if (zones.Crosses(i, s % 4860f, step, zones[i].Lateral, zones[i].Lateral, 0f))
                    hits++;
            Assert.InRange(hits, 1, 2);   // la última zancada puede repetir la primera
            Assert.False(zones.Crosses(i, zones[i].Distance - 1f, step, zones[i].Lateral + 6f, zones[i].Lateral + 6f, 1f));
        }
    }

    [Theory]
    [InlineData(150f, 0f, true)]
    [InlineData(149f, 0f, false)]
    [InlineData(300f, 0.4f, false)]
    public void It_needs_150_kmh_and_the_ground(float kmh, float altitude, bool expected)
    {
        var rig = new Rig(Rain, new BurstSettings { Chance = 1f });
        BurstZone zone = rig.Bursts.Zones[0];
        for (int i = -20; i < 40; i++)
        {
            rig.Wake.Begin(Dt);
            rig.Step(0, rig.Ship(zone.Distance + kmh / 3.6f * Dt * (i + 0.5f), zone.Lateral, kmh, altitude: altitude), Dt);
        }
        Assert.Equal(expected, rig.Bursts.CountOf(0) > 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Six_of_ten_crossings_burst_and_the_dry_ones_are_shared(bool water)
    {
        BurstSettings s = BurstSettings.Default;
        var random = new Random(4);
        var kinds = new int[4];
        int bursts = 0;
        for (int i = 0; i < 10000; i++)
            kinds[(int)s.Kind(water ? Rain : Dry, random.NextSingle())]++;
        // La probabilidad, por el camino entero: una nave que cruza la misma zona una y otra vez
        var rig = new Rig(water ? Rain : Dry);
        BurstZone zone = rig.Bursts.Zones[0];
        const int crossings = 10000;
        for (int i = 0; i < crossings; i++)
        {
            rig.Wake.Forget(0);
            rig.Bursts.Forget(0);
            int before = rig.Bursts.CountOf(0);
            rig.Step(0, rig.Ship(zone.Distance - 1f, zone.Lateral, 200f), Dt);
            rig.Step(0, rig.Ship(zone.Distance + 1f, zone.Lateral, 200f), Dt);
            bursts += rig.Bursts.CountOf(0) - before;
        }
        Assert.InRange(bursts / (float)crossings, 0.58f, 0.62f);
        if (water)
        {
            Assert.Equal(10000, kinds[(int)BurstKind.Water]);
            return;
        }
        Assert.InRange(kinds[(int)BurstKind.Dust], 4300, 4700);
        Assert.InRange(kinds[(int)BurstKind.Sparks], 2800, 3200);
        Assert.InRange(kinds[(int)BurstKind.DustAndSparks], 2300, 2700);
    }

    [Fact]
    public void Two_zones_in_less_than_the_wait_give_one_burst()
    {
        // 200 zonas por km: siempre hay otra a menos de 0,7 s
        var rig = new Rig(Dry, new BurstSettings { Chance = 1f, ZonesPerKm = 200f });
        float last = -10f;
        int count = 0;
        for (int i = 0; i < 600; i++)
        {
            rig.Wake.Begin(Dt);
            rig.Step(0, rig.Ship(160f + 300f / 3.6f * Dt * i, 0f, 300f), Dt);
            if (rig.Bursts.CountOf(0) == count)
                continue;
            Assert.Equal(count + 1, rig.Bursts.CountOf(0));
            count++;
            Assert.True(rig.Wake.Now - last > 0.68f);
            last = rig.Wake.Now;
        }
        Assert.InRange(count, 9, 15);
    }

    [Theory]
    [InlineData(150f, 0.45f)]
    [InlineData(396f, 1f)]
    [InlineData(490f, 1.165f)]
    public void The_strength_follows_the_speed(float kmh, float k) => Assert.Equal(k, BurstSettings.Default.Strength(kmh), 0.01f);

    // --- Lo que sale ---

    [Theory]
    [InlineData(BurstKind.Water, 396f, 420, 144)]
    [InlineData(BurstKind.Dust, 396f, 210, 104)]
    [InlineData(BurstKind.DustAndSparks, 396f, 126, 62)]
    public void The_amount_is_the_one_of_the_tables_at_any_step(BurstKind kind, float kmh, int drops, int clouds)
    {
        foreach (float fps in new[] { 60f, 144f, 240f })
        {
            var rig = new Rig(kind == BurstKind.Water ? Rain : Dry, None);
            rig.Drive(kmh, 0.1f, 20f, dt: 1f / fps);
            rig.Bursts.Burst(0, rig.Ship(31f, 0f, kmh), kind, out _);
            int allDrops = 0, allClouds = 0;
            var seen = new HashSet<(float, float)>();
            for (int i = 0; i < fps * 0.25f; i++)
            {
                rig.Wake.Begin(1f / fps);
                rig.Step(0, rig.Ship(31f + kmh / 3.6f / fps * (i + 1), 0f, kmh), 1f / fps);
                foreach (WakePool pool in new[] { rig.Wake.Drops, rig.Wake.Clouds })
                    for (int o = 0; o < pool.Buffer.Length; o += WakePool.Stride)
                        if (pool.Buffer[o + 13] > 0f && seen.Add((pool.Buffer[o + 16], pool.Buffer[o + 17])))
                            if (pool == rig.Wake.Drops) allDrops++; else allClouds++;
            }
            _output.WriteLine($"{kind} {fps}: {allDrops} drops, {allClouds} clouds");
            Assert.InRange(allDrops, drops - 2, drops + 2);
            Assert.InRange(allClouds, clouds - 2, clouds + 2);
        }
    }

    [Theory]
    [InlineData(BurstKind.Water, 1f)]
    [InlineData(BurstKind.Water, -1f)]
    [InlineData(BurstKind.Water, 0f)]
    [InlineData(BurstKind.Dust, 1f)]
    [InlineData(BurstKind.Dust, -1f)]
    public void Nothing_crosses_the_barrier(BurstKind kind, float side)
    {
        float worst = 0f, longest = 0f;
        int shown = 0;
        var rig = new Rig(kind == BurstKind.Water ? Rain : Dry, None);
        for (float from = 0f; from < rig.Frame.LapLength; from += 45f)
        {
            rig.Wake.Clear();
            rig.Bursts.Forget(0);
            float lateral = side * (Barrier - Half);
            rig.Drive(396f, 0.05f, from, lateral);
            rig.Bursts.Burst(0, rig.Ship(from + 5.5f, lateral, 396f), kind, out _);
            rig.Drive(396f, 0.2f, from + 5.5f, lateral);
            foreach (WakePool pool in new[] { rig.Wake.Drops, rig.Wake.Clouds })
                for (int o = 0; o < pool.Buffer.Length; o += WakePool.Stride)
                {
                    float[] b = pool.Buffer;
                    float life = b[o + 13], drag = b[o + 6];
                    if (life <= 0f)
                        continue;
                    shown++;
                    for (int i = 0; i <= 8; i++)
                    {
                        float travel = (1f - MathF.Exp(-drag * life * i / 8f)) / drag;
                        Vector3 at = new Vector3(b[o + 3], b[o + 7], b[o + 11]) + new Vector3(b[o], b[o + 4], b[o + 8]) * travel;
                        Assert.True(float.IsFinite(at.X + at.Y + at.Z));
                        worst = MathF.Max(worst, MathF.Abs(rig.Frame.Closest(at).Lateral));
                        longest = MathF.Max(longest, (new Vector3(b[o], b[o + 4], b[o + 8]) * travel).Length());
                    }
                }
        }
        _output.WriteLine($"lateral {worst:0.00} of {Barrier}, up to {longest:0} m, {shown} shown");
        Assert.True(worst < Barrier, $"{worst}");
        Assert.True(shown > 0);
    }

    [Fact]
    public void From_the_cockpit_it_starts_7_m_ahead()
    {
        float Mean(bool cockpit)
        {
            var rig = new Rig(Rain, None);
            rig.Drive(300f, 0.05f, 20f, cockpit: cockpit);
            rig.Bursts.Burst(0, rig.Ship(24f, 0f, 300f), BurstKind.Water, out _);
            rig.Drive(300f, 0.2f, 24f, cockpit: cockpit);
            float sum = 0f;
            int n = 0;
            for (int o = 0; o < rig.Wake.Clouds.Buffer.Length; o += WakePool.Stride)
                if (rig.Wake.Clouds.Buffer[o + 13] > 0f)
                {
                    sum += rig.Wake.Clouds.Buffer[o + 11];
                    n++;
                }
            return sum / n;
        }
        Assert.Equal(7f, Mean(false) - Mean(true), 1f);   // la recta va hacia −Z
    }

    [Fact]
    public void The_sparks_come_after_the_touch_and_leave_two_scratches_and_your_light()
    {
        var rig = new Rig(Dry, None);
        rig.Drive(396f, 0.05f, 20f);
        Assert.True(rig.Bursts.Burst(0, rig.Ship(25.5f, 0f, 396f), BurstKind.Sparks, out _));
        rig.Drive(396f, 0.05f, 25.5f);
        Assert.Equal(0, rig.Sparks.Count);
        Assert.Equal(0f, rig.Bursts.Flash);
        rig.Drive(396f, 0.15f, 31f);
        Assert.InRange(rig.Sparks.Count, 80, 200);
        Assert.True(rig.Bursts.Flash > 0.5f);
        int scratches = 0;
        for (int o = 0; o < rig.Wake.Marks.Buffer.Length; o += WakePool.Stride)
            if (rig.Wake.Marks.Buffer[o + 13] > 0f && rig.Wake.Marks.Buffer[o + 10] == (float)WakeMarkKind.Scratch)
                scratches++;
        Assert.InRange(scratches, 10, 24);
        rig.Drive(396f, 1f, 47.5f);
        Assert.Equal(0f, rig.Bursts.Flash);
        Assert.Equal(0, rig.Wake.Clouds.Alive);
    }

    // Las chispas de los choques siguen como estaban; las de aquí rebotan más y no pierden velocidad de lado
    [Fact]
    public void A_spark_can_have_its_own_bounce()
    {
        var field = new SparkField(new CollisionFxSettings());
        field.Add(new Spark { Position = new(0f, 10f, 0f), Life = 5f });
        field.Add(new Spark { Position = new(0f, 10f, 0f), Life = 5f, Gravity = 17f, Drag = 0.6f, Bounce = 0.42f });
        field.Update(0.1f, null);
        var s = new CollisionFxSettings();
        Assert.Equal(-s.Gravity * 0.1f * (1f - s.AirDamping * 0.1f), field[0].Velocity.Y, 1e-4f);
        Assert.Equal(-1.7f * 0.94f, field[1].Velocity.Y, 1e-4f);
    }

    // --- El toque ---

    [Theory]
    [InlineData("vector", 160f)]
    [InlineData("vector", 396f)]
    [InlineData("blade", 160f)]
    [InlineData("blade", 396f)]
    [InlineData("hammer", 160f)]
    [InlineData("hammer", 396f)]
    public void The_touch_lowers_the_hull_and_never_below_the_minimum(string id, float kmh)
    {
        ShipVisualProfile visual = id switch
        {
            "vector" => VectorShip.Definition.Visual,
            "blade" => BladeShip.Definition.Visual,
            _ => HammerShip.Definition.Visual
        };
        RideSettings calm = RideSettings.Default with { Life = 0f };
        float hover = Track.ShipHover;
        float k = BurstSettings.Default.Strength(kmh);
        var free = new RideMotion(visual.Ride, visual.RideExtremes, 0);   // muy alta: sin altura mínima, lo que piden los muelles
        var real = new RideMotion(visual.Ride, visual.RideExtremes, 0);
        var clearance = new HullClearance(visual.RideExtremes);
        var input = new RideInput { Speed = kmh / 3.6f, TopSpeed = 110f, WallGap = 100f, Height = hover };
        for (int i = 0; i < 120; i++)
        {
            free.Update(input with { Height = 50f }, calm, Dt);
            real.Update(input, calm, Dt);
        }
        float height = -6.2f * MathF.Min(1.15f, 0.6f + 0.5f * k);
        free.Touch(height, 0.22f, 0.5f);
        real.Touch(height, 0.22f, 0.5f);
        float lowest = 0f, when = 0f, gap = 10f, shown = 0f, cabin = 0f;
        float rest = real.Pose.Rise;
        for (int i = 0; i < 90; i++)
        {
            free.Update(input with { Height = 50f }, calm, Dt / 2f);
            real.Update(input, calm, Dt / 2f);
            if (free.Pose.Rise < lowest)
                (lowest, when) = (free.Pose.Rise, (i + 1) * Dt / 2f);
            shown = MathF.Min(shown, real.Pose.Rise - rest);
            cabin = MathF.Min(cabin, real.CabinPose.Rise - rest);
            gap = MathF.Min(gap, hover + real.Pose.Rise + clearance.Lowest(real.Pose.Roll, real.Pose.Pitch));
        }
        _output.WriteLine($"{id} {kmh}: {lowest:0.00} m at {when:0.00} s, shown {shown:0.00}, cabin {cabin:0.00}, lowest point at {gap:0.00}");
        Assert.InRange(-lowest, 0.38f, 0.58f);
        Assert.InRange(when, 0.12f, 0.2f);
        Assert.True(gap > HullClearance.MinHeight - 0.02f, $"{gap}");
    }

    // --- Aterrizaje (5) ---

    [Theory]
    [InlineData(2.9f, 1f, 0, 0)]
    [InlineData(3f, 1f, 126, 44)]      // 2 × 210 × 0,3 y 2 × (46 + 26) × 0,3
    [InlineData(8f, 1f, 336, 116)]
    [InlineData(2.9f, 0f, 0, 0)]
    [InlineData(3f, 0f, 64, 32)]       // 2 × 105 × 0,3 y 2 × 52 × 0,3
    [InlineData(8f, 0f, 168, 84)]
    public void A_landing_throws_what_is_on_the_ground_and_nothing_else(float fall, float wet, int drops, int clouds)
    {
        var rig = new Rig(new WakeSurface(wet), new BurstSettings { Chance = 1f, ZonesPerKm = 200f });
        LandingLevel level = LandingImpact.Level(fall, new LandingSettings { MediumSpeed = 3f, StrongSpeed = 8f });
        // Por encima del suelo y sin llegar a 150 km/h no salta ninguna zona: solo lo del aterrizaje
        for (int i = 0; i < 20; i++)
        {
            rig.Wake.Begin(Dt);
            WakeShip ship = rig.Ship(160f + 140f / 3.6f * Dt * i, 0f, 140f);
            rig.Wake.Step(0, ship, Dt);
            if (i == 5)
                rig.Bursts.Land(0, ship, level);
            Assert.False(rig.Bursts.Step(0, ship, Dt, rig.Sparks, out _));   // sin toque
        }
        Assert.InRange(rig.Wake.Drops.Alive, drops - 2, drops + 2);
        Assert.InRange(rig.Wake.Clouds.Alive, clouds - 2, clouds + 2);
        Assert.Equal(0, rig.Sparks.Count);
        Assert.Equal(0f, rig.Bursts.Flash);
        Assert.Equal(0, rig.Bursts.CountOf(0));
    }

    // El sonido (8.2): se pide una vez por explosión, con su tipo y su fuerza, y los aterrizajes no cuentan
    [Fact]
    public void Each_burst_asks_for_its_sound_once_and_landings_do_not()
    {
        var rig = new Rig(Dry);
        WakeShip ship = rig.Ship(160f, 0f, 300f);
        Assert.False(rig.Bursts.TryTakeSound(0, out _, out _));
        rig.Bursts.Land(0, ship, LandingLevel.Strong);
        Assert.False(rig.Bursts.TryTakeSound(0, out _, out _));
        rig.Bursts.Burst(0, ship, BurstKind.DustAndSparks, out _);
        Assert.True(rig.Bursts.TryTakeSound(0, out BurstKind kind, out float k));
        Assert.Equal(BurstKind.DustAndSparks, kind);
        Assert.Equal(rig.Bursts.Settings.Strength(300f), k, 1e-4f);
        Assert.False(rig.Bursts.TryTakeSound(0, out _, out _));
        rig.Bursts.Burst(0, ship, BurstKind.Sparks, out _);
        rig.Bursts.Forget(0);
        Assert.False(rig.Bursts.TryTakeSound(0, out _, out _));
    }

    [Fact]
    public void No_zone_bursts_over_a_landing()
    {
        var rig = new Rig(Dry, new BurstSettings { Chance = 1f, ZonesPerKm = 200f });
        rig.Drive(300f, 0.05f, 20f);   // antes de las zonas
        rig.Bursts.Land(0, rig.Ship(160f, 0f, 300f), LandingLevel.Strong);
        for (int i = 0; i < 60; i++)
        {
            rig.Wake.Begin(Dt);
            rig.Step(0, rig.Ship(24f + 300f / 3.6f * Dt * i + 130f, 0f, 300f), Dt);
            if (i < 40)
                Assert.Equal(0, rig.Bursts.CountOf(0));
        }
        Assert.True(rig.Bursts.CountOf(0) > 0);
    }

    // --- Límites, pausa y borrado ---

    [Fact]
    public void Eight_ships_bursting_at_once_fit_and_yours_is_whole()
    {
        var rig = new Rig(Rain, None, 8, wakeAmount: 1f);
        void Step(int i)
        {
            rig.Wake.Begin(Dt);
            for (int k = 0; k < 8; k++)
                rig.Step(k, rig.Ship(165f * Dt * i + k * 12f, 0f, 594f, k) with { LightLeft = k == 0 ? 1f : 0f, LightRight = k == 0 ? 1f : 0f }, Dt);
        }
        for (int i = 0; i < 120; i++)
            Step(i);
        for (int k = 7; k >= 0; k--)
            rig.Bursts.Burst(k, rig.Ship(165f * Dt * 119 + k * 12f, 0f, 594f, k), BurstKind.Water, out _);
        int clouds = 0, drops = 0;
        // Las tuyas, por la luz que llevan: es la única nave con ella
        var mine = new HashSet<(float, float)>();
        var watch = Stopwatch.StartNew();
        double worst = 0;
        for (int i = 120; i < 136; i++)
        {
            watch.Restart();
            Step(i);
            worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds);
            clouds = Math.Max(clouds, rig.Wake.Clouds.Alive);
            drops = Math.Max(drops, rig.Wake.Drops.Alive);
            float[] b = rig.Wake.Drops.Buffer;
            for (int o = 0; o < b.Length; o += WakePool.Stride)
                if (b[o + 13] > 0f && b[o + 19] == 1f && b[o + 10] == 15f && b[o + 15] == 1.1f)
                    mine.Add((b[o + 16], b[o + 17]));
        }
        // A 594 km/h, k = 1,165 (el tope): 2 × 210 × 1,165 = 490
        Assert.InRange(mine.Count, 480, 520);
        _output.WriteLine($"{clouds} clouds, {drops} drops, worst step {worst:0.00} ms");
        Assert.InRange(clouds, 0, WakeEmitter.MaxClouds);
        Assert.InRange(drops, 0, WakeEmitter.MaxDrops);
    }

    [Fact]
    public void Without_time_nothing_happens_and_forgetting_stops_it()
    {
        var rig = new Rig(Dry, None);
        rig.Drive(300f, 0.05f, 20f);
        rig.Bursts.Burst(0, rig.Ship(24f, 0f, 300f), BurstKind.DustAndSparks, out _);
        Assert.False(rig.Bursts.Step(0, rig.Ship(24f, 0f, 300f), 0f, rig.Sparks, out _));
        Assert.Equal(0, rig.Wake.Clouds.Alive);
        rig.Bursts.Forget(0);
        rig.Drive(300f, 0.3f, 24f);
        Assert.Equal(0, rig.Wake.Clouds.Alive + rig.Wake.Drops.Alive + rig.Sparks.Count);
    }

    [Fact]
    public void It_makes_no_garbage()
    {
        var rig = new Rig(Dry, new BurstSettings { Chance = 1f, ZonesPerKm = 60f }, wakeAmount: 1f);
        rig.Drive(396f, 5f, 0f);
        int before = rig.Bursts.CountOf(0);
        long least = long.MaxValue;   // la tanda más limpia, como en WakeFxTests
        for (int round = 0; round < 4; round++)
        {
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            rig.Drive(396f, 3f, 550f + 330f * round);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - bytes);
        }
        Assert.Equal(0, least);
        Assert.True(rig.Bursts.CountOf(0) > before);
    }
}
