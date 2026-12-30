using System;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Choques que giran la nave (spec docs/naves-12-choques.md, 14: giro, muro y resto), con CRASH encendido salvo donde se dice
public class CrashTests
{
    private const float Dt = 1f / 60f;
    private const float Deg = MathF.PI / 180f;
    private const float Kmh = 1f / 3.6f;
    private const float Barrier = 20f;
    private static readonly ShipPhysicsSettings Settings = ShipPhysicsSettings.Default;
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

    private static CrashImpulse Impulse(float x, float f, float fx, float ff, ImpactLevel level = ImpactLevel.Medium, float kmh = 60f, float front = 0f) =>
        new(new Vector2(x, f), new Vector2(fx, ff), kmh * Kmh, level, front);

    private static float Angle(float yaw) => MathF.IEEERemainder(yaw, 2f * MathF.PI) / Deg;

    // Una nave junto al muro de un lado (+1 derecha), con el morro a angle grados contra él
    private sealed class Run
    {
        public readonly ShipDefinition Ship;
        public readonly ShipPhysics Physics = new();
        public Vector3 Position;
        private readonly float _side;

        public Run(string name, float angle, float side = 1f, float gap = 0f, bool crash = true)
        {
            Ship = CrashTests.Ship(name);
            _side = side;
            Physics.UseCrash = crash;
            Physics.SetTrack(Frame, Barrier);
            float reach = HullReach.Reach(Ship.Visual.CollisionShape, MathF.Cos(angle * Deg), side * MathF.Sin(angle * Deg), side, out _);
            Position = Frame.At(1500f).PointAt(side * (Barrier - reach - gap), 0f) + Vector3.UnitY * Settings.Vertical.Hover;
            Physics.Place(Position, -side * angle * Deg, 0f, Settings.Boost);
        }

        // along, a lo largo de la pista; outward, contra el muro (m/s)
        public void SetVelocity(float along, float outward) => Physics.Dynamics.SetVelocity(new Vector2(_side * outward, -along));
        public float Outward => _side * Physics.Dynamics.Velocity.X;
        public float Along => -Physics.Dynamics.Velocity.Y;
        public float Yaw => Physics.Dynamics.Yaw;

        // Solo la barrera, con la nave ya donde está
        public void Touch(float dt = Dt) => Physics.AfterMove(ref Position, Physics.Dynamics.Velocity, false,
            Ship.Visual.CollisionHalfWidth, Settings, dt, Ship.Visual.CollisionShape);

        public void Step(ShipInput input = default) => Physics.Move(ref Position, input, false, true, Ship.Technical,
            Ship.Visual.CollisionHalfWidth, Settings, Dt, Ship.Visual.CollisionShape);
    }

    // ---- Giro

    // 1. Detrás a la derecha, empujando a la izquierda: morro a la derecha. Delante, a la izquierda. Por el centro, nada
    [Fact]
    public void A_hit_turns_the_ship_by_where_it_lands()
    {
        Assert.True(CrashSpin.Turn(Impulse(2.5f, -3f, -10f, 0f), Crash) < -1f);
        Assert.True(CrashSpin.Turn(Impulse(2.5f, 3f, -10f, 0f), Crash) > 1f);
        Assert.InRange(CrashSpin.Turn(Impulse(2f, 3f, -8f, -12f), Crash), -0.05f, 0.05f);
        Assert.InRange(CrashSpin.Turn(Impulse(2.5f, 0f, -20f, 0f), Crash), -0.05f, 0.05f);
        // De frente del todo contra el muro no gira
        Assert.Equal(0f, CrashSpin.Turn(Impulse(2.5f, 3f, -10f, 0f, front: 1f), Crash));
    }

    // 2. El golpe reflejado da el giro contrario
    [Fact]
    public void The_mirrored_hit_gives_the_opposite_turn()
    {
        float most = 0f;
        foreach (string name in new[] { "vector", "blade", "hammer" })
            for (int angle = -20; angle <= 60; angle += 5)
                foreach (float kmh in new[] { 60f, 114f })
                {
                    float[] rate = new float[2];
                    for (int i = 0; i < 2; i++)
                    {
                        var run = new Run(name, angle, i == 0 ? 1f : -1f, -0.02f);
                        run.SetVelocity(70f, kmh * Kmh);
                        run.Touch();
                        Assert.True(run.Physics.LastBarrierTouch.IsNewImpact);
                        run.Physics.Spin.Begin(Crash);
                        rate[i] = run.Physics.Spin.Rate;
                    }
                    Assert.True(MathF.Abs(rate[0] + rate[1]) < 0.01f, $"{name}: {angle} deg, {kmh} km/h: {rate[0]:0.00} and {rate[1]:0.00}");
                    most = MathF.Max(most, MathF.Abs(rate[0]));
                }
        Assert.True(most > 3f);
    }

    // 3. Ningún medio pasa de su tope, ni con otro giro ya en marcha
    [Fact]
    public void A_medium_never_turns_more_than_its_cap()
    {
        var spin = new SpinState();
        for (int i = 0; i < 20; i++)
        {
            spin.Hit(Impulse(4f, 6f, -40f, 0f, kmh: 89f), Crash);
            spin.Hit(Impulse(4f, 6f, -40f, 0f, kmh: 89f), Crash);
            spin.Begin(Crash);
            Assert.InRange(spin.Rate, 3f, 3.1f);
        }
        Assert.Equal(6.8f, CrashSpin.Cap(Impulse(0f, 0f, 0f, 0f, ImpactLevel.Strong, 90f), Crash), 3);
        Assert.Equal(8f, CrashSpin.Cap(Impulse(0f, 0f, 0f, 0f, ImpactLevel.Strong, 135f), Crash), 3);
        Assert.Equal(9.2f, CrashSpin.Cap(Impulse(0f, 0f, 0f, 0f, ImpactLevel.Strong, 300f), Crash), 3);
    }

    // 4. El giro del golpe mueve el morro y no la velocidad real
    [Fact]
    public void The_turn_does_not_change_the_real_velocity()
    {
        var dynamics = new ShipDynamics();
        dynamics.Reset(0.3f, 70f);
        Vector2 before = dynamics.Velocity;
        var spin = new SpinState();
        spin.Hit(Impulse(2.5f, 4f, -30f, 0f, ImpactLevel.Strong, 150f), Crash);
        spin.Begin(Crash);
        for (int i = 0; i < 120; i++)
            dynamics.TurnBy(spin.Turn(0f, Crash, Dt));
        Assert.InRange(Vector2.Distance(before, dynamics.Velocity), 0f, 0.01f);
        Assert.InRange((dynamics.Yaw - 0.3f) / Deg, 80f, 120f);
        Assert.Equal(0f, spin.Rate);
    }

    // 5. Girando en contra, se cruza menos
    [Theory]
    [MemberData(nameof(Ships))]
    public void Countersteering_crosses_the_ship_less(string name)
    {
        float Most(int steer)
        {
            var run = new Run(name, 0f, gap: 15f);
            run.Physics.Dynamics.Reset(0f, 70f);
            run.Touch();
            run.Physics.Hit(Impulse(2.5f, 3f, -15f, 0f));
            float most = 0f;
            for (int i = 0; i < 40; i++)
            {
                run.Step(new ShipInput { Accelerate = true, SteerRight = steer < 0 });
                most = MathF.Max(most, Angle(run.Yaw));
            }
            return most;
        }
        float free = Most(0), counter = Most(-1);
        Assert.InRange(free, 15f, 42f);
        Assert.True(counter < free * 0.7f, $"{name}: {counter:0.0} against {free:0.0}");
    }

    // Varios golpes en el mismo paso: en cualquier orden, lo mismo; el giro que llevaba cuenta una vez, y queda el menor agarre
    [Fact]
    public void Several_hits_in_a_step_count_once_in_any_order()
    {
        CrashImpulse wall = Impulse(2.5f, 2f, -6f, 0f);
        CrashImpulse ship = Impulse(-2.5f, 3f, 9f, -4f, ImpactLevel.Strong, 100f);
        SpinState Apply(CrashImpulse a, CrashImpulse b)
        {
            var spin = new SpinState();
            spin.Hit(Impulse(2.5f, 3f, -10f, 0f), Crash);
            spin.Begin(Crash);
            spin.Hit(a, Crash);
            spin.Hit(b, Crash);
            spin.Begin(Crash);
            return spin;
        }
        SpinState one = Apply(wall, ship), other = Apply(ship, wall);
        float first = CrashSpin.Turn(Impulse(2.5f, 3f, -10f, 0f), Crash);
        Assert.Equal(first * 0.3f + CrashSpin.Turn(wall, Crash) + CrashSpin.Turn(ship, Crash), one.Rate, 4);
        Assert.Equal(one.Rate, other.Rate, 5);
        Assert.Equal(0.12f, one.Grip);
        Assert.Equal(0.12f, other.Grip);

        // Sin golpes nuevos no se vuelve a aplicar
        one.Begin(Crash);
        Assert.Equal(other.Rate, one.Rate, 5);
    }

    // Dos naves: cada una gira según dónde le dan, con el rozamiento contrario, y el golpe se nota en el paso siguiente
    [Fact]
    public void A_hit_between_ships_turns_both()
    {
        // b va a la derecha de a, por delante, y se le echa encima: a recibe delante a la derecha y b, detrás a la izquierda
        var a = new Fake(0, Vector3.UnitY * 2f, new Vector2(0f, -60f));
        var b = new Fake(1, new Vector3(3.2f, 2f, -4f), new Vector2(-25f, -60f));
        var solver = new ShipContactSolver();
        float energy = a.Physics.Dynamics.Velocity.X + b.Physics.Dynamics.Velocity.X;
        solver.Solve(new IContactShip[] { a, b }, Dt);
        Assert.True(solver.Events[0].IsNewImpact);
        Assert.Equal(0f, a.Physics.Dynamics.Yaw);
        foreach (Fake ship in new[] { a, b })
            ship.Physics.BeginStep(default, false, true, VectorShip.Definition.Technical, Settings, Dt);
        Assert.True(a.Physics.Spin.Rate > 0.5f, $"{a.Physics.Spin.Rate}");
        Assert.True(b.Physics.Spin.Rate > 0.5f, $"{b.Physics.Spin.Rate}");
        Assert.True(a.Physics.Spin.Grip < 1f && b.Physics.Spin.Grip < 1f);

        // El rozamiento va contra la velocidad relativa, y el de una es el de la otra al revés
        ShipDynamics d = a.Physics.Dynamics;
        d.Reset(0f, 60f);
        CrashImpulse hitA = ContactResponse.Impulse(d, Vector2.Zero, new Vector2(0f, -40f), new Vector2(2f, 0f), new Vector2(1f, 0f), new Vector2(-10f, 0f), 15f, ImpactLevel.Medium, Crash);
        Assert.Equal(-10f, hitA.Force.X, 3);
        Assert.Equal(-1.8f, hitA.Force.Y, 3);
        Assert.Equal(new Vector2(2f, 0f), hitA.Point);
    }

    private sealed class Fake : IContactShip
    {
        private Vector3 _position;

        public Fake(int id, Vector3 position, Vector2 velocity)
        {
            Id = id;
            _position = PreviousPosition = position;
            Physics.Place(position, 0f, 60f, Settings.Boost);
            Physics.AfterMove(ref _position, velocity, false, Shape.HalfWidth, Settings, Dt, ContactHull);
        }

        public int Id { get; }
        public ShipShape Shape => ShipShape.From(VectorShip.Definition.Visual);
        public HullShape ContactHull => VectorShip.Definition.Visual.CollisionShape;
        public ShipPhysics Physics { get; } = new();
        public Vector3 Position => _position;
        public Vector3 PreviousPosition { get; }
        public PassableState Passable { get; } = new();
        public bool CanCollide => true;
        public Slipstream Slipstream { get; } = new();

        public void MoveBy(Vector2 delta)
        {
            _position += new Vector3(delta.X, 0f, delta.Y);
            Physics.AfterContactMove(ref _position);
        }
    }

    // ---- Muro

    // 6. De lado a 114 km/h de choque: ningún salto del morro y rebote de 0,175
    [Theory]
    [MemberData(nameof(Ships))]
    public void A_side_hit_never_makes_the_nose_jump(string name)
    {
        foreach (float side in new[] { 1f, -1f })
            for (int angle = -20; angle <= 34; angle += 2)
                foreach (bool gas in new[] { true, false })
                {
                    var run = new Run(name, angle, side, -0.01f);
                    run.SetVelocity(75f, 114f * Kmh);
                    float last = run.Yaw;
                    run.Touch();
                    Assert.Equal(ImpactLevel.Strong, run.Physics.LastBarrierTouch.Level);
                    Assert.Equal(last, run.Yaw, 1e-5f);
                    Assert.Equal(-114f * Kmh * 0.175f, run.Outward, 0.01f);
                    Assert.Equal(75f * 0.7f, run.Along, 0.01f);
                    for (int i = 0; i < 60; i++)
                    {
                        run.Step(new ShipInput { Accelerate = gas });
                        float jump = MathF.Abs(run.Yaw - last) / Deg;
                        Assert.True(jump <= 10f, $"{name}: {angle} deg, side {side}, step {i}: {jump:0.0} deg");
                        last = run.Yaw;
                    }
                }
    }

    // Un medio de lado: rebote de 0,14 y pérdida del 12 %
    [Fact]
    public void A_medium_side_hit_barely_bounces_and_loses_12_percent()
    {
        var run = new Run("hammer", 5f, gap: -0.01f);
        run.SetVelocity(75f, 60f * Kmh);
        run.Touch();
        Assert.Equal(-60f * Kmh * 0.14f, run.Outward, 0.01f);
        Assert.Equal(75f * 0.88f, run.Along, 0.01f);
        Assert.Equal(0.3f, run.Physics.Spin.Grip);
    }

    // 7. Girando pegada al muro, con el morro a 80° y la velocidad casi paralela, no es de frente
    [Fact]
    public void Spinning_along_the_wall_is_not_a_head_on_hit()
    {
        HullShape shape = VectorShip.Definition.Visual.CollisionShape;
        float along = MathF.Cos(80f * Deg), lateral = MathF.Sin(80f * Deg);
        var input = new BarrierContactInput
        {
            Lateral = Barrier - HullReach.Reach(shape, along, lateral, 1f, out _) + 0.02f,
            Shape = shape,
            BarrierOffset = Barrier,
            VelocityAlong = 75f,
            VelocityLateral = 100f * Kmh,
            HeadingAlong = along,
            HeadingLateral = lateral,
            Crash = true,
            Grip = 0.2f
        };
        BarrierContactResult r = new BarrierCollision().Resolve(input, BarrierCollisionSettings.Default, Crash, Dt);
        Assert.True(r.IsNewImpact);
        Assert.True(r.Front < 0.1f);
        Assert.Equal(0.7f, r.SpeedScale, 3);

        // Yendo también de frente, el de siempre: rebota un 8 % y pierde el 90 %
        BarrierContactResult headOn = new BarrierCollision().Resolve(input with { VelocityAlong = 5f, VelocityLateral = 60f }, BarrierCollisionSettings.Default, Crash, Dt);
        Assert.Equal(1f, headOn.Front);
        Assert.Equal(-60f * 0.08f, headOn.VelocityLateral, 3);
        Assert.Equal(0.1f, headOn.SpeedScale, 3);
    }

    // 4.1. El enderezado al empezar un roce se reparte, y es el 30 % de siempre
    [Fact]
    public void A_graze_straightens_the_nose_little_by_little()
    {
        foreach (float side in new[] { 1f, -1f })
        {
            var run = new Run("vector", 20f, side, -0.001f);
            run.SetVelocity(30f, 4f);
            float start = run.Yaw;
            run.Touch();
            Assert.Equal(start, run.Yaw, 1e-5f);
            Assert.Equal(30f * 0.96f, run.Along, 0.01f);
            float turned = 0f, last = 0f;
            for (int i = 0; i < 60; i++)
            {
                turned += run.Physics.Spin.Turn(0f, Crash, Dt) / Deg;
                Assert.InRange(side * (turned - last), -0.001f, 1f);
                last = turned;
            }
            Assert.Equal(side * 6f, turned, 0.05f);
        }
    }

    // 4.1. Con poco agarre raspa 30 km/h por segundo, también de cola, sin la entrada; al recuperarlo es el mismo contacto
    [Theory]
    [InlineData(8f)]
    [InlineData(-8f)]
    public void With_little_grip_it_scrapes_and_never_pays_the_entry(float angle)
    {
        HullShape shape = VectorShip.Definition.Visual.CollisionShape;
        float c = MathF.Cos(angle * Deg), s = MathF.Sin(angle * Deg);
        var input = new BarrierContactInput
        {
            Lateral = Barrier - HullReach.Reach(shape, c, s, 1f, out _) + 0.01f,
            Shape = shape,
            BarrierOffset = Barrier,
            VelocityAlong = 60f,
            VelocityLateral = 2f,
            HeadingAlong = c,
            HeadingLateral = s,
            Crash = true,
            Grip = 0.3f
        };
        var collision = new BarrierCollision();
        for (int i = 0; i < 5; i++)
        {
            BarrierContactResult r = collision.Resolve(input, BarrierCollisionSettings.Default, Crash, Dt);
            Assert.Equal(60f - 30f * Kmh * Dt, r.VelocityAlong, 4);
            Assert.Equal(1f, r.SpeedScale);
            Assert.Equal(0f, r.Straighten);
            Assert.Equal(0f, r.VelocityLateral);
        }
        // Parpadea y vuelve con el agarre ya por encima de 0,5: ni entrada ni enderezado
        collision.Resolve(input with { Lateral = 0f }, BarrierCollisionSettings.Default, Crash, Dt);
        BarrierContactResult again = collision.Resolve(input with { Grip = 0.52f }, BarrierCollisionSettings.Default, Crash, Dt);
        Assert.False(again.IsStart);
        Assert.Equal(1f, again.SpeedScale);
        Assert.Equal(0f, again.Straighten);
        Assert.Equal(angle < 0f ? 0f : 20f * Kmh * Dt, again.SpeedLoss, 5);
    }

    // 3.3. Resbalando, el motor va a la velocidad real hacia el morro; lo que va hacia atrás se pierde a 42 y a 16 m/s²; ni al
    // entrar ni al salir hay saltos, tampoco viniendo de un derrape
    [Theory]
    [InlineData(true, 42f)]
    [InlineData(false, 16f)]
    public void Going_backwards_is_lost_little_by_little(bool gas, float rate)
    {
        var run = new Run("vector", 0f, gap: 16f);
        run.Physics.Dynamics.Reset(0f, 40f);
        run.Touch();
        run.Physics.Hit(Impulse(0f, 0f, -1f, 0f, ImpactLevel.Strong, 100f));
        run.Physics.Dynamics.SetVelocity(new Vector2(0f, 40f));   // hacia atrás
        float last = 40f;
        for (int i = 0; i < 60 && last > 1f; i++)
        {
            run.Step(new ShipInput { Accelerate = gas });
            Assert.Equal(0f, run.Physics.Dynamics.Speed);
            Assert.Equal(last - rate * Dt, run.Physics.Dynamics.Velocity.Y, 0.01f);
            last = run.Physics.Dynamics.Velocity.Y;
        }
    }

    // El impulso del boost empuja también yendo hacia atrás: la carga no se pierde
    [Fact]
    public void The_boost_also_pushes_while_going_backwards()
    {
        var dynamics = new ShipDynamics();
        dynamics.Reset(0f, 0f);
        dynamics.SetVelocity(new Vector2(0f, 30f));
        var tuning = VectorShip.Definition.Technical;
        dynamics.StepLoose(new ShipInput { Accelerate = true }, tuning, Settings.Drift, Dt, 1f, true, 1f, 0.5f, Crash);
        Assert.Equal(30f - 42f * Dt - 1f, dynamics.Velocity.Y, 0.001f);
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void Recovering_the_grip_has_no_jumps(string name)
    {
        for (int turned = -180; turned < 180; turned += 15)
            foreach (bool drifted in new[] { false, true })
            {
                var run = new Run(name, 0f, gap: 0f);
                run.Physics.SetTrack(Frame, 500f);
                run.Physics.Dynamics.Reset(0f, 60f);
                run.Touch();
                if (drifted)
                    for (int i = 0; i < 20; i++)
                        run.Step(new ShipInput { Accelerate = true, SteerLeft = true, Drift = true });
                run.Physics.Hit(Impulse(0f, 0f, -1f, 0f, ImpactLevel.Strong, 100f));
                run.Physics.Dynamics.EndDrift();
                run.Physics.Dynamics.TurnBy(turned * Deg);
                Vector2 last = run.Physics.Dynamics.Velocity;
                for (int i = 0; i < 180; i++)
                {
                    run.Step(new ShipInput { Accelerate = true });
                    // Con todo el agarre se pierden unos 5 a 7 m/s de lado por segundo y m/s: nada que no salga de ahí o del motor
                    float change = Vector2.Distance(last, run.Physics.Dynamics.Velocity);
                    float limit = last.Length() * run.Ship.Technical.LateralGrip * Dt + 60f * Dt;
                    Assert.True(change <= limit, $"{name}: {turned} deg, drifted {drifted}, step {i}: {change:0.00} m/s, limit {limit:0.00}");
                    last = run.Physics.Dynamics.Velocity;
                }
                Assert.False(run.Physics.Spin.Loose);
                Assert.True(Vector2.Dot(last, run.Physics.Dynamics.Forward) > 10f);
            }
    }

    // ---- El golpe de frente y su salida

    // Con front a 1, encender CRASH no cambia nada del golpe de frente ni de su salida
    [Theory]
    [MemberData(nameof(Ships))]
    public void A_full_head_on_hit_and_its_exit_are_the_same_with_crash_on_and_off(string name)
    {
        foreach (float side in new[] { 1f, -1f })
        {
            var on = new Run(name, 81f, side, 0.5f);
            var off = new Run(name, 81f, side, 0.5f, crash: false);
            foreach (Run run in new[] { on, off })
                run.Physics.Dynamics.Reset(-side * 81f * Deg, 220f * Kmh);
            int strong = 0;
            for (int i = 0; i < 300; i++)
            {
                on.Step(new ShipInput { Accelerate = true });
                off.Step(new ShipInput { Accelerate = true });
                if (on.Physics.LastBarrierTouch.IsNewImpact && on.Physics.LastBarrierTouch.Level == ImpactLevel.Strong)
                    strong++;
                string at = $"{name}: side {side}, step {i}";
                Assert.True(Vector3.Distance(off.Position, on.Position) < 0.01f, $"{at}: {Vector3.Distance(off.Position, on.Position):0.000} m");
                Assert.True(MathF.Abs(Angle(on.Yaw - off.Yaw)) < 0.05f, $"{at}: {Angle(on.Yaw - off.Yaw):0.000} deg");
                Assert.True(Vector2.Distance(off.Physics.Dynamics.Velocity, on.Physics.Dynamics.Velocity) < 0.01f, at);
                Assert.Equal(off.Physics.Dynamics.Speed, on.Physics.Dynamics.Speed, 0.01f);
                Assert.False(on.Physics.Spin.Loose, at);
            }
            Assert.True(strong >= 1);
        }
    }

    // Con front a 0 se pierde todo el agarre que toca: 0,3 en un medio y 0,12 en un fuerte
    [Theory]
    [InlineData(60f, 0.3f)]
    [InlineData(114f, 0.12f)]
    public void A_side_hit_on_the_wall_leaves_the_full_loss_of_grip(float kmh, float grip)
    {
        foreach (string name in new[] { "vector", "blade", "hammer" })
            foreach (float side in new[] { 1f, -1f })
            {
                var run = new Run(name, 5f, side, -0.01f);
                run.SetVelocity(75f, kmh * Kmh);
                run.Touch();
                Assert.Equal(grip, run.Physics.Spin.Grip, 4);
                Assert.True(run.Physics.Spin.Loose);
            }
    }

    // Tocando el muro derecho con el morro a angle grados contra él
    private static BarrierContactInput Against(float angle, float along, float outward)
    {
        HullShape shape = VectorShip.Definition.Visual.CollisionShape;
        float c = MathF.Cos(angle * Deg), s = MathF.Sin(angle * Deg);
        return new BarrierContactInput
        {
            Lateral = Barrier - HullReach.Reach(shape, c, s, 1f, out _) + 0.01f,
            Shape = shape,
            BarrierOffset = Barrier,
            VelocityAlong = along,
            VelocityLateral = outward,
            HeadingAlong = c,
            HeadingLateral = s,
            Crash = true,
            Grip = 1f
        };
    }

    // Un golpe, seconds sin tocar y un roce a 20°: lo que se reparte y el ángulo que queda en el acto (grados)
    private static (float Spread, float Nose) GrazeAfter(BarrierCollision collision, float seconds)
    {
        BarrierCollisionSettings settings = BarrierCollisionSettings.Default;
        BarrierContactInput away = Against(0f, 30f, 0f) with { Lateral = 0f };
        for (int i = 0; i < (int)MathF.Round(seconds / Dt); i++)
            collision.Resolve(away, settings, Crash, Dt);
        BarrierContactResult r = collision.Resolve(Against(20f, 30f, 2f), settings, Crash, Dt);
        Assert.True(r.IsStart);
        Assert.Equal(ImpactLevel.Graze, r.Level);
        return (MathF.Abs(r.Straighten) / Deg, MathF.Asin(r.HeadingLateral) / Deg);
    }

    private static BarrierCollision After(float noseAngle, float along, float outward)
    {
        var collision = new BarrierCollision();
        BarrierContactResult r = collision.Resolve(Against(noseAngle, along, outward), BarrierCollisionSettings.Default, Crash, Dt);
        Assert.True(r.IsNewImpact);
        return collision;
    }

    // Saliendo de un golpe de frente, el roce endereza de una vez en la proporción front; pasados 2 s, tras un golpe de lado o
    // tras Reset, se reparte entero
    [Fact]
    public void The_head_on_exit_straightens_at_once_only_for_two_seconds()
    {
        var (spread, nose) = GrazeAfter(After(81f, 6f, 40f), 0.5f);
        Assert.Equal(0f, spread, 3);
        Assert.Equal(14f, nose, 2);

        // front 0,5: la mitad del 30 % de una vez y la otra mitad repartida
        (spread, nose) = GrazeAfter(After(52.5f, 20f, 40f), 0.5f);
        Assert.Equal(3f, spread, 2);
        Assert.Equal(17f, nose, 2);

        (spread, nose) = GrazeAfter(After(81f, 6f, 40f), 2.1f);
        Assert.Equal(6f, spread, 2);
        Assert.Equal(20f, nose, 2);

        // Un golpe de lado después del de frente
        BarrierCollision collision = After(81f, 6f, 40f);
        for (int i = 0; i < 40; i++)
            collision.Resolve(Against(0f, 30f, 0f) with { Lateral = 0f }, BarrierCollisionSettings.Default, Crash, Dt);
        Assert.True(collision.Resolve(Against(5f, 60f, 20f), BarrierCollisionSettings.Default, Crash, Dt).IsNewImpact);
        (spread, nose) = GrazeAfter(collision, 0.5f);
        Assert.Equal(6f, spread, 2);
        Assert.Equal(20f, nose, 2);

        collision = After(81f, 6f, 40f);
        collision.Reset();
        (spread, nose) = GrazeAfter(collision, 0f);
        Assert.Equal(6f, spread, 2);
        Assert.Equal(20f, nose, 2);
    }

    // ---- Casco

    private static RideInput Ride(float slide = 0f, float steer = 0f) => new()
    {
        Speed = 60f, TopSpeed = 110f, WallGap = 1000f, Height = Track.ShipHover, Slide = slide, Steer = steer, Order = steer
    };

    // 8. El lado golpeado se levanta, el morro baja si el golpe frena y la nave salta; resbalando se levanta el lado al que va
    [Fact]
    public void The_hull_shows_the_weight_of_the_hit()
    {
        HullKick kick = HullKick.From(Impulse(2.5f, 1f, -10f, -20f));
        Assert.InRange(Vector3.Distance(new Vector3(1.8f, -1.8f, 1.7f), new Vector3(kick.Rise, kick.Pitch, kick.Roll)), 0f, 1e-4f);
        kick = HullKick.From(Impulse(2.5f, 1f, 100f, 100f, ImpactLevel.Strong));
        Assert.InRange(Vector3.Distance(new Vector3(3.6f, 2.6f, -4.6f), new Vector3(kick.Rise, kick.Pitch, kick.Roll)), 0f, 1e-4f);

        var calm = RideSettings.Default with { Life = 0f };
        var ride = new RideMotion(VectorShip.Definition.Visual.Ride, VectorShip.Definition.Visual.RideExtremes, 0);
        for (int i = 0; i < 120; i++)
            ride.Update(Ride(slide: 55f), calm, Dt);
        Assert.Equal(13f, ride.Pose.Roll / Deg, 0.1f);
        Assert.Equal(0f, ride.CabinPose.Roll, 3);
    }

    // El impulso del casco se recoge una sola vez, también si han llegado varios antes
    [Fact]
    public void The_hull_kick_is_taken_once()
    {
        var physics = new ShipPhysics();
        physics.Hit(Impulse(2.5f, 1f, -10f, -5f));
        physics.Hit(Impulse(2.5f, 1f, -5f, -5f, ImpactLevel.Strong, 100f));
        HullKick kick = physics.TakeHullKick();
        Assert.Equal(3.6f, kick.Rise);
        Assert.Equal(15f * 0.17f, kick.Roll, 4);
        Assert.Equal(default, physics.TakeHullKick());
    }

    // 18. Ninguna punta baja de 0,25 m, con los topes de un golpe, girando y resbalando, con y sin movimiento en marcha
    [Theory]
    [MemberData(nameof(Ships))]
    public void No_tip_of_the_hull_gets_near_the_track(string name)
    {
        ShipVisualProfile visual = Ship(name).Visual;
        float lowest = float.MaxValue;
        foreach (float amount in new[] { 1f, 0f })
            foreach (float steer in new[] { -1f, 0f, 1f })
                foreach (float roll in new[] { -4.6f, 0f, 4.6f })
                    foreach (float pitch in new[] { -2.6f, 0f, 2.6f })
                        foreach (float slide in new[] { -55f, 0f, 55f })
                        {
                            var ride = new RideMotion(visual.Ride, visual.RideExtremes, 0);
                            for (int i = 0; i < 90; i++)
                                ride.Update(Ride(0f, steer), RideSettings.Default, Dt);
                            ride.AddImpulse(3.6f, pitch, roll);
                            for (int i = 0; i < 120; i++)
                            {
                                ride.Update(Ride(slide, steer), RideSettings.Default, Dt);
                                RidePose pose = ride.Blend(new RidePose(0f, 0f, 0f, 0f, 0f, 0f), amount);
                                lowest = MathF.Min(lowest, Track.ShipHover + pose.Rise + HullClearance.LowestPoint(visual.RideExtremes, pose.Roll, pose.Pitch));
                            }
                        }
        Assert.True(lowest >= 0.25f, $"{name}: {lowest:0.00} m");
    }

    // 19. El casco, igual a 60, 144 y 240 fps
    [Theory]
    [MemberData(nameof(Ships))]
    public void The_hull_moves_the_same_at_any_frame_rate(string name)
    {
        ShipVisualProfile visual = Ship(name).Visual;
        var rides = new[] { 60, 144, 240 }.Select(fps => (Fps: fps, Ride: new RideMotion(visual.Ride, visual.RideExtremes, 0))).ToArray();
        foreach (var r in rides)
            r.Ride.AddImpulse(3.6f, -2.6f, 4.6f);
        for (int twelfth = 0; twelfth < 24; twelfth++)
        {
            foreach (var r in rides)
                for (int i = 0; i < r.Fps / 12; i++)
                    r.Ride.Update(Ride(twelfth < 8 ? 40f : 0f), RideSettings.Default, 1f / r.Fps);
            foreach (var r in rides)
            {
                Assert.Equal(rides[0].Ride.Pose.Roll / Deg, r.Ride.Pose.Roll / Deg, 0.5f);
                Assert.Equal(rides[0].Ride.Pose.Pitch / Deg, r.Ride.Pose.Pitch / Deg, 0.5f);
                Assert.Equal(rides[0].Ride.Pose.Rise, r.Ride.Pose.Rise, 0.02f);
            }
        }
    }

    // Con RideAmount a 0 el golpe se ve igual, y sin golpes queda exactamente el casco de antes
    [Fact]
    public void Without_ride_motion_the_hit_is_still_seen()
    {
        var plain = new RidePose(0f, -0.1f, 0f, 0.2f, 0f, 0f);
        var ride = new RideMotion(VectorShip.Definition.Visual.Ride, VectorShip.Definition.Visual.RideExtremes, 0);
        ride.Update(Ride(), RideSettings.Default, Dt);
        Assert.Equal(plain, ride.Blend(plain, 0f));
        ride.AddImpulse(1.8f, -1f, 2f);
        for (int i = 0; i < 6; i++)
            ride.Update(Ride(), RideSettings.Default, Dt);
        RidePose pose = ride.Blend(plain, 0f);
        Assert.True(pose.Roll > plain.Roll + 0.1f && pose.Pitch < -0.05f && pose.Rise > 0f);
        ride.Reset();
        Assert.Equal(plain, ride.Blend(plain, 0f));
        Assert.Equal(default, ride.Pose);
    }

    // ---- Resto

    // 22. Con CRASH apagado el morro salta, el rebote y las pérdidas son los de antes y nada gira después
    [Fact]
    public void With_crash_off_the_hits_are_the_old_ones()
    {
        var run = new Run("vector", 20f, gap: -0.01f, crash: false);
        run.SetVelocity(75f, 114f * Kmh);
        run.Touch();
        Assert.Equal(10f, Angle(run.Yaw), 0.01f);
        Assert.Equal(-114f * Kmh * 0.5f, run.Outward, 0.01f);
        Assert.Equal(75f * 0.55f, run.Along, 0.01f);
        Assert.False(run.Physics.Spin.Loose);
        Assert.Equal(default, run.Physics.TakeHullKick());

        // Apagarlo a mitad de un golpe lo corta
        run = new Run("vector", 0f, gap: 10f);
        run.Physics.Hit(Impulse(2.5f, 3f, -10f, 0f));
        run.Physics.UseCrash = false;
        Assert.False(run.Physics.Spin.Loose);
        Assert.Equal(1f, run.Physics.Spin.Grip);
        Assert.Equal(default, run.Physics.TakeHullKick());
    }

    // Con HULL apagado no se sabe dónde toca: el muro no gira la nave, y el resto funciona
    [Fact]
    public void With_the_hull_off_the_wall_does_not_turn_the_ship()
    {
        var run = new Run("blade", 10f, gap: 0f);
        run.Physics.UseHull = false;
        run.Position.X = Barrier - run.Ship.Visual.CollisionHalfWidth + 0.01f;
        run.SetVelocity(75f, 114f * Kmh);
        run.Touch();
        Assert.True(run.Physics.LastBarrierTouch.IsNewImpact);
        Assert.False(run.Physics.Spin.Loose);
        for (int i = 0; i < 120; i++)
            run.Step(new ShipInput { Accelerate = true });
        Assert.True(float.IsFinite(run.Position.X) && float.IsFinite(run.Yaw));
    }

    // 23. Sin que pase tiempo no cambia nada, y al colocar la nave queda limpia
    [Fact]
    public void No_time_changes_nothing_and_placing_cleans_the_ship()
    {
        var run = new Run("vector", 0f, gap: 12f);
        run.Physics.Dynamics.Reset(0f, 60f);
        run.Touch();
        run.Physics.Hit(Impulse(2.5f, 3f, -20f, 0f, ImpactLevel.Strong, 120f));
        run.Step(new ShipInput { Accelerate = true });
        ShipDynamics d = run.Physics.Dynamics;
        (float, float, Vector2, float, float) State() => (d.Yaw, d.Speed, d.Velocity, run.Physics.Spin.Rate, run.Physics.Spin.Grip);
        var before = State();
        Assert.NotEqual(0f, run.Physics.Spin.Rate);
        run.Physics.BeginStep(new ShipInput { Accelerate = true }, false, true, run.Ship.Technical, Settings, 0f);
        Assert.Equal(before.Item1, d.Yaw);
        Assert.Equal(before.Item2, d.Speed, 4);
        Assert.InRange(Vector2.Distance(before.Item3, d.Velocity), 0f, 1e-4f);
        Assert.Equal(before.Item4, run.Physics.Spin.Rate);
        Assert.Equal(before.Item5, run.Physics.Spin.Grip);

        run.Physics.Place(run.Position, 0f, 0f, Settings.Boost);
        Assert.Equal((0f, 0f, Vector2.Zero, 0f, 1f), State());
        Assert.False(run.Physics.Spin.Loose);
        Assert.Equal(default, run.Physics.TakeHullKick());
        run.Step();
        Assert.Equal(0f, d.Yaw);
    }

    // 21. Sin contactos, la física es la misma con CRASH encendido y apagado, también derrapando y con boost
    [Theory]
    [MemberData(nameof(Ships))]
    public void Without_contacts_nothing_changes(string name)
    {
        ShipPhysicsSettings settings = Settings;
        settings.Boost.InitialCharges = 2;
        var random = new Random(4);
        var on = new Run(name, 0f);
        var off = new Run(name, 0f, crash: false);
        foreach (Run run in new[] { on, off })
        {
            run.Physics.SetTrack(Frame, 3000f);
            run.Physics.Boost.Reset(settings.Boost);
        }
        ShipInput input = default;
        for (int i = 0; i < 3000; i++)
        {
            if (i % 15 == 0)
                input = new ShipInput { Accelerate = random.Next(5) > 0, Brake = random.Next(8) == 0, SteerLeft = random.Next(3) == 0, SteerRight = random.Next(3) == 0, Drift = random.Next(2) == 0 };
            bool boost = random.Next(200) == 0;
            foreach (Run run in new[] { on, off })
                run.Physics.Move(ref run.Position, input, boost, true, run.Ship.Technical, run.Ship.Visual.CollisionHalfWidth, settings, Dt, run.Ship.Visual.CollisionShape);
            Assert.Equal(off.Position, on.Position);
            Assert.Equal(off.Physics.Dynamics.Velocity, on.Physics.Dynamics.Velocity);
            Assert.Equal(off.Yaw, on.Yaw);
            Assert.Equal(off.Physics.Dynamics.Speed, on.Physics.Dynamics.Speed);
        }
    }
}
