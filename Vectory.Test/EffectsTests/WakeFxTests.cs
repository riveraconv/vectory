using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Effects;
using Vectory.Test.CircuitTest;
using Xunit;
using Xunit.Abstractions;

namespace Vectory.Test.EffectsTests;

// Rastro en pista (spec docs/naves-10-rastro.md, 2, 3, 6, 7 y 11)
public class WakeFxTests
{
    private const float Dt = 1f / 60f;
    private const float Half = 2f;
    private const float Barrier = 20.35f;
    private static readonly WakeSurface Rain = new(1f), Dry = new(0f);

    private readonly ITestOutputHelper _output;

    public WakeFxTests(ITestOutputHelper output) => _output = output;

    // Un óvalo de dos rectas de 400 m y curvas de 120 m de radio, llano o con cuestas y peralte
    private static TrackFrame Oval(bool hills = false)
    {
        var points = new List<Vector3>();
        const float radius = 120f, straight = 400f;
        for (float d = 0f; d < straight; d += 4f)
            points.Add(new Vector3(radius, -2f, straight / 2f - d));
        for (int i = 0; i < 94; i++)
            points.Add(new Vector3(radius * MathF.Cos(MathF.PI * i / 94f), -2f, -straight / 2f - radius * MathF.Sin(MathF.PI * i / 94f)));
        for (float d = 0f; d < straight; d += 4f)
            points.Add(new Vector3(-radius, -2f, -straight / 2f + d));
        for (int i = 0; i < 94; i++)
            points.Add(new Vector3(-radius * MathF.Cos(MathF.PI * i / 94f), -2f, straight / 2f + radius * MathF.Sin(MathF.PI * i / 94f)));
        if (!hills)
            return new TrackFrame(points);
        float lap = new TrackFrame(points).LapLength;
        return new TrackFrame(points,
            new TrackProfile(new List<Vector2> { new(0f, 0f), new(200f, 8f), new(450f, 0f), new(900f, 6f), new(1200f, 0f) }, lap),
            new TrackProfile(new List<Vector2> { new(0f, 0f), new(500f, 20f), new(700f, 0f), new(1200f, 15f) }, lap));
    }

    private static WakeEmitter Emitter(WakeSurface surface, TrackFrame frame, int ships = 1, WakeSettings? settings = null) =>
        new(ships, 5, surface, frame, TrackVisualSurface.Empty, Barrier, settings ?? WakeSettings.Default);

    private static WakeShip Ship(TrackFrame frame, float s, float lateral, float kmh, int rank = 0)
    {
        FramePoint f = frame.At(s);
        var forward = new Vector2(f.PlanTangent.X, f.PlanTangent.Z);
        return new WakeShip
        {
            Frame = f, Lateral = lateral, Forward = forward, Velocity = forward * kmh / 3.6f, HalfWidth = Half, Amount = 1f, Rank = rank
        };
    }

    private static void Drive(WakeEmitter e, TrackFrame frame, float kmh, float seconds, float dt = Dt, float lateral = 0f, float from = 0f,
        Action? each = null)
    {
        int steps = (int)MathF.Round(seconds / dt);
        for (int i = 0; i < steps; i++)
        {
            e.Begin(dt);
            e.Step(0, Ship(frame, from + kmh / 3.6f * dt * i, lateral, kmh), dt);
            each?.Invoke();
        }
    }

    private readonly record struct Particle(Vector3 Start, Vector3 Velocity, float Drag, float Born, float Life)
    {
        public Vector3 At(float t) => Start + Velocity * ((1f - MathF.Exp(-Drag * t)) / Drag);
    }

    private static List<Particle> Read(WakePool pool)
    {
        var list = new List<Particle>();
        float[] b = pool.Buffer;
        for (int o = 0; o < b.Length; o += WakePool.Stride)
            if (b[o + 13] > 0f)
                list.Add(new(new(b[o + 3], b[o + 7], b[o + 11]), new(b[o], b[o + 4], b[o + 8]), b[o + 6], b[o + 16], b[o + 13]));
        return list;
    }

    // --- Cuánto ---

    [Theory]
    [InlineData(60f, 0f)]
    [InlineData(100f, 0f)]
    [InlineData(200f, 0.26f)]
    [InlineData(300f, 0.61f)]
    [InlineData(396f, 1f)]
    public void The_amount_follows_the_speed(float kmh, float expected)
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(Rain, frame);
        Drive(e, frame, kmh, 1f);
        Assert.Equal(expected, e.IntensityOf(0), 0.01f);
    }

    [Fact]
    public void Boost_and_drift_add_and_the_top_is_capped()
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(Rain, frame);
        for (int i = 0; i < 180; i++)
        {
            WakeShip ship = Ship(frame, 110f * Dt * i, 0f, 396f);
            ship.Boosting = ship.Drifting = true;
            e.Begin(Dt);
            e.Step(0, ship, Dt);
        }
        Assert.Equal(1.35f * 1.2f, e.IntensityOf(0), 0.01f);
        Assert.Equal(MathF.Pow(1.35f, 1.25f), WakeSettings.Default.SpeedAmount(900f), 0.001f);
    }

    [Fact]
    public void In_the_air_it_stops()
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(Rain, frame);
        Drive(e, frame, 396f, 0.5f);
        for (int i = 30; i < 48; i++)
        {
            WakeShip ship = Ship(frame, 110f * Dt * i, 0f, 396f);
            ship.Altitude = 0.2f;
            e.Begin(Dt);
            e.Step(0, ship, Dt);
        }
        Assert.True(e.IntensityOf(0) < WakeSettings.Default.MinIntensity, $"{e.IntensityOf(0)}");
    }

    [Theory]
    [InlineData(FloorStyle.WetComposite, false, 0.55f)]
    [InlineData(FloorStyle.WipeoutHD, false, 0f)]
    [InlineData(FloorStyle.WetComposite, true, 1f)]
    [InlineData(FloorStyle.WipeoutHD, true, 1f)]
    public void The_floor_and_the_rain_decide_what_it_lifts(FloorStyle floor, bool rain, float wet)
    {
        WakeSurface surface = WakeSurface.For(floor, rain);
        Assert.Equal(wet, surface.Wet);
        Assert.Equal(wet > 0f, surface.Water);
    }

    // --- Emisión ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_amount_does_not_depend_on_the_step(bool water)
    {
        TrackFrame frame = Oval();
        WakeSurface surface = water ? Rain : Dry;
        WakeSettings s = WakeSettings.Default;
        foreach (float fps in new[] { 60f, 144f, 240f })
        {
            WakeEmitter e = Emitter(surface, frame);
            // Todo lo que nace en 1 s, contado por su hora
            var clouds = new HashSet<(float, float)>();
            var drops = new HashSet<(float, float)>();
            Drive(e, frame, 396f, 1f + 1f / fps, 1f / fps, each: () =>
            {
                foreach (Particle p in Read(e.Clouds)) clouds.Add((p.Born, p.Start.Z));
                foreach (Particle p in Read(e.Drops)) drops.Add((p.Born, p.Start.Z));
            });
            _output.WriteLine($"{fps} fps: {clouds.Count} / {drops.Count}");
            float expected = s.Cloud(surface, 1f).Rate * (water ? 1f : s.CloudSplit);
            Assert.InRange(clouds.Count, expected * 0.98f - 1f, expected * 1.02f + 1f);
            Assert.InRange(drops.Count, s.Drops(surface, 1f).Rate * 0.98f - 1f, s.Drops(surface, 1f).Rate * 1.02f + 1f);
        }
    }

    [Fact]
    public void What_is_born_in_a_step_is_spread_along_it()
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(Rain, frame, settings: new WakeSettings { Amount = 100f });
        Drive(e, frame, 396f, 2 * Dt);
        // La hora de cada una dice en qué punto del paso nació: repartidas sin huecos en los 1,83 m
        var ages = new List<float>();
        foreach (Particle p in Read(e.Drops))
            ages.Add((e.Now - p.Born) / Dt);
        ages.Sort();
        Assert.True(ages.Count > 200);
        Assert.InRange(ages[0], 0f, 0.05f);
        Assert.InRange(ages[^1], 0.95f, 1.0001f);
        for (int i = 1; i < ages.Count; i++)
            Assert.True(ages[i] - ages[i - 1] < 0.06f);
    }

    [Fact]
    public void Half_the_opacity_with_twice_the_clouds_is_the_same_amount()
    {
        TrackFrame frame = Oval();
        WakeEmitter one = Emitter(Dry, frame, settings: new WakeSettings { CloudSplit = 1f }), two = Emitter(Dry, frame, settings: new WakeSettings { CloudSplit = 2f });
        Drive(one, frame, 300f, 0.7f);
        Drive(two, frame, 300f, 0.7f);
        Assert.InRange(two.Clouds.Alive, one.Clouds.Alive * 2 - 2, one.Clouds.Alive * 2 + 2);
        Assert.Equal(one.Clouds.Buffer[LastSlot(one.Clouds) + 12], two.Clouds.Buffer[LastSlot(two.Clouds) + 12] * 2f, 0.0001f);
    }

    private static int LastSlot(WakePool pool)
    {
        for (int o = pool.Buffer.Length - WakePool.Stride; o >= 0; o -= WakePool.Stride)
            if (pool.Buffer[o + 13] > 0f)
                return o;
        return 0;
    }

    // --- Barrera y superficie ---

    [Theory]
    [InlineData(true, 1f, false)]
    [InlineData(true, -1f, false)]
    [InlineData(false, 1f, false)]
    [InlineData(true, 1f, true)]
    [InlineData(true, -1f, true)]
    public void Against_the_wall_nothing_crosses_it(bool water, float side, bool hills)
    {
        TrackFrame frame = Oval(hills);
        WakeEmitter e = Emitter(water ? Rain : Dry, frame);
        float worst = 0f, sunk = 0f;
        for (float from = 0f; from < frame.LapLength; from += 55f)
        {
            e.Clear();
            Drive(e, frame, 396f, 0.5f, lateral: side * (Barrier - Half), from: from);
            foreach (WakePool pool in new[] { e.Clouds, e.Drops })
                foreach (Particle p in Read(pool))
                    for (int i = 0; i <= 8; i++)
                    {
                        Vector3 at = p.At(p.Life * i / 8f);
                        SurfacePoint under = frame.Closest(at);
                        worst = MathF.Max(worst, MathF.Abs(under.Lateral));
                        sunk = MathF.Min(sunk, under.Height);
                        Assert.True(float.IsFinite(at.X + at.Y + at.Z));
                    }
        }
        _output.WriteLine($"lateral {worst:0.00} of {Barrier}, sunk {sunk:0.00}");
        Assert.True(worst < Barrier, $"{worst}");
    }

    // La cinta se ensancha en el shader hasta ×1,9 y se corta con lo que le queda a cada lado (COLOR.zw), en el mismo sentido
    [Theory]
    [InlineData(true, 1f)]
    [InlineData(true, -1f)]
    [InlineData(false, 1f)]
    [InlineData(false, -1f)]
    public void Against_the_wall_the_mark_stops_before_it(bool water, float side)
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(water ? Rain : Dry, frame);
        float worst = 0f;
        for (float from = 0f; from < frame.LapLength; from += 55f)
        {
            e.Clear();
            Drive(e, frame, 396f, 0.5f, lateral: side * (Barrier - Half), from: from);
            float[] b = e.Marks.Buffer;
            for (int o = 0; o < b.Length; o += WakePool.Stride)
            {
                if (b[o + 13] <= 0f)
                    continue;
                Vector3 start = new(b[o + 3], b[o + 7], b[o + 11]), end = new(b[o], b[o + 4], b[o + 8]);
                float nx = b[o + 1], nz = b[o + 5];
                Vector3 up = new(nx, MathF.Sqrt(1f - nx * nx - nz * nz), nz);
                Vector3 right = Vector3.Normalize(Vector3.Cross(end - start, up));
                float half = b[o + 9] * 1.9f;
                float left = MathF.Min(half, b[o + 14]), wide = MathF.Min(half, b[o + 15]);
                Assert.True(left + wide > half, "solo se corta el lado del muro");
                foreach (Vector3 at in new[] { start - right * left, end - right * left, start + right * wide, end + right * wide })
                    worst = MathF.Max(worst, MathF.Abs(frame.Closest(at).Lateral));
            }
        }
        _output.WriteLine($"mark {worst:0.00} of {Barrier}");
        Assert.InRange(worst, Barrier - 1f, Barrier);
    }

    [Fact]
    public void Only_the_dust_clouds_are_split()
    {
        TrackFrame frame = Oval();
        WakeEmitter one = Emitter(Rain, frame, settings: new WakeSettings { CloudSplit = 1f }), two = Emitter(Rain, frame, settings: new WakeSettings { CloudSplit = 2f });
        Drive(one, frame, 300f, 0.7f);
        Drive(two, frame, 300f, 0.7f);
        Assert.Equal(one.Clouds.Alive, two.Clouds.Alive);
    }

    // --- Límites, distancia y borrado ---

    [Fact]
    public void Eight_ships_flat_out_never_pass_the_limits_and_yours_keeps_emitting()
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(Rain, frame, 8, new WakeSettings { Amount = 6f });
        int mine = 0;
        for (int i = 0; i < 180; i++)
        {
            e.Begin(Dt);
            for (int k = 7; k >= 0; k--)   // la tuya, la última: con todo lleno
            {
                WakeShip ship = Ship(frame, 165f * Dt * i + k * 12f, 0f, 594f, k);
                ship.Boosting = true;
                float now = e.Now;
                float[] before = i > 120 && k == 0 ? (float[])e.Drops.Buffer.Clone() : Array.Empty<float>();
                e.Step(k, ship, Dt);
                for (int o = 16; o < before.Length; o += WakePool.Stride)
                    if (before[o] != e.Drops.Buffer[o])
                        mine++;
            }
            Assert.InRange(e.Clouds.Alive, 0, WakeEmitter.MaxClouds);
            Assert.InRange(e.Drops.Alive, 0, WakeEmitter.MaxDrops);
            Assert.InRange(e.Marks.Alive, 0, WakeEmitter.MaxMarks);
        }
        WakeSettings s = WakeSettings.Default;
        float expected = s.Drops(Rain, MathF.Pow(1.35f, 1.25f) * 1.35f).Rate * 6f * 59f * Dt;
        _output.WriteLine($"mine {mine} of {expected:0}, alive {e.Drops.Alive}");
        Assert.InRange(mine, expected * 0.95f, expected * 1.05f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Eight_ships_with_the_default_values_fit(bool water)
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(water ? Rain : Dry, frame, 8);
        for (int i = 0; i < 240; i++)
        {
            e.Begin(Dt);
            for (int k = 0; k < 8; k++)
            {
                WakeShip ship = Ship(frame, 165f * Dt * i + k * 12f, 0f, 594f, k);
                ship.Boosting = true;
                e.Step(k, ship, Dt);
            }
        }
        _output.WriteLine($"{e.Clouds.Alive} clouds, {e.Drops.Alive} drops, {e.Marks.Alive} marks");
        Assert.True(e.Clouds.Alive < WakeEmitter.MaxClouds);
        Assert.True(e.Drops.Alive < WakeEmitter.MaxDrops);
        Assert.True(e.Marks.Alive < WakeEmitter.MaxMarks);
    }

    [Fact]
    public void Far_rivals_and_low_particles_lift_less()
    {
        WakeSettings s = WakeSettings.Default;
        Assert.Equal(1f, s.DistanceFactor(149f));
        Assert.Equal(0.5f, s.DistanceFactor(151f));
        Assert.Equal(0f, s.DistanceFactor(301f));
        Assert.Equal(0.5f, WakeSettings.Quality(0.25f));
        Assert.Equal(0.75f, WakeSettings.Quality(0.5f));
        Assert.Equal(1f, WakeSettings.Quality(1f));
    }

    [Fact]
    public void Without_time_nothing_changes_and_clear_erases_everything()
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(Rain, frame);
        Drive(e, frame, 396f, 0.5f);
        float now = e.Now;
        float[] before = (float[])e.Clouds.Buffer.Clone();
        e.Begin(0f);
        e.Step(0, Ship(frame, 300f, 0f, 396f), 0f);
        Assert.Equal(now, e.Now);
        Assert.Equal(before, e.Clouds.Buffer);
        e.Clear();
        Assert.Equal(0, e.Clouds.Alive + e.Drops.Alive + e.Marks.Alive);
        Assert.Empty(Read(e.Clouds));
    }

    [Fact]
    public void A_replaced_ship_leaves_no_trail_between_both_places()
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(Rain, frame);
        Drive(e, frame, 396f, 0.2f);
        e.Clear();
        e.Begin(Dt);
        Assert.True(e.Step(0, Ship(frame, 0f, 0f, 396f), Dt));
        e.Begin(Dt);
        Assert.False(e.Step(0, Ship(frame, 200f, 0f, 396f), Dt));
        Assert.Equal(0, e.Clouds.Alive + e.Drops.Alive + e.Marks.Alive);
    }

    // --- Marca ---

    [Fact]
    public void The_mark_is_continuous_and_starts_behind_the_ship()
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(Dry, frame);
        Drive(e, frame, 300f, 0.5f);
        var pieces = new List<(float Born, Vector3 From, Vector3 To)>();
        float[] b = e.Marks.Buffer;
        for (int o = 0; o < b.Length; o += WakePool.Stride)
            if (b[o + 13] > 0f)
                pieces.Add((b[o + 16], new(b[o + 3], b[o + 7], b[o + 11]), new(b[o], b[o + 4], b[o + 8])));
        pieces.Sort((x, y) => x.Born.CompareTo(y.Born));
        Assert.True(pieces.Count > 10);
        for (int i = 1; i < pieces.Count; i++)
            Assert.True((pieces[i].From - pieces[i - 1].To).Length() < 1e-3f);
        Vector3 ship = frame.PointAt(300f / 3.6f * Dt * 29f, 0f, 0f);
        Assert.InRange((ship - pieces[^1].To).Length(), 1.59f, 1.61f + 1.7f);
    }

    [Fact]
    public void The_light_of_the_place_survives_packing()
    {
        foreach (float orange in new[] { 0f, 0.5f, 1f })
            foreach (float post in new[] { 0f, 0.3f, 1f })
            {
                (float o, float p) = WakeLight.Unpack(WakeLight.Pack(orange, post));
                Assert.Equal(orange, o, 0.017f);
                Assert.Equal(post, p, 0.001f);
            }
    }

    [Fact]
    public void It_makes_no_garbage()
    {
        TrackFrame frame = Oval();
        WakeEmitter e = Emitter(Rain, frame);
        Drive(e, frame, 396f, 1f);
        WakeShip a = Ship(frame, 110f, 0f, 396f), b = Ship(frame, 111.8f, 0f, 396f);
        // La tanda más limpia: con más pruebas a la vez, .NET apunta a veces algo suyo en este hilo. Lo que hiciera el código saldría en todas
        long least = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++)
            {
                e.Begin(Dt);
                e.Step(0, i % 2 == 0 ? a : b, Dt);
            }
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
