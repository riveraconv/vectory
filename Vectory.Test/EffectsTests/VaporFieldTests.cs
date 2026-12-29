using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Effects;
using Vectory.Ship;
using Vectory.Test.AudioTests;
using Vectory.Test.CircuitTest;
using Vectory.Test.ShipTests;
using Xunit;
using Xunit.Abstractions;

namespace Vectory.Test.EffectsTests;

// Vapor de las bocas de sustentación (spec docs/naves-7-idle.md, 5.4 y 9, prueba 9), con las fichas y los manifiestos reales
public class VaporFieldTests
{
    private const float Dt = 1f / 60f;
    private const float Hover = 2f;
    private static readonly string[] Ships = { "vector", "blade", "hammer" };

    private readonly ITestOutputHelper _output;

    public VaporFieldTests(ITestOutputHelper output) => _output = output;

    // Una nave que flota sobre la pista a la distancia S, quieta o en marcha
    private sealed class Floater
    {
        private readonly TrackFrame _frame;
        private readonly int _index;
        private readonly IdleMotion _motion;
        public readonly LiftState Lift;
        public float S, Lateral, Speed, Distance, Quality = 1f;
        public int Damage;
        public bool Airborne;

        public Floater(TrackFrame frame, int index, string ship, float s = 0f, float distance = 10f, LiftState? lift = null)
        {
            _frame = frame;
            _index = index;
            _motion = IdleMotionTests.Motion(ship, index);
            Lift = lift ?? LiftStateTests.Lift(ship, index);
            S = s;
            Distance = distance;
        }

        public Vector3 Origin => _frame.At(S).PointAt(Lateral, Hover);

        public void Step(VaporField field, float dt)
        {
            S += Speed * dt;
            FramePoint f = _frame.At(S);
            _motion.Update(Speed * 3.6f, Damage, IdleSettings.Default, dt);
            Lift.Update(_motion, Speed * 3.6f, Damage, IdleSettings.Default, dt, Airborne);
            IdlePose idle = _motion.Pose;
            var pose = new ShipPose(f.PointAt(Lateral + idle.Lateral, Hover + idle.Rise), f.Right, f.Normal, -f.Tangent);
            var source = new VaporShip(pose, f.Tangent * Speed, new SurfacePoint(f, Lateral, Hover, 0f), Distance, Quality, 1f);
            field.Emit(_index, Lift, _motion.Profile, source, dt);
        }
    }

    // Óvalo de unos 600 m, llano o con cuestas y peralte
    private static TrackFrame Track(bool hilly = false)
    {
        const int count = 300;
        var plan = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            float a = -i * MathF.Tau / count;
            plan[i] = new Vector3(100f * MathF.Cos(a), 0f, 90f * MathF.Sin(a));
        }
        if (!hilly)
            return new TrackFrame(plan);
        float lap = new TrackFrame(plan).LapLength;
        return new TrackFrame(plan,
            new TrackProfile(new Vector2[] { new(0f, 0f), new(lap * 0.25f, 14f), new(lap * 0.5f, 0f), new(lap * 0.75f, 14f) }, lap),
            new TrackProfile(new Vector2[] { new(0f, 0f), new(lap * 0.3f, 20f), new(lap * 0.7f, -20f) }, lap));
    }

    // La parrilla: 8 naves, la tuya y siete rivales hacia delante
    private static Floater[] Grid(TrackFrame frame, string? only = null, float rivalSpacing = 8f) => Enumerable.Range(0, 8)
        .Select(i => new Floater(frame, i, only ?? Ships[i % 3], i * 8f, 6f + i * rivalSpacing) { Lateral = i % 2 == 0 ? -5f : 5f })
        .ToArray();

    private static void Run(VaporField field, Floater[] ships, float seconds, Action? each = null, float dt = Dt)
    {
        int steps = (int)MathF.Round(seconds / dt);
        for (int n = 0; n < steps; n++)
        {
            field.Update(dt);
            foreach (Floater ship in ships)
                ship.Step(field, dt);
            each?.Invoke();
        }
    }

    private static void AssertHealthy(VaporField field, TrackFrame frame)
    {
        Assert.InRange(field.Count, 0, VaporField.MaxPuffs);
        for (int i = 0; i < field.Count; i++)
        {
            Vector3 p = field.Position(i);
            Assert.True(float.IsFinite(p.X + p.Y + p.Z + field.Velocity(i).Length() + field.Rotation(i)));
            Assert.InRange(field.Opacity(i), 0f, 0.6f);
            Assert.InRange(field.Radius(i), 0.05f, 2f);
            Assert.True(float.IsFinite(field.Tint(i)));
            float height = frame.Closest(p).Height;
            Assert.True(height > 0f, $"height {height}");
        }
    }

    // Lo que se equivoca el plano guardado, a ras de suelo, que es donde se nota
    private static float PlaneError(VaporField field, TrackFrame frame)
    {
        float worst = 0f;
        for (int i = 0; i < field.Count; i++)
        {
            float height = frame.Closest(field.Position(i)).Height;
            if (height < 0.6f)
                worst = MathF.Max(worst, MathF.Abs(height - field.Height(i)));
        }
        return worst;
    }

    [Fact]
    public void EightShips_NeverPassTheMaximum_AndNothingGoesUnderTheTrack()
    {
        TrackFrame frame = Track();
        var field = new VaporField(8, new Random(1), frame);
        int step = 0;
        Run(field, Grid(frame), 20f, () =>
        {
            Assert.InRange(field.Count, 0, VaporField.MaxPuffs);
            Assert.Equal(field.Count, Enumerable.Range(0, 8).Sum(field.Alive));
            if (++step % 20 == 0)
                AssertHealthy(field, frame);
        });
    }

    [Theory]
    [InlineData(0f, Dt)]
    [InlineData(0f, 0.1f)]
    [InlineData(8f, Dt)]
    [InlineData(16f, Dt)]
    [InlineData(24f, Dt)]
    [InlineData(16f, 0.1f)]
    public void OnHillsAndBanks_ItStaysOnTheTrack(float speed, float dt)
    {
        TrackFrame frame = Track(true);
        var field = new VaporField(8, new Random(2), frame);
        Floater[] ships = Grid(frame);
        for (int i = 0; i < ships.Length; i++)
        {
            ships[i].Speed = speed;
            ships[i].S = i * frame.LapLength / 8f;
        }
        int step = 0;
        float worst = 0f;
        Run(field, ships, 20f, () =>
        {
            if (++step % 15 != 0)
                return;
            AssertHealthy(field, frame);
            worst = MathF.Max(worst, PlaneError(field, frame));
        }, dt);
        _output.WriteLine($"speed {speed} dt {dt:0.000}: worst plane error {worst:0.000} m");
        Assert.InRange(worst, 0f, 0.1f);
    }

    // Las cuestas y los peraltes de verdad, donde se ve el vapor (hasta 110 km/h)
    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_hills")]
    public void OnTheRealTracks_ItStaysOnTheTrack(string circuit)
    {
        TrackFrame frame = TrackFile.Load(circuit).Frame();
        foreach (float speed in new[] { 0f, 10f, 18f })
        {
            var field = new VaporField(8, new Random(14), frame);
            Floater[] ships = Grid(frame);
            for (int i = 0; i < ships.Length; i++)
            {
                ships[i].Speed = speed;
                ships[i].S = i * frame.LapLength / 8f;
            }
            int step = 0;
            float worst = 0f;
            Run(field, ships, 30f, () =>
            {
                if (++step % 60 != 0)
                    return;
                AssertHealthy(field, frame);
                worst = MathF.Max(worst, PlaneError(field, frame));
            });
            _output.WriteLine($"{circuit} speed {speed}: worst plane error {worst:0.000} m");
            Assert.InRange(worst, 0f, 0.1f);
        }
    }

    [Fact]
    public void ItHits_AndOpensToTheSides()
    {
        TrackFrame frame = Track();
        var field = new VaporField(1, new Random(3), frame);
        var ship = new Floater(frame, 0, "vector");
        Run(field, new[] { ship }, 5f);
        int landed = 0;
        for (int i = 0; i < field.Count; i++)
        {
            if (!field.Landed(i))
                continue;
            landed++;
            Assert.True(Vector3.Dot(field.Velocity(i), field.Normal(i)) > 0f);
        }
        Assert.True(landed > field.Count / 2, $"{landed} of {field.Count}");
        // Hacia todos los lados
        Vector3 center = Vector3.Zero;
        for (int i = 0; i < field.Count; i++)
            center += (field.Position(i) - ship.Origin) / field.Count;
        Assert.InRange(new Vector2(center.X, center.Z).Length(), 0f, 0.6f);
    }

    [Fact]
    public void WithNoTime_NothingChanges()
    {
        TrackFrame frame = Track();
        var field = new VaporField(8, new Random(4), frame);
        Floater[] ships = Grid(frame);
        Run(field, ships, 3f);
        Vector3[] before = Enumerable.Range(0, field.Count).Select(field.Position).ToArray();
        float[] opacity = Enumerable.Range(0, field.Count).Select(field.Opacity).ToArray();
        for (int n = 0; n < 100; n++)
        {
            field.Update(0f);
            foreach (Floater ship in ships)
                ship.Step(field, 0f);
        }
        Assert.Equal(before, Enumerable.Range(0, field.Count).Select(field.Position));
        Assert.Equal(opacity, Enumerable.Range(0, field.Count).Select(field.Opacity));
    }

    // Muchas bocas, todas soplando y cerca: el tope se llena
    [Fact]
    public void WhenFull_YourShipKeepsEmitting_AndTheFarthestStop()
    {
        TrackFrame frame = Track();
        var field = new VaporField(8, new Random(5), frame);
        Floater[] ships = Enumerable.Range(0, 8)
            .Select(i => new Floater(frame, i, "vector", i * 8f, i == 0 ? 500f : 5f * i, EightMouths(i)))
            .ToArray();
        Run(field, ships[1..], 5f);
        Assert.Equal(VaporField.MaxPuffs, field.Count);

        // La tuya llega con todo lleno y tiene las mismas que si estuviera sola
        var alone = new VaporField(1, new Random(5), frame);
        var twin = new Floater(frame, 0, "vector", 0f, 0f, EightMouths(0));
        double mine = 0, expected = 0;
        for (int n = 0; n < 900; n++)
        {
            field.Update(Dt);
            for (int i = 7; i >= 0; i--)
                ships[i].Step(field, Dt);
            alone.Update(Dt);
            twin.Step(alone, Dt);
            Assert.InRange(field.Count, 0, VaporField.MaxPuffs);
            mine += field.Alive(0);
            expected += alone.Count;
        }
        Assert.InRange(mine / expected, 0.95, 1.05);
        Assert.True(field.Alive(7) < field.Alive(1) / 2, $"{field.Alive(7)} / {field.Alive(1)}");
    }

    private static LiftState EightMouths(int seed) => new(Enumerable.Range(0, 8).Select(i => new HullManifestLift
    {
        Name = $"Lift_{i}",
        Position = new[] { i % 2 == 0 ? -0.8f : 0.8f, -0.3f, i - 3f },
        R = 0.1f,
        SlotRadius = 0.124f
    }).ToList(), new Random(seed));

    // Lo que emite una nave en 60 s respecto a la tuya con PARTICLES al 100 %
    private static float Emitted(int index, float distance, float quality)
    {
        TrackFrame frame = Track();
        var field = new VaporField(8, new Random(6), frame);
        var ship = new Floater(frame, index, "blade", 0f, distance, LiftStateTests.Lift("blade")) { Quality = quality };
        double alive = 0;
        Run(field, new[] { ship }, 60f, () => alive += field.Count);
        return (float)alive;
    }

    [Fact]
    public void Rivals_EmitHalf_LessFarAway_AndFollowParticles()
    {
        float mine = Emitted(0, 500f, 1f);
        Assert.InRange(Emitted(3, 30f, 1f) / mine, 0.4f, 0.6f);
        Assert.InRange(Emitted(3, 100f, 1f) / mine, 0.18f, 0.32f);
        Assert.Equal(0f, Emitted(3, 151f, 1f));
        Assert.Equal(0f, Emitted(3, float.PositiveInfinity, 1f));
        Assert.InRange(Emitted(0, 0f, 0.5f) / mine, 0.45f, 0.55f);
        Assert.InRange(Emitted(0, 0f, 0.25f) / mine, 0.2f, 0.3f);
        Assert.Equal(0f, Emitted(0, 0f, 0f));
    }

    [Fact]
    public void AtSpeedAndInTheAir_ItStops()
    {
        TrackFrame frame = Track();
        var field = new VaporField(2, new Random(7), frame);
        var ship = new Floater(frame, 0, "vector");
        Run(field, new[] { ship }, 3f);
        Assert.True(field.Count > 50);
        ship.Speed = 111f / 3.6f;
        Run(field, new[] { ship }, 4f);
        Assert.Equal(0, field.Count);
        ship.Speed = 0f;
        Run(field, new[] { ship }, 4f);
        Assert.True(field.Count > 50);
        ship.Airborne = true;
        Run(field, new[] { ship }, 5f);
        Assert.Equal(0, field.Count);
    }

    [Fact]
    public void Clear_RemovesOnlyThatShip()
    {
        TrackFrame frame = Track();
        var field = new VaporField(8, new Random(8), frame);
        Run(field, Grid(frame), 3f);
        int[] before = Enumerable.Range(0, 8).Select(field.Alive).ToArray();
        field.Clear(2);
        Assert.Equal(0, field.Alive(2));
        Assert.DoesNotContain(2, Enumerable.Range(0, field.Count).Select(field.ShipOf));
        Assert.Equal(before.Sum() - before[2], field.Count);
        for (int i = 0; i < 8; i++)
            Assert.Equal(i == 2 ? 0 : before[i], field.Alive(i));
    }

    // Otra nave con otro número de bocas (F10): sigue sin fallar y sin tinte de una boca que ya no está
    [Fact]
    public void AnotherNumberOfMouths_IsFine()
    {
        TrackFrame frame = Track();
        var field = new VaporField(1, new Random(9), frame);
        Run(field, new[] { new Floater(frame, 0, "vector", lift: EightMouths(1)) }, 3f);
        Run(field, new[] { new Floater(frame, 0, "vector") }, Dt);
        AssertHealthy(field, frame);
        Run(field, new[] { new Floater(frame, 0, "vector", lift: new LiftState(null, new Random(1))) }, Dt);
        for (int i = 0; i < field.Count; i++)
            Assert.Equal(0f, field.Tint(i));
        Run(field, new[] { new Floater(frame, 0, "vector", lift: EightMouths(1)) }, 3f);
        AssertHealthy(field, frame);
    }

    [Fact]
    public void TheFlame_TintsWhatIsNearItsMouth()
    {
        TrackFrame frame = Track();
        var field = new VaporField(1, new Random(10), frame);
        var ship = new Floater(frame, 0, "vector");
        float near = 0f, far = float.MaxValue;
        Run(field, new[] { ship }, 5f, () =>
        {
            for (int i = 0; i < field.Count; i++)
            {
                float distance = Enumerable.Range(0, ship.Lift.Count)
                    .Min(m => Vector3.Distance(field.Position(i), ship.Origin + ship.Lift[m].Position));
                if (distance < 0.3f)
                    near = MathF.Max(near, field.Tint(i));
                else if (distance > 3f)
                    far = MathF.Min(far, field.Tint(i));
            }
        });
        Assert.True(near > 0.6f, near.ToString());
        Assert.InRange(far, 0f, 0.12f);
    }

    // Soplando salen unas tres por paso; mientras falla, una como mucho
    [Fact]
    public void AFailingMouth_BlowsLess()
    {
        TrackFrame frame = Track();
        var field = new VaporField(1, new Random(11), frame);
        var lift = new LiftState(new List<HullManifestLift> { new() { Name = "Lift_RL", Position = new[] { -1f, -0.2f, 1f }, R = 0.1f, SlotRadius = 0.124f } }, new Random(1));
        var ship = new Floater(frame, 0, "vector", lift: lift) { Damage = 3 };
        int failing = 0, most = 0;
        for (int n = 0; n < 3600; n++)
        {
            field.Update(Dt);
            int before = field.Count;
            ship.Step(field, Dt);
            int born = field.Count - before;
            if (!lift[0].Puffing)
                continue;
            if (lift[0].Output < 1f)
            {
                failing++;
                Assert.InRange(born, 0, 1);
            }
            else
            {
                most = Math.Max(most, born);
            }
        }
        Assert.True(failing > 20, failing.ToString());
        Assert.Equal(3, most);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void TheWholeGrid_Fits(string? only)
    {
        TrackFrame frame = Track();
        var field = new VaporField(8, new Random(12), frame);
        Floater[] ships = Grid(frame, only);
        Run(field, ships, 5f);
        long total = 0, mine = 0;
        int max = 0, steps = 0, full = 0;
        Run(field, ships, 60f, () =>
        {
            total += field.Count;
            mine += field.Alive(0);
            max = Math.Max(max, field.Count);
            full += field.Count == VaporField.MaxPuffs ? 1 : 0;
            steps++;
        });
        _output.WriteLine($"{only ?? "mixed"}: mean {total / steps}, max {max}, yours {mine / steps}, full {100f * full / steps:0.0} %");
        Assert.InRange(max, 1, VaporField.MaxPuffs);
    }

    [Fact]
    public void DoesNotAllocate()
    {
        TrackFrame frame = Track(true);
        var field = new VaporField(8, new Random(13), frame);
        Floater[] ships = Grid(frame);
        foreach (Floater ship in ships)
            ship.Speed = 8f;
        float sum = 0f;
        VaporSprite sprite = default;
        void Step()
        {
            field.Update(Dt);
            for (int i = 0; i < ships.Length; i++)
                ships[i].Step(field, Dt);
            for (int i = 0; i < field.Count; i++)
            {
                field.Read(i, ref sprite);
                sum += sprite.Radius + sprite.Opacity + sprite.Tint + sprite.Height;
            }
        }
        JitWarmup.Run(Step);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            Step();
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.True(float.IsFinite(sum));
    }
}
