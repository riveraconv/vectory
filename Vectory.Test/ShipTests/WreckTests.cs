using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Ghost;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.ShipTests;

// Siniestro (spec docs/naves-12-choques.md, 3.1, 6, 7 y 9; pruebas 14 a 19, 22, 23 y 24 de 14)
public class WreckTests
{
    private const float Dt = 1f / 60f;
    private const float Deg = MathF.PI / 180f;
    private const float Kmh = 1f / 3.6f;
    private const float Barrier = 20f;
    private static readonly CrashSettings Crash = CrashSettings.Default;
    private static readonly TrackFrame Flat = new(Enumerable.Range(0, 800).Select(i => new Vector3(0f, 0f, -5f * i))
        .Concat(Enumerable.Range(0, 800).Select(i => new Vector3(1000f, 0f, -4000f + 5f * i))).ToArray());
    public static TheoryData<string> Ships => new() { "vector", "blade", "hammer" };

    private static ShipDefinition Ship(string name) => name switch
    {
        "vector" => VectorShip.Definition,
        "blade" => BladeShip.Definition,
        _ => HammerShip.Definition
    };

    // Otra nave le da en la cola y la empuja: el morro gira a side (+1 izquierda)
    private static CrashImpulse Hit(float side, float kmh, float front = 0f, ImpactLevel level = ImpactLevel.Strong) =>
        new(new Vector2(-side * 2f, -3f), new Vector2(side * kmh * Kmh * 0.75f, 0f), kmh * Kmh, level, front);

    private sealed class Run : IContactShip
    {
        private readonly TrackFrame _track;
        private readonly float _barrier, _dt;
        private Vector3 _position;
        public readonly ShipDefinition Definition;
        public readonly RideMotion Ride;
        public ShipPhysicsSettings Settings = ShipPhysicsSettings.Default;
        public int Falls, NormalLandings;

        public Run(string name, float speed = 70f, float fps = 60f, TrackFrame? track = null, float barrier = Barrier, float distance = 1500f,
            float lateral = 0f, int id = 0)
        {
            Id = id;
            _track = track ?? Flat;
            _barrier = barrier;
            _dt = 1f / fps;
            Definition = Ship(name);
            Ride = new RideMotion(Definition.Visual.Ride, Definition.Visual.RideExtremes, 0, Definition.Visual.RolledExtremes);
            Physics.SetTrack(_track, _barrier);
            FramePoint f = _track.At(distance);
            _position = f.PointAt(lateral, 0f) + Vector3.UnitY * Settings.Vertical.Hover;
            Physics.Place(_position, MathF.Atan2(-f.PlanTangent.X, -f.PlanTangent.Z), speed, Settings.Boost);
        }

        public int Id { get; }
        public ShipPhysics Physics { get; } = new();
        public ShipShape Shape => ShipShape.From(Definition.Visual);
        public Vector3 Position => _position;
        public Vector3 PreviousPosition { get; private set; }
        public PassableState Passable { get; } = new();
        public bool CanCollide => true;
        public Slipstream Slipstream { get; } = new();
        public WreckState Wreck => Physics.Spin.Wreck;
        public float Speed => Physics.Dynamics.RealSpeed;
        public float Above => _position.Y - Physics.Surface.SurfaceY - Settings.Vertical.Hover;

        public void MoveBy(Vector2 delta)
        {
            _position += new Vector3(delta.X, 0f, delta.Y);
            Physics.AfterContactMove(ref _position);
        }

        public void Step(ShipInput input = default, float? dt = null)
        {
            PreviousPosition = _position;
            float step = dt ?? _dt;
            Physics.Move(ref _position, input, false, true, Definition.Technical, Definition.Visual.CollisionHalfWidth, Settings, step,
                Definition.Visual.CollisionShape);
            Falls += Physics.Vertical.Crashed ? 1 : 0;
            NormalLandings += Physics.Vertical.Landed ? 1 : 0;
            Ride.TakeCrash(Physics, 1f);
            Ride.Update(RideInput.From(Physics, 0f, Definition.Technical.MaxSpeed, _position.Y, Definition.Visual.CollisionHalfWidth,
                Settings.Vertical.Hover, Settings.Vertical.Gravity), RideSettings.Default, step);
        }
    }

    // 14. Justo por debajo del umbral no; en él y por encima, sí; de frente o si es medio, nunca
    [Theory]
    [InlineData(CrashSettings.DefaultWreckSpeed - 1f, 0f, ImpactLevel.Strong, false)]
    [InlineData(CrashSettings.DefaultWreckSpeed, 0f, ImpactLevel.Strong, true)]
    [InlineData(300f, 0f, ImpactLevel.Strong, true)]
    [InlineData(300f, 0.29f, ImpactLevel.Strong, true)]
    [InlineData(300f, 0.3f, ImpactLevel.Strong, false)]
    [InlineData(300f, 1f, ImpactLevel.Strong, false)]
    [InlineData(300f, 0f, ImpactLevel.Medium, false)]
    public void Only_a_very_strong_hit_not_head_on_wrecks(float kmh, float front, ImpactLevel level, bool wreck)
    {
        var run = new Run("vector");
        run.Step();
        Assert.Equal(wreck, run.Physics.Hit(Hit(1f, kmh, front, level)));
        run.Step();
        Assert.Equal(wreck, run.Wreck.Active);
        Assert.Equal(wreck, run.Physics.Vertical.Airborne);
        Assert.Equal(wreck ? 1 : 0, run.Wreck.Count);
    }

    // Ídem contra el muro de verdad: de morro a fondo no; de costado, sí, y el contacto lo dice
    [Theory]
    [InlineData(90f, 300f, false)]
    [InlineData(0f, CrashSettings.DefaultWreckSpeed - 8f, false)]
    [InlineData(0f, CrashSettings.DefaultWreckSpeed + 30f, true)]
    public void The_wall_wrecks_only_from_the_side(float nose, float kmh, bool wreck)
    {
        var run = new Run("vector", 0f);
        run.Step();
        run.Physics.Dynamics.Reset(-nose * Deg, 0f);
        run.Physics.Dynamics.SetVelocity(new Vector2(kmh * Kmh, 0f));
        bool said = false;
        for (int i = 0; i < 60 && !run.Physics.LastBarrierTouch.IsNewImpact; i++)
        {
            run.Physics.Dynamics.SetVelocity(new Vector2(kmh * Kmh, 0f));
            run.Step();
            said |= run.Physics.LastBarrierTouch.IsWreck;
        }
        Assert.Equal(ImpactLevel.Strong, run.Physics.LastBarrierTouch.Level);
        Assert.Equal(wreck, said);
        run.Step();
        Assert.Equal(wreck, run.Wreck.Active);
    }

    // 3.1. Solo cuenta lo que da el golpe: entre 8 y 10 rad/s, venga girando como venga
    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void The_turn_is_only_the_one_of_the_hit_between_8_and_10(float side)
    {
        foreach (float point in new[] { 0f, 0.05f, 3f })
            foreach (bool turning in new[] { false, true })
            {
                var spin = new SpinState();
                if (turning)
                {
                    spin.Hit(Hit(-side, 120f), Crash);
                    spin.Begin(Crash);
                }
                spin.Hit(Hit(side, 250f) with { Point = new Vector2(0f, -point) }, Crash, true);
                Assert.True(spin.Begin(Crash));
                Assert.InRange(MathF.Abs(spin.Rate), 8f, 10f);
                if (point > 0f)
                    Assert.Equal(side, MathF.Sign(spin.Rate));
                Assert.True(spin.Spinning);
            }
    }

    // 15. Sube 3,1 m, da una sola vuelta hacia el lado contrario al golpe, acaba derecha y cae dos veces, con su pérdida
    [Theory]
    [MemberData(nameof(Ships))]
    public void It_jumps_rolls_once_and_falls_twice(string name)
    {
        foreach (float fps in new[] { 60f, 144f, 240f })
            foreach (float side in new[] { 1f, -1f })
            {
                var run = new Run(name, fps: fps, barrier: 500f);
                run.Step();
                run.Physics.Hit(Hit(side, 250f));
                float top = 0f, turned = 0f, before = run.Ride.Pose.Roll, air = 0f, biggest = 0f;
                float speed = 0f;
                for (int i = 0; i < 10 * fps && (i == 0 || run.Wreck.Active); i++)
                {
                    int falls = run.Falls;
                    speed = run.Speed;
                    run.Step();
                    top = MathF.Max(top, run.Above);
                    if (falls == 0)
                    {
                        float step = MathF.IEEERemainder(run.Ride.Pose.Roll - before, 2f * MathF.PI);
                        turned += step;
                        biggest = MathF.Max(biggest, MathF.Abs(step) * fps * Dt);
                        air += 1f / fps;
                    }
                    before = run.Ride.Pose.Roll;
                    if (run.Falls > falls)
                    {
                        Assert.Equal(0.86f, run.Speed / speed, 0.01f);
                        // Lo que quede es de los muelles del golpe, no de la vuelta
                        Assert.Equal(run.Ride.CrashRoll / Deg, MathF.IEEERemainder(run.Ride.Pose.Roll, 2f * MathF.PI) / Deg, 3f);
                    }
                }
                Assert.InRange(top, 3f, 3.2f);
                Assert.InRange(air, 1.31f, 1.36f);
                Assert.Equal(-side * 360f, turned / Deg, 12f);   // el ladeo del golpe aún se balancea un poco
                Assert.InRange(biggest / Deg, 5f, 14f);
                Assert.Equal((2, 0), (run.Falls, run.NormalLandings));
                Assert.False(run.Physics.Spin.Spinning);
                for (int i = 0; i < 3 * fps; i++)
                    run.Step();
                Assert.InRange(MathF.Abs(MathF.IEEERemainder(run.Ride.Pose.Roll, 2f * MathF.PI)) / Deg, 0f, 1.5f);
                Assert.Equal((2, 0, 1), (run.Falls, run.NormalLandings, run.Wreck.Count));
            }
    }

    // La vuelta sola, sin los muelles: exactamente 360° en el paso en que cae, y luego nada
    [Fact]
    public void The_roll_ends_exactly_upright()
    {
        var run = new Run("vector", barrier: 500f);
        run.Step();
        run.Physics.Hit(Hit(1f, 250f));
        run.Physics.TakeHullKick();
        while (run.Falls == 0)
        {
            run.Step();
            if (run.Falls == 0)
                Assert.InRange(run.Wreck.Turn, 0f, 0.999f);
        }
        Assert.Equal(1f, run.Wreck.Turn);
        Assert.InRange(MathF.Abs(run.Ride.Pose.Roll) / Deg, 0f, 1f);
        run.Step();
        Assert.Equal(0f, run.Wreck.Turn);
        Assert.InRange(MathF.Abs(run.Ride.Pose.Roll) / Deg, 0f, 1f);
    }

    // En cuestas, crestas, valles y peraltes: dos caídas justas, ningún aterrizaje normal, una vuelta entera sin saltos y ninguna
    // punta del casco de verdad por debajo de 0,25 m, tampoco boca abajo o de canto (15 y 18)
    [Theory]
    [InlineData("vector", "test_hills", 50f)]   // a 110 m/s contra una subida el vuelo se queda en 0,33 s
    [InlineData("blade", "test_hills", 50f)]
    [InlineData("hammer", "test_hills", 50f)]
    [InlineData("vector", "circuit_01", 15f)]
    [InlineData("blade", "circuit_01", 15f)]
    [InlineData("hammer", "circuit_01", 15f)]
    public void On_any_slope_it_is_the_same_wreck(string name, string circuit, float fastest)
    {
        TrackFile file = TrackFile.Load(circuit);
        TrackFrame frame = file.Frame();
        float barrier = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap);
        Vector3[] hull = GlbVertices.Read(Path.Combine(Root(), "assets", "ships", $"hull_{name}.glb"));
        var points = hull.Where((_, i) => i % 7 == 0).Concat(Ship(name).Visual.RideExtremes)
            .Concat(Ship(name).Visual.RolledExtremes).ToArray();
        float lowest = float.MaxValue, biggest = 0f, shortest = 9f, longest = 0f;
        for (float at = 0f; at < frame.LapLength; at += 40f)
            foreach (float speed in new[] { 40f, 75f, 110f })
            {
                var run = new Run(name, speed, 60f, frame, barrier, at);
                run.Step();
                if (run.Physics.Vertical.Airborne)
                    continue;
                run.Physics.Hit(Hit(at % 80f == 0f ? 1f : -1f, 250f));
                float before = 0f, air = 0f;
                for (int i = 0; i < 900 && (i == 0 || run.Wreck.Active); i++)
                {
                    int falls = run.Falls;
                    run.Step();
                    if (falls == 0)
                    {
                        air += Dt;
                        float turn = Roll(run.Wreck.Turn);
                        biggest = MathF.Max(biggest, turn - before);
                        Assert.True(turn >= before - 0.001f, $"{at} m, {speed} m/s, step {i}: {turn} < {before}");
                        before = turn;
                    }
                    RidePose pose = run.Ride.Pose;
                    float height = (run.Position.Y - run.Physics.Surface.SurfaceY) * run.Physics.Surface.Frame.Normal.Y;
                    lowest = MathF.Min(lowest, height + pose.Rise + HullClearance.LowestPoint(points, pose.Roll, pose.Pitch));
                }
                Assert.False(run.Wreck.Active);
                Assert.Equal(360f, before, 0.001f);
                Assert.True((run.Falls, run.NormalLandings, run.Wreck.Count) == (2, 0, 1), $"{at} m, {speed} m/s: {run.Falls} {run.NormalLandings} {run.Wreck.Count}");
                shortest = MathF.Min(shortest, air);
                longest = MathF.Max(longest, air);
            }
        Assert.True(lowest >= 0.25f, $"{name}: {lowest:0.00} m");
        Assert.True(biggest < fastest, $"{name}: {biggest:0.0} deg in a step; flights {shortest:0.00}-{longest:0.00} s");
    }

    private static float Roll(float turn) => 360f * turn * turn * (3f - 2f * turn);

    // 16. En el aire no atraviesa la barrera
    [Theory]
    [MemberData(nameof(Ships))]
    public void In_the_air_it_does_not_cross_the_barrier(string name)
    {
        for (float angle = -90f; angle <= 90f; angle += 15f)
        {
            var run = new Run(name, 0f);
            run.Step();
            run.Physics.Hit(Hit(1f, 250f));
            run.Step();
            run.Physics.Dynamics.SetVelocity(new Vector2(MathF.Cos(angle * Deg), MathF.Sin(angle * Deg)) * 60f);
            float furthest = 0f;
            bool touchedInTheAir = false;
            for (int i = 0; i < 120; i++)
            {
                run.Step();
                HullShape shape = run.Definition.Visual.CollisionShape;
                Vector2 f = run.Physics.Dynamics.Forward;
                furthest = MathF.Max(furthest, run.Position.X + HullReach.Reach(shape, -f.Y, f.X, 1f, out _));
                touchedInTheAir |= run.Physics.LastBarrierTouch.Contact && run.Above > 1f;
            }
            Assert.InRange(furthest, 0f, Barrier + 0.1f);
            if (MathF.Abs(angle) <= 45f)
                Assert.True(touchedInTheAir, $"{angle}");
        }
    }

    // 16. Con más de 1,5 m, otra nave pasa por debajo sin tocarla; con menos, chocan
    [Fact]
    public void Another_ship_passes_below()
    {
        foreach (bool flying in new[] { true, false })
        {
            var a = new Run("vector", 0f, id: 0);
            var b = new Run("vector", 90f, distance: 1455f, id: 1);
            a.Step();
            b.Step();
            if (flying)
            {
                a.Physics.Hit(Hit(1f, 250f));
                for (int i = 0; i < 25; i++)
                    a.Step();
            }
            var ships = new List<IContactShip> { a, b };
            var solver = new ShipContactSolver();
            int events = 0;
            for (int i = 0; i < 36; i++)
            {
                a.Step();
                b.Step(new ShipInput { Accelerate = true });
                solver.Solve(ships, Dt);
                events += solver.Events.Count;
            }
            Assert.Equal(!flying, events > 0);
        }
    }

    // Entre naves, las dos; y si una ya está en siniestro, no empieza otro
    [Fact]
    public void Both_ships_wreck_unless_one_already_is()
    {
        foreach (bool already in new[] { false, true })
        {
            var a = new Run("vector", 0f, id: 0);
            var b = new Run("blade", 0f, lateral: 7f, id: 1);
            a.Step();
            b.Step();
            if (already)
            {
                b.Physics.Hit(Hit(1f, 250f));
                b.Step();
            }
            a.Physics.Dynamics.SetVelocity(new Vector2(40f, 0f));
            b.Physics.Dynamics.SetVelocity(new Vector2(-40f, 0f));
            var ships = new List<IContactShip> { a, b };
            var solver = new ShipContactSolver();
            ShipContactEvent hit = default;
            for (int i = 0; i < 20 && !hit.IsNewImpact; i++)
            {
                a.Step();
                b.Step();
                solver.Solve(ships, Dt);
                foreach (ShipContactEvent e in solver.Events)
                    if (e.IsNewImpact)
                        hit = e;
            }
            Assert.True(hit.IsNewImpact && hit.ClosingSpeed >= CrashSettings.DefaultWreckSpeed * Kmh);
            Assert.Equal((true, !already), (hit.WreckA, hit.WreckB));
            a.Step();
            b.Step();
            Assert.Equal((1, 1), (a.Wreck.Count, b.Wreck.Count));
        }
    }

    // Dura más que un trompo por el vuelo: menos de 4 s sin tocar nada y, alargándolo a propósito, menos de 4,5
    [Theory]
    [MemberData(nameof(Ships))]
    public void It_ends_soon(string name)
    {
        foreach (float side in new[] { 1f, -1f })
            foreach (float kmh in new[] { CrashSettings.DefaultWreckSpeed, 260f, 300f })
                foreach (int steer in new[] { -1, 0, 1 })
                {
                    var run = new Run(name, 80f);
                    run.Step();
                    run.Physics.Hit(Hit(side, kmh));
                    int steps = 0;
                    do
                        run.Step(new ShipInput { Accelerate = true, SteerLeft = steer > 0, SteerRight = steer < 0 });
                    while (run.Wreck.Active && ++steps < 1200);
                    Assert.True(steps * Dt < (steer == 0 ? 4f : 4.5f), $"{name}: {kmh} km/h, side {side}, steer {steer}: {steps * Dt:0.00} s");
                    Assert.Equal((2, false), (run.Falls, run.Physics.Spin.Spinning));
                }
    }

    // Otro golpe en pleno siniestro la gira con las reglas de siempre, sin lanzarla otra vez ni cortarlo
    [Fact]
    public void Another_hit_only_turns_it()
    {
        var run = new Run("vector", barrier: 500f);
        run.Step();
        run.Physics.Hit(Hit(1f, 250f));
        for (int i = 0; i < 20; i++)
            run.Step();
        float rate = run.Physics.Spin.Rate, up = run.Physics.Vertical.VerticalSpeed, turn = run.Wreck.Turn;
        CrashImpulse again = Hit(1f, 300f);
        Assert.False(run.Physics.Hit(again));
        run.Step();
        Assert.Equal(MathF.Min(rate * Crash.SpinCarry + CrashSpin.Turn(again, Crash), Crash.StrongCapFull), run.Physics.Spin.Rate, 0.1f);
        Assert.Equal(up - 14f * Dt, run.Physics.Vertical.VerticalSpeed, 0.001f);
        Assert.InRange(run.Wreck.Turn, turn, turn + 0.03f);
        while (run.Wreck.Active)
            run.Step();
        Assert.Equal((2, 0, 1), (run.Falls, run.NormalLandings, run.Wreck.Count));
    }

    // 17. Los puntos de la tabla 7, en lugar de los del fuerte
    [Fact]
    public void Damage_is_the_one_of_the_table()
    {
        ContactDamageSettings s = ContactDamageSettings.Default;
        Assert.Equal((6, 3, 6), (ContactDamage.Points(ImpactLevel.Strong, ContactRole.Rammer, s, true),
            ContactDamage.Points(ImpactLevel.Strong, ContactRole.Receiver, s, true), ContactDamage.Points(ImpactLevel.Strong, ContactRole.Mutual, s, true)));
        Assert.Equal((3, 1, 3), (ContactDamage.Points(ImpactLevel.Strong, ContactRole.Rammer, s),
            ContactDamage.Points(ImpactLevel.Strong, ContactRole.Receiver, s), ContactDamage.Points(ImpactLevel.Strong, ContactRole.Mutual, s)));
        var damage = new DamageModel(DamageSettings.Default);
        damage.AddImpact(ImpactLevel.Strong, true);
        Assert.Equal((6, 2), (damage.Points, damage.Level));
        damage.AddImpact(ImpactLevel.Strong);
        damage.AddImpact(ImpactLevel.Medium, true);
        Assert.Equal(10, damage.Points);
    }

    // 19. Casco y altura, iguales a 60, 144 y 240 fps, comparando cada doceava de segundo
    [Theory]
    [MemberData(nameof(Ships))]
    public void It_is_the_same_at_any_frame_rate(string name)
    {
        float[] fps = { 60f, 144f, 240f };
        var runs = fps.Select(f => new Run(name, fps: f, barrier: 500f)).ToArray();
        foreach (Run run in runs)
            run.Physics.Hit(Hit(1f, 250f));
        for (int twelfth = 0; twelfth < 15; twelfth++)   // hasta la primera caída, que cae en un paso o en otro
        {
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < (int)fps[k] / 12; i++)
                    runs[k].Step();
            for (int k = 1; k < 3; k++)
            {
                Assert.Equal(runs[0].Above, runs[k].Above, 0.02f);
                Assert.Equal(runs[0].Ride.Pose.Rise, runs[k].Ride.Pose.Rise, 0.02f);
                Assert.Equal(runs[0].Ride.Pose.Roll / Deg, runs[k].Ride.Pose.Roll / Deg, 0.5f);
                Assert.Equal(runs[0].Ride.Pose.Pitch / Deg, runs[k].Ride.Pose.Pitch / Deg, 0.5f);
            }
        }
    }

    // Empezado ya en el aire (salto de cresta) o en pleno trompo, es el mismo siniestro; quitarlo en el aire deja un salto normal
    [Fact]
    public void It_starts_in_the_air_or_spinning_too()
    {
        foreach (bool flying in new[] { true, false })
        {
            var run = new Run("vector", barrier: 500f);
            run.Step();
            if (flying)
                run.Physics.Vertical.Launch(8f, 0f);
            else
                run.Physics.Hit(Hit(-1f, 150f));
            for (int i = 0; i < 20; i++)
                run.Step();
            Assert.Equal((flying, !flying), (run.Physics.Vertical.Airborne, run.Physics.Spin.Spinning));
            Assert.True(run.Physics.Hit(Hit(1f, 250f)));
            float turn = 0f;
            for (int i = 0; i < 900 && (i == 0 || run.Wreck.Active); i++)
            {
                run.Step();
                turn = MathF.Max(turn, run.Wreck.Turn);
            }
            Assert.Equal((false, false, 1f), (run.Wreck.Active, run.Physics.Vertical.Airborne, turn));
            Assert.Equal((2, 0, 1), (run.Falls, run.NormalLandings, run.Wreck.Count));
        }

        var cleared = new Run("vector", barrier: 500f);
        cleared.Step();
        cleared.Physics.Hit(Hit(1f, 250f));
        for (int i = 0; i < 30; i++)
            cleared.Step();
        cleared.Physics.UseCrash = false;
        for (int i = 0; i < 180; i++)
            cleared.Step();
        Assert.Equal((false, false, 0, 1), (cleared.Wreck.Active, cleared.Physics.Vertical.Airborne, cleared.Falls, cleared.NormalLandings));
    }

    // 22. Con CRASH apagado no hay siniestro
    [Fact]
    public void With_crash_off_there_is_no_wreck()
    {
        var run = new Run("vector");
        run.Physics.UseCrash = false;
        run.Step();
        Assert.False(run.Physics.Hit(Hit(1f, 300f)));
        run.Step();
        Assert.False(run.Wreck.Active || run.Physics.Vertical.Airborne);
        Assert.Equal((default, default), (run.Physics.TakeHullKick(), run.Physics.TakeCameraKick()));
    }

    // 23. Con delta 0 no cambia nada, tampoco recién botada; colocarla en pleno siniestro la deja limpia
    [Fact]
    public void Paused_nothing_moves_and_placing_it_cleans_it()
    {
        var run = new Run("vector", barrier: 500f);
        run.Step();
        run.Physics.Hit(Hit(1f, 250f));
        for (int i = 0; run.Wreck.Active; i++)
        {
            run.Step();
            var before = (run.Position, run.Physics.Dynamics.Yaw, run.Physics.Dynamics.Velocity, run.Physics.Spin.Rate, run.Wreck.Turn, run.Wreck.Landings, run.Ride.Pose);
            int falls = run.Falls;
            run.Step(dt: 0f);
            Assert.Equal(before, (run.Position, run.Physics.Dynamics.Yaw, run.Physics.Dynamics.Velocity, run.Physics.Spin.Rate, run.Wreck.Turn, run.Wreck.Landings, run.Ride.Pose));
            Assert.Equal(falls, run.Falls);
        }
        foreach (int steps in new[] { 0, 1, 30, 90 })
        {
            run = new Run("vector", barrier: 500f);
            run.Step();
            run.Physics.Hit(Hit(1f, 250f));
            for (int i = 0; i < steps; i++)
                run.Step();
            Vector3 position = Flat.At(1500f).PointAt(0f, 0f) + Vector3.UnitY * run.Settings.Vertical.Hover;
            run.Physics.Place(position, 0f, 0f, run.Settings.Boost);
            run.Ride.Reset();
            Assert.Equal((false, false, false, 0f, 1f), (run.Wreck.Active, run.Physics.Spin.Spinning, run.Physics.Vertical.Airborne, run.Physics.Spin.Rate, run.Physics.Spin.Grip));
            Assert.Equal((default, default, default), (run.Physics.TakeHullKick(), run.Physics.TakeCameraKick(), run.Ride.Pose));
            int falls = run.Falls;
            for (int i = 0; i < 60; i++)
                run.Step();
            Assert.Equal((falls, 0), (run.Falls, run.NormalLandings));
            Assert.Equal(0f, run.Ride.Pose.Roll, 0.02f);
        }
    }

    // Otra nave (F10) en plena vuelta: derecha, sin arrastrar el giro
    [Fact]
    public void Changing_ship_in_the_air_leaves_it_upright()
    {
        var run = new Run("vector", barrier: 500f);
        run.Step();
        run.Physics.Hit(Hit(1f, 250f));
        for (int i = 0; i < 40; i++)
            run.Step();
        Assert.True(MathF.Abs(run.Ride.Pose.Roll) > 2f);
        run.Physics.ClearCrash();
        run.Ride.SetShip(BladeShip.Definition.Visual.Ride, BladeShip.Definition.Visual.RideExtremes, BladeShip.Definition.Visual.RolledExtremes);
        Assert.InRange(MathF.Abs(run.Ride.Pose.Roll), 0f, 1f);
        for (int i = 0; i < 120; i++)
            run.Step();
        Assert.False(run.Physics.Vertical.Airborne || run.Wreck.Active);
        Assert.InRange(MathF.Abs(run.Ride.Pose.Roll) / Deg, 0f, 1.5f);
    }

    // El fantasma, grabado a 20 Hz, gira por el lado bueno y no se aparta de la nave
    [Fact]
    public void The_ghost_replays_the_whole_roll()
    {
        var run = new Run("vector", barrier: 500f);
        run.Step();
        var recorder = new GhostRecorder();
        recorder.Begin();
        var real = new List<(double Time, Quaternion Rotation)>();
        Quaternion Rotation() => Quaternion.CreateFromYawPitchRoll(run.Physics.Dynamics.Yaw + run.Ride.Pose.Yaw, run.Ride.Pose.Pitch,
            run.Ride.BlendSteadyRoll(0f, 1f));
        run.Physics.Hit(Hit(1f, 250f));
        for (int i = 0; i < 150; i++)
        {
            run.Step();
            real.Add((i * Dt, Rotation()));
            recorder.Sample(i * Dt, run.Position, Rotation());
        }
        GhostRecording ghost = recorder.Finish(150 * Dt, run.Position, Rotation());
        float worst = 0f;
        foreach ((double time, Quaternion rotation) in real)
        {
            Assert.True(GhostPlayback.TryGetPose(ghost, time, out _, out Quaternion shown));
            worst = MathF.Max(worst, 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(rotation, shown)))) / Deg);
        }
        Assert.InRange(worst, 0f, 6f);
    }

    // El golpe en el casco no lo levanta (salta la nave entera); en la cámara, 41,4 m/s, y 9 hacia abajo en cada caída
    [Fact]
    public void The_kicks_are_the_ones_of_a_wreck()
    {
        Assert.Equal(0f, HullKick.From(Hit(1f, 250f), true).Rise);
        Assert.Equal(HullKick.From(Hit(1f, 250f)).Roll, HullKick.From(Hit(1f, 250f), true).Roll);
        CameraKick kick = CameraKick.From(Hit(1f, 250f), Vector2.UnitX, -Vector2.UnitY, true);
        Assert.Equal(41.4f, new Vector2(kick.Velocity.X, kick.Velocity.Z).Length(), 0.01f);
        Assert.Equal(1.5f, MathF.Abs(kick.Roll), 0.001f);
        Assert.Equal(41.4f, kick.With(CameraKick.From(Hit(1f, 120f), Vector2.UnitX, -Vector2.UnitY)).Velocity.X * -1f, 0.01f);

        var run = new Run("vector", barrier: 500f);
        run.Step();
        run.Physics.Hit(Hit(1f, 250f));
        run.Step();
        run.Physics.TakeCameraKick();
        var falls = new List<CameraKick>();
        while (run.Wreck.Active)
        {
            run.Step();
            CameraKick now = run.Physics.TakeCameraKick();
            if (now != default)
                falls.Add(now);
        }
        Assert.Equal(new[] { new CameraKick(new Vector3(0f, -9f, 0f), 0f), new CameraKick(new Vector3(0f, -9f, 0f), 0f) }, falls);
    }

    // 9.1. Persecución: un 50 % más lejos y 0,12 rad más alta, con 0,3 s al entrar y 0,7 al salir; igual a cualquier fps
    [Fact]
    public void The_chase_camera_moves_away_and_comes_back()
    {
        foreach (float fps in new[] { 60f, 144f, 240f })
        {
            var crash = new CrashCamera();
            Assert.Equal((2f, 8f), crash.Place(2f, 8f));
            void Wait(float seconds, bool wreck)
            {
                for (int i = 0; i < (int)MathF.Round(seconds * fps); i++)
                    crash.Update(new CrashCameraInput { Wreck = wreck, Spinning = wreck }, 1f / fps);
            }
            Wait(0.5f, true);
            float w = 1f - MathF.Exp(-0.5f / 0.3f);
            Assert.Equal(8f * (1f + 0.5f * w) * MathF.Cos(0.12f * w) - 2f * MathF.Sin(0.12f * w), crash.Place(2f, 8f).Back, 0.02f);
            Wait(3f, true);
            (float up, float back) = crash.Place(2f, 8f);
            Assert.Equal(new Vector2(2f, 12f).Length(), new Vector2(up, back).Length(), 0.02f);
            Assert.Equal(MathF.Atan2(2f, 12f) + 0.12f, MathF.Atan2(up, back), 0.001f);
            Wait(0.7f, false);
            Assert.Equal(8f * (1f + 0.5f * MathF.Exp(-1f)), new Vector2(crash.Place(0f, 8f).Up, crash.Place(0f, 8f).Back).Length(), 0.02f);
            Wait(6f, false);
            Assert.Equal((2f, 8f), crash.Place(2f, 8f));
        }
    }

    // En cabina se ve desde fuera, aunque el trompo no, y 0,7 s más. Con delta 0 no corre; Reset la devuelve ya
    [Fact]
    public void The_cockpit_cuts_to_the_outside_view()
    {
        var crash = new CrashCamera();
        crash.Update(new CrashCameraInput { Spinning = true }, Dt);
        Assert.False(crash.Outside);
        crash.Update(new CrashCameraInput { Spinning = true, Wreck = true }, Dt);
        Assert.True(crash.Outside);
        for (int i = 0; i < 100; i++)
            crash.Update(default, 0f);
        int left = 0;
        while (crash.Outside)
        {
            crash.Update(default, Dt);
            left++;
        }
        Assert.InRange(left * Dt, 0.68f, 0.72f);
        crash.Update(new CrashCameraInput { Spinning = true, Wreck = true }, Dt);
        crash.Reset();
        Assert.False(crash.Outside);
        Assert.Equal((2f, 8f), crash.Place(2f, 8f));
    }

    // 24. A COCKPIT SHAKE 0, ni el golpe ni las caídas llegan a la cabina
    [Fact]
    public void Without_cockpit_shake_the_cockpit_does_not_move()
    {
        var crash = new CrashCamera();
        crash.Update(new CrashCameraInput { Kick = CameraKick.From(Hit(1f, 250f), Vector2.UnitX, Vector2.UnitY, true), Wreck = true }, Dt);
        crash.Update(new CrashCameraInput { Kick = CameraKick.Fall, Wreck = true }, Dt);
        Assert.Equal((Vector3.Zero, 0f), (crash.CockpitShift, crash.CockpitShiftRoll));
        Assert.NotEqual(Vector3.Zero, crash.Shift);
    }

    // La cámara alejada, con el golpe más fuerte y las caídas, no atraviesa la barrera ni la pista
    [Fact]
    public void The_far_camera_stays_inside()
    {
        for (float lateral = -16f; lateral <= 16f; lateral += 8f)
            for (float going = 0f; going < 360f; going += 45f)
            {
                var crash = new CrashCamera();
                Vector3 ship = Flat.At(1500f).PointAt(lateral, 2f);
                var direction = new Vector2(MathF.Sin(going * Deg), MathF.Cos(going * Deg));
                for (int i = 0; i < 240; i++)
                {
                    CameraKick kick = i == 0 ? CameraKick.From(Hit(1f, 300f) with { Force = -direction }, Vector2.UnitX, Vector2.UnitY, true)
                        : i is 80 or 112 ? CameraKick.Fall : default;
                    crash.Update(new CrashCameraInput { Wreck = i < 150, Spinning = i < 150, Hits = 1, Velocity = direction * 50f, Kick = kick }, Dt);
                    (float up, float back) = crash.Place(2.6f, 7f);
                    Vector3 camera = ship + new Vector3(-direction.X * back, up, -direction.Y * back);
                    // La de siempre ya podía estar fuera al llegar el golpe: se corrige poco a poco
                    camera += crash.Limit(Flat, Barrier, camera, Dt);
                    SurfacePoint under = Flat.SurfaceUnder(camera.X, camera.Z, camera.Y);
                    if (i > 60)
                        Assert.True(MathF.Abs(under.Lateral) <= Barrier && under.Height > 0.2f, $"{lateral} {going} {i}: {under.Lateral:0.0} {under.Height:0.00}");
                }
            }
    }

    // Sin basura en ningún paso del siniestro
    [Fact]
    public void It_does_not_allocate()
    {
        long Cost()
        {
            var run = new Run("vector");
            run.Step();
            run.Physics.Hit(Hit(1f, 250f));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 240; i++)
                run.Step();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Cost();
        // Lo que reserve el compilador en una pasada suelta no cuenta: lo del juego saldría en todas
        long cost = Cost();
        for (int i = 0; i < 5 && cost > 0; i++)
            cost = Cost();
        Assert.Equal(0, cost);
    }

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}
