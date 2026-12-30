using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Trompo (spec docs/naves-12-choques.md, 5; pruebas 3, 9 a 13 y 23 de 14)
public class SpinTests
{
    private const float Dt = 1f / 60f;
    private const float Deg = MathF.PI / 180f;
    private const float Kmh = 1f / 3.6f;
    private const float Barrier = 20f;
    private static readonly CrashSettings Crash = CrashSettings.Default;
    private static readonly TrackFrame Frame = new(Enumerable.Range(0, 800).Select(i => new Vector3(0f, 0f, -5f * i))
        .Concat(Enumerable.Range(0, 800).Select(i => new Vector3(1000f, 0f, -4000f + 5f * i))).ToArray());

    public static TheoryData<string> Ships => new() { "vector", "blade", "hammer" };

    private static ShipDefinition Ship(string name) => name switch
    {
        "vector" => VectorShip.Definition,
        "blade" => BladeShip.Definition,
        _ => HammerShip.Definition
    };

    // Un golpe de otra nave en la cola que gira el morro a side (+1 izquierda)
    private static CrashImpulse Tail(float side, float kmh, ImpactLevel level = ImpactLevel.Strong) =>
        new(new Vector2(-side * 2f, -3f), new Vector2(side * kmh * Kmh * 0.75f, 0f), kmh * Kmh, level, 0f);

    private sealed class Run
    {
        public readonly ShipDefinition Ship;
        public readonly ShipPhysics Physics = new();
        public ShipPhysicsSettings Settings = ShipPhysicsSettings.Default;
        public Vector3 Position;

        public Run(string name, float speed = 70f, float barrier = 500f, float lateral = 0f, float yaw = 0f)
        {
            Ship = SpinTests.Ship(name);
            Settings.Boost.InitialCharges = 2;
            Physics.SetTrack(Frame, barrier);
            Position = Frame.At(1500f).PointAt(lateral, 0f) + Vector3.UnitY * Settings.Vertical.Hover;
            Physics.Place(Position, yaw, speed, Settings.Boost);
        }

        public SpinState Spin => Physics.Spin;
        public ShipDynamics D => Physics.Dynamics;

        public void Step(ShipInput input = default, bool boost = false, bool canDrive = true) => Physics.Move(ref Position, input, boost, canDrive,
            Ship.Technical, Ship.Visual.CollisionHalfWidth, Settings, Dt, Ship.Visual.CollisionShape);

        // Del golpe al final del trompo: s que dura y grados que gira
        public (float Seconds, float Turned) Finish(ShipInput input = default)
        {
            float start = D.Yaw;
            int steps = 0;
            do
                Step(input);
            while (Spin.Spinning && ++steps < 60 * 20);
            return (steps * Dt, (D.Yaw - start) / Deg);
        }
    }

    private static readonly ShipInput Everything = new() { Accelerate = true, Brake = true, Drift = true };

    // 3. Un medio nunca acaba en trompo, ni varios juntos
    [Fact]
    public void A_medium_never_spins()
    {
        var spin = new SpinState();
        for (int i = 0; i < 20; i++)
        {
            spin.Hit(Tail(1f, 400f, ImpactLevel.Medium), Crash);
            spin.Hit(Tail(1f, 400f, ImpactLevel.Medium), Crash);
            spin.Begin(Crash);
            Assert.False(spin.Spinning);
            Assert.InRange(spin.Rate, 3f, 3.1f);
        }
        Assert.Equal(0, spin.Spins);
        Assert.Equal(20, spin.Hits);
    }

    // Un fuerte, solo si tras sumar gira a más de 3 rad/s
    [Fact]
    public void A_strong_hit_spins_only_above_three()
    {
        var spin = new SpinState();
        spin.Hit(new CrashImpulse(new Vector2(0f, 1f), new Vector2(-10f, 0f), 100f * Kmh, ImpactLevel.Strong, 0f), Crash);
        spin.Begin(Crash);
        Assert.False(spin.Spinning);
        Assert.Equal(0.12f, spin.Grip);

        // El giro que llevaba cuenta
        spin.Hit(new CrashImpulse(new Vector2(0f, -3f), new Vector2(5f, 0f), 60f * Kmh, ImpactLevel.Medium, 0f), Crash);
        spin.Begin(Crash);
        float carried = spin.Rate * 0.3f;
        Assert.True(carried > 0.1f);
        var hit = new CrashImpulse(new Vector2(0f, -3f), new Vector2(5.8f, 0f), 100f * Kmh, ImpactLevel.Strong, 0f);
        Assert.InRange(CrashSpin.Turn(hit, Crash), 2.8f, 3f);
        spin.Hit(hit, Crash);
        spin.Begin(Crash);
        Assert.True(spin.Rate > 3f);
        Assert.True(spin.Spinning);
        Assert.Equal(0f, spin.Grip);
        Assert.Equal(1, spin.Spins);
    }

    // En pleno trompo queda el 60 % del giro que llevaba; un medio no lo corta y sigue siendo el mismo trompo
    [Fact]
    public void A_hit_during_the_spin_keeps_60_percent()
    {
        var spin = new SpinState();
        spin.Hit(Tail(1f, 180f), Crash);
        spin.Begin(Crash);
        float before = spin.Rate;
        CrashImpulse against = Tail(-1f, 100f);
        spin.Hit(against, Crash);
        spin.Begin(Crash);
        Assert.Equal(before * 0.6f + CrashSpin.Turn(against, Crash), spin.Rate, 4);

        spin.Reset();
        spin.Hit(Tail(1f, 180f), Crash);
        spin.Begin(Crash);
        spin.Hit(Tail(-1f, 40f, ImpactLevel.Medium), Crash);
        spin.Begin(Crash);
        Assert.True(spin.Spinning);
        Assert.Equal(2, spin.Spins);
        Assert.Equal(0f, spin.Grip);
    }

    // 9. Todo trompo acaba en menos de 4 s, por un golpe en la cola y contra el muro, con y sin alargarlo
    [Theory]
    [MemberData(nameof(Ships))]
    public void Every_spin_ends_in_less_than_4_seconds(string name)
    {
        int walls = 0;
        foreach (float side in new[] { 1f, -1f })
            foreach (float kmh in new[] { 90f, 114f, 150f, 180f, 200f, CrashSettings.DefaultWreckSpeed - 1f })   // desde el umbral es un siniestro (WreckTests)
                foreach (int steer in new[] { -1, 0, 1 })
                {
                    ShipInput input = Everything with { SteerLeft = steer > 0, SteerRight = steer < 0 };
                    var run = new Run(name, 80f, Barrier);
                    run.Physics.Hit(Tail(side, kmh));
                    (float seconds, float turned) = run.Finish(input);
                    Assert.Equal(1, run.Spin.Spins);
                    Assert.True(seconds is > 0.3f and < 4f, $"{name}: {kmh} km/h, side {side}, steer {steer}: {seconds:0.00} s");
                    Assert.True(side * turned > 60f, $"{name}: {kmh} km/h, side {side}, steer {steer}: {turned:0} deg");

                    // Contra el muro, con el morro a varios ángulos
                    foreach (float angle in new[] { -15f, 0f, 10f, 20f, 30f })
                    {
                        float reach = HullReach.Reach(run.Ship.Visual.CollisionShape, MathF.Cos(angle * Deg), side * MathF.Sin(angle * Deg), side, out _);
                        var wall = new Run(name, 0f, Barrier, side * (Barrier - reach - 0.05f), -side * angle * Deg);
                        wall.D.SetVelocity(new Vector2(side * kmh * Kmh, -70f));
                        wall.Step();   // el golpe
                        wall.D.SetVelocity(wall.D.Velocity);
                        if (!wall.Physics.LastBarrierTouch.IsNewImpact)
                            continue;
                        (seconds, _) = wall.Finish(input);
                        Assert.True(seconds < 4f, $"{name}: wall at {kmh} km/h, {angle} deg, steer {steer}: {seconds:0.00} s");
                        walls += wall.Spin.Spins;
                    }
                }
        Assert.True(walls > 20, $"{name}: {walls}");
    }

    // A y D lo paran antes o lo alargan
    [Fact]
    public void Steering_shortens_or_lengthens_the_spin()
    {
        float[] turned = new[] { -1, 0, 1 }.Select(steer =>
        {
            var run = new Run("vector");
            run.Physics.Hit(Tail(1f, 120f));
            return run.Finish(new ShipInput { SteerLeft = steer > 0, SteerRight = steer < 0 }).Turned;
        }).ToArray();
        Assert.True(turned[0] < turned[1] - 20f && turned[1] < turned[2] - 20f, string.Join(" ", turned));
    }

    // Conserva la dirección y pierde entre 10 y 19 m/s por segundo, según vaya de lado; el agarre vuelve desde 0,05
    [Fact]
    public void It_keeps_its_direction_and_loses_speed_by_how_sideways_it_goes()
    {
        var run = new Run("blade");
        run.Physics.Hit(Tail(1f, 120f));
        run.Step(Everything);
        while (run.Spin.Spinning)
        {
            Vector2 before = run.D.Velocity;
            run.Step(Everything);
            Vector2 after = run.D.Velocity;
            Assert.True(Vector2.Dot(Vector2.Normalize(before), Vector2.Normalize(after)) > 0.99999f);
            float side = MathF.Abs(Vector2.Dot(Vector2.Normalize(before), run.D.Right));
            Assert.Equal((10f + 9f * side) * Dt, before.Length() - after.Length(), 0.001f);
            Assert.Equal(MathF.Max(0f, Vector2.Dot(after, run.D.Forward)), run.D.Speed, 0.001f);
            Assert.False(run.D.Drifting);
            Assert.True(run.Physics.Recovery.IsActive);
            Assert.Equal(run.Settings.RecoveryControl, run.Physics.Recovery.Factor);
            Assert.Equal(0f, run.Physics.MotorAcceleration);
        }
        Assert.Equal(0.05f, run.Spin.Grip);
        Assert.Equal(0f, run.Spin.Rate);
        Assert.True(run.Spin.Loose);
        // La corrección, 1 s más
        for (int i = 0; i < 58; i++)
            run.Step();
        Assert.True(run.Physics.Recovery.IsActive);
        for (int i = 0; i < 4; i++)
            run.Step();
        Assert.False(run.Physics.Recovery.IsActive);
    }

    // En el aire se frena al 30 %, pierde 1,5 m/s² y no termina
    [Fact]
    public void In_the_air_it_does_not_end()
    {
        var spin = new SpinState();
        var dynamics = new ShipDynamics();
        dynamics.Reset(0f, 70f);
        spin.Hit(Tail(1f, 120f), Crash);
        spin.Begin(Crash);
        float rate = spin.Rate;
        dynamics.StepSpin(spin.TurnSpinning(0f, false, true, Crash, Dt), true, Crash, Dt);
        Assert.Equal(rate - (3.2f + 0.5f * rate) * 0.3f * Dt, spin.Rate, 4);
        Assert.Equal(70f - 1.5f * Dt, dynamics.RealSpeed, 3);
        rate = spin.Rate;
        spin.TurnSpinning(-1f, false, true, Crash, Dt);
        Assert.Equal(rate - ((3.2f + 0.5f * rate) * 0.3f + 2.4f * 0.3f) * Dt, spin.Rate, 4);
        for (int i = 0; i < 1200; i++)
        {
            spin.TurnSpinning(0f, false, true, Crash, Dt);
            Assert.True(spin.Rate >= 0f);
        }
        Assert.True(spin.Spinning);
        spin.TurnSpinning(0f, false, false, Crash, Dt);
        Assert.False(spin.Spinning);
    }

    // Tocando el muro gira menos, raspa 30 km/h por segundo sin pagar la entrada y nada le mueve el morro
    [Fact]
    public void Along_the_wall_it_scrapes_and_nothing_else_turns_it()
    {
        // Pegada al muro derecho y girando
        var run = new Run("vector", 0f, Barrier, 0f);
        var free = new Run("vector", 0f);
        foreach (Run r in new[] { run, free })
        {
            r.Physics.Hit(Tail(1f, 120f));
            r.D.SetVelocity(new Vector2(0f, -60f));
        }
        run.Position.X = Barrier - 2f;
        run.Step(Everything);   // la coloca en el muro
        free.Step(Everything);
        Assert.True(run.Physics.LastBarrierTouch.Contact);
        bool touched = true;
        for (int i = 0; i < 20 && run.Spin.Spinning; i++)
        {
            float rate = run.Spin.Rate, yaw = run.D.Yaw, along = -run.D.Velocity.Y;
            run.D.SetVelocity(new Vector2(7f, -along));   // empujada contra el muro
            float speed = run.D.RealSpeed;
            float expected = (rate - (3.2f + 0.5f * rate) * Dt) * (touched ? MathF.Exp(-1.2f * Dt) : 1f);
            run.Step(Everything);
            Assert.Equal(expected, run.Spin.Rate, 4);
            Assert.Equal(yaw + expected * Dt, run.D.Yaw, 4);
            float side = MathF.Abs(Vector2.Dot(Vector2.Normalize(new Vector2(7f, -along)), run.D.Right));
            Assert.Equal(along * (1f - (10f + 9f * side) * Dt / speed) - 30f * Kmh * Dt, -run.D.Velocity.Y, 0.01f);
            touched = run.Physics.LastBarrierTouch.Contact;
            Assert.True(touched);
        }
    }

    // 10. Acaba mirando hacia atrás y con gas: siempre finita y a los 2 s va hacia donde mira el morro
    [Theory]
    [MemberData(nameof(Ships))]
    public void Ending_backwards_it_leaves_where_the_nose_points(string name)
    {
        int backwards = 0;
        foreach (float side in new[] { 1f, -1f })
            for (float kmh = 90f; kmh <= 180f; kmh += 5f)
                foreach (float speed in new[] { 30f, 50f, 80f })
                {
                    var run = new Run(name, speed);
                    run.Physics.Hit(Tail(side, kmh));
                    run.Finish(new ShipInput { Accelerate = true });
                    Vector2 left = run.D.Velocity;
                    if (Vector2.Dot(left, run.D.Forward) >= 0f)
                        continue;
                    backwards++;
                    for (int i = 0; i < 120; i++)
                    {
                        run.Step(new ShipInput { Accelerate = true });
                        Assert.True(float.IsFinite(run.D.RealSpeed) && run.D.RealSpeed <= run.Ship.Technical.MaxSpeed);
                    }
                    float cos = Vector2.Dot(Vector2.Normalize(run.D.Velocity), run.D.Forward);
                    Assert.True(cos > 0.9f, $"{name}: {kmh} km/h at {speed} m/s: {cos:0.00}, {run.D.RealSpeed:0.0} m/s, left with {left.Length():0.0}");
                }
        Assert.True(backwards > 5, $"{backwards}");
    }

    // 11. El rumbo final es el que deja el giro, también con gas y sin nadie al timón, 2 s después
    [Fact]
    public void Nothing_straightens_the_ship_at_the_end()
    {
        foreach (float kmh in new[] { 90f, 130f, 180f })
        {
            var run = new Run("hammer");
            run.Physics.Hit(Tail(1f, kmh));
            float turned = 0f;
            do
            {
                run.Step(Everything);
                turned += run.Spin.Spinning ? run.Spin.Rate * Dt : 0f;
            } while (run.Spin.Spinning);
            Assert.Equal(turned, run.D.Yaw, 0.03f);   // falta el último paso, de menos de 1,1 rad/s
            float yaw = run.D.Yaw;
            for (int i = 0; i < 120; i++)
                run.Step(new ShipInput { Accelerate = true });
            Assert.Equal(yaw, run.D.Yaw);
        }
    }

    // 12. El trompo corta el boost; cruzarse, no
    [Fact]
    public void A_spin_cuts_the_boost_and_a_crossing_does_not()
    {
        foreach (bool spin in new[] { true, false })
        {
            var run = new Run("vector");
            run.Step(new ShipInput { Accelerate = true }, boost: true);
            Assert.True(run.Physics.Boost.IsImpulseActive);
            int charges = run.Physics.Boost.Charges;
            run.Physics.Hit(Tail(1f, spin ? 120f : 70f, spin ? ImpactLevel.Strong : ImpactLevel.Medium));
            run.Step(new ShipInput { Accelerate = true });
            Assert.Equal(spin, run.Spin.Spinning);
            Assert.Equal(!spin, run.Physics.Boost.IsImpulseActive);
            Assert.Equal(charges, run.Physics.Boost.Charges);
            if (spin)
                Assert.Equal(BoostEnd.Stopped, run.Physics.Boost.LastImpulseEnd);
        }
    }

    // Pulsarlo en trompo no gasta la carga, tampoco en el paso en que empieza, y la recarga sigue
    [Fact]
    public void The_boost_is_not_spent_during_a_spin()
    {
        var run = new Run("vector");
        run.Step(boost: false);
        int charges = run.Physics.Boost.Charges;
        Assert.True(charges > 0);
        run.Physics.Hit(Tail(1f, 120f));
        float recharge = run.Physics.Boost.RechargeProgress;
        int steps = 0;
        do
        {
            run.Step(new ShipInput { Accelerate = true }, boost: true);
            steps++;
            Assert.False(run.Physics.Boost.IsImpulseActive);
        } while (run.Spin.Spinning);
        Assert.Equal(charges, run.Physics.Boost.Charges);
        Assert.Equal(recharge + steps * Dt, run.Physics.Boost.RechargeProgress, 0.01f);
        run.Step(new ShipInput { Accelerate = true }, boost: true);
        Assert.Equal(charges - 1, run.Physics.Boost.Charges);
    }

    // 13. Con gas a fondo, el motor es siempre la velocidad real hacia el morro: el gas no da nada
    [Fact]
    public void The_throttle_gives_nothing_during_a_spin()
    {
        var gas = new Run("vector");
        var free = new Run("vector");
        foreach (Run run in new[] { gas, free })
            run.Physics.Hit(Tail(-1f, 150f));
        do
        {
            float before = gas.D.RealSpeed;
            gas.Step(new ShipInput { Accelerate = true, Drift = true, SteerLeft = false });
            free.Step();
            Assert.Equal(free.D.Speed, gas.D.Speed);
            Assert.Equal(free.D.Velocity, gas.D.Velocity);
            Assert.Equal(free.D.Yaw, gas.D.Yaw);
            Assert.True(gas.D.RealSpeed < before && gas.D.Speed <= gas.D.RealSpeed + 1e-3f);
        } while (gas.Spin.Spinning);
    }

    // Las órdenes que ven las toberas y el sonido ya van sin gas en el primer paso del trompo
    [Fact]
    public void The_orders_are_released_from_the_first_step()
    {
        var run = new Run("vector");
        run.Step();
        run.Physics.Hit(Tail(1f, 120f));
        Assert.False(run.Spin.Spinning);
        run.Physics.TakeHits();
        float rate = run.Spin.Rate;
        ShipInput all = Everything with { SteerLeft = true };
        Assert.Equal(new ShipInput { SteerLeft = true }, run.Spin.Filter(all));
        run.Step(all);   // no los vuelve a aplicar
        Assert.True(run.Spin.Rate < rate);
        run.Spin.Reset();
        Assert.Equal(all, run.Spin.Filter(all));
    }

    // En trompo no se tumba por el giro ni da latigazos; sí se levanta el lado hacia el que resbala, también para el fantasma
    [Fact]
    public void The_hull_only_leans_because_it_slides()
    {
        var run = new Run("vector");
        RideSettings calm = RideSettings.Default with { Life = 0f };
        var ride = new RideMotion(run.Ship.Visual.Ride, run.Ship.Visual.RideExtremes, 0);
        run.Physics.Hit(Tail(1f, 180f));
        float slideRoll = 0f;
        do
        {
            int order = run.D.RealSpeed % 10f > 5f ? 1 : -1;
            run.Step(new ShipInput { SteerLeft = order > 0, SteerRight = order < 0 });
            if (!run.Spin.Spinning)
                break;
            RideInput input = RideInput.From(run.Physics, order, 110f, run.Position.Y, 3f, Track.ShipHover, 25f);
            Assert.Equal(0f, input.Order);
            Assert.Equal(Vector2.Dot(run.D.Velocity, run.D.Right), input.Slide, 0.001f);
            ride.Update(input, calm, Dt);
            slideRoll = MathF.Max(slideRoll, MathF.Abs(ride.Pose.Roll));
            Assert.Equal(ride.Pose.Roll, ride.SteadyRoll, 4);
            Assert.InRange(ride.CabinPose.Roll / Deg, -0.5f, 0.5f);
        } while (run.Spin.Spinning);
        Assert.Equal(0, ride.Whips);
        Assert.InRange(slideRoll / Deg, 5f, 13.5f);
    }

    // 23. Sin que pase tiempo no cambia nada; colocarla o apagar CRASH a mitad la deja limpia
    [Fact]
    public void No_time_changes_nothing_and_placing_or_crash_off_cleans_it()
    {
        foreach (bool place in new[] { true, false })
        {
            var run = new Run("blade");
            run.Physics.Hit(Tail(1f, 150f));
            for (int i = 0; i < 20; i++)
                run.Step();
            Assert.True(run.Spin.Spinning);
            (float, float, Vector2, float, Vector3) State() => (run.D.Yaw, run.D.Steer, run.D.Velocity, run.Spin.Rate, run.Position);
            var before = State();
            run.Physics.Move(ref run.Position, Everything, true, true, run.Ship.Technical, 3f, run.Settings, 0f, run.Ship.Visual.CollisionShape);
            Assert.Equal(before, State());
            Assert.True(run.Spin.Spinning);

            if (place)
                run.Physics.Place(run.Position, 0f, 0f, run.Settings.Boost);
            else
                run.Physics.UseCrash = false;
            Assert.False(run.Spin.Spinning || run.Spin.Loose);
            Assert.Equal((0f, 1f), (run.Spin.Rate, run.Spin.Grip));
            float yaw = run.D.Yaw;
            run.Step();
            Assert.Equal(yaw, run.D.Yaw);
        }
    }

    // Al acabar la carrera en pleno trompo sigue girando y acaba igual
    [Fact]
    public void A_spin_goes_on_after_the_race_ends()
    {
        var run = new Run("vector");
        run.Physics.Hit(Tail(1f, 150f));
        run.Step();
        int steps = 0;
        while (run.Spin.Spinning && steps < 240)
        {
            run.Step(Everything, true, canDrive: false);
            steps++;
        }
        Assert.InRange(steps, 30, 200);
        for (int i = 0; i < 600; i++)
            run.Step(default, false, canDrive: false);
        Assert.InRange(run.D.RealSpeed, 0f, 0.1f);
    }

    // Muro y otra nave en el mismo paso: un solo trompo, y aplicarlos antes (TakeHits) no los repite en el paso
    [Fact]
    public void Two_hits_in_the_same_step_start_one_spin_applied_once()
    {
        var run = new Run("vector");
        var twin = new Run("vector");
        foreach (Run r in new[] { run, twin })
        {
            r.Step();
            r.Physics.Hit(Tail(1f, 50f, ImpactLevel.Medium));
            r.Physics.Hit(Tail(1f, 130f));
        }
        run.Physics.TakeHits();
        run.Step();
        twin.Step();
        Assert.Equal(1, run.Spin.Spins);
        Assert.Equal(1, run.Spin.Hits);
        Assert.Equal(twin.Spin.Rate, run.Spin.Rate);
        Assert.Equal(twin.D.Yaw, run.D.Yaw);
        Assert.Equal(twin.D.Velocity, run.D.Velocity);
    }

    // F3: el mismo camino que un golpe, hacia los dos lados
    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void The_debug_key_starts_a_spin(float side)
    {
        var run = new Run("hammer");
        run.Physics.Hit(CrashSpin.Forced(side));
        (float seconds, float turned) = run.Finish();
        Assert.Equal(1, run.Spin.Spins);
        Assert.InRange(side * turned, 90f, 360f);
        Assert.InRange(seconds, 0.6f, 2.1f);
    }
}
