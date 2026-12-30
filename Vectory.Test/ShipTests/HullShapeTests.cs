using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Vectory.Circuit;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.ShipTests;

// Choque con el contorno del casco (spec docs/naves-9-colision.md, 8: forma y muro)
public class HullShapeTests
{
    private const float Dt = 1f / 60f;
    private const float DegToRad = MathF.PI / 180f;
    private static readonly ShipPhysicsSettings Settings = ShipPhysicsSettings.Default;

    public static TheoryData<string> Ships => new() { "vector", "blade", "hammer" };

    private static ShipDefinition Ship(string name) => name switch
    {
        "vector" => VectorShip.Definition,
        "blade" => BladeShip.Definition,
        _ => HammerShip.Definition
    };

    private static float Reach(HullShape shape, float degrees, float sign = 1f) =>
        HullReach.Reach(shape, MathF.Cos(degrees * DegToRad), MathF.Sin(degrees * DegToRad), sign, out _);

    // ---- Forma

    // 1. El contorno llega hasta donde llega la silueta del .glb, en todos los rumbos
    [Theory]
    [MemberData(nameof(Ships))]
    public void Envelope_reaches_as_far_as_the_hull_in_every_heading(string name)
    {
        HullShape shape = Ship(name).Visual.CollisionShape;
        Vector2[] hull = Silhouette(name);
        for (int a = -180; a <= 180; a++)
        {
            float expected = Reach(hull, a);
            Assert.InRange(Reach(shape, a) - expected, -0.02f, 0.02f);
        }
    }

    // 2. Piezas convexas y dentro del rectángulo de siempre
    [Theory]
    [MemberData(nameof(Ships))]
    public void Parts_are_convex_and_stay_inside_the_old_rectangle(string name)
    {
        ShipVisualProfile visual = Ship(name).Visual;
        HullShape shape = visual.CollisionShape;
        Assert.Equal(visual.CollisionHalfWidth, shape.HalfWidth);
        Assert.Equal(visual.CollisionFront, shape.Front);
        Assert.Equal(visual.CollisionBack, shape.Back);
        foreach (Vector2[] part in shape.Parts.Append(shape.Envelope))
        {
            for (int i = 0; i < part.Length; i++)
            {
                Vector2 a = part[i], b = part[(i + 1) % part.Length], c = part[(i + 2) % part.Length];
                Assert.True((b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X) < 0f, $"{name}: {a} {b} {c}");
                Assert.InRange(MathF.Abs(a.X), 0f, shape.HalfWidth + 0.01f);
                Assert.InRange(a.Y, -shape.Back - 0.01f, shape.Front + 0.01f);
            }
        }
    }

    // 3. Sin contorno propio, el rectángulo: paralela al muro toca donde siempre
    [Fact]
    public void A_ship_without_its_own_shape_uses_the_rectangle()
    {
        var box = HullShape.Box(2f, 4f, 3f);
        Assert.Equal(4, box.Envelope.Length);
        Assert.Single(box.Parts);
        Assert.Equal(2f, Reach(box, 0f), 4);
        Assert.Equal(2f, Reach(box, 0f, -1f), 4);

        // Hecha a partir de otra con su propio tamaño, tampoco hereda el contorno de esa
        HullShape copy = (VectorShip.Definition.Visual with { CollisionHalfWidth = 2f }).CollisionShape;
        Assert.Equal(2f, copy.HalfWidth);
        Assert.Equal(4, copy.Envelope.Length);
    }

    // ---- Muro

    // 4. Paralela, el mismo límite que con el semiancho
    // 5. Con el morro 10° hacia el muro, el límite de cada nave
    [Theory]
    [InlineData("vector", 0.44f)]
    [InlineData("blade", 0.49f)]
    [InlineData("hammer", -0.42f)]
    public void The_limit_follows_the_heading(string name, float closerAt10)
    {
        ShipVisualProfile visual = Ship(name).Visual;
        foreach (float sign in new[] { 1f, -1f })
        {
            Assert.Equal(visual.CollisionHalfWidth, Reach(visual.CollisionShape, 0f, sign), 0.0101f);
            Assert.Equal(visual.CollisionHalfWidth - closerAt10, Reach(visual.CollisionShape, 10f * sign, sign), 0.02f);
        }
        // En sentido contrario (170°, el morro 10° contra el mismo muro), igual
        Assert.Equal(Reach(visual.CollisionShape, 10f), Reach(visual.CollisionShape, 170f), 0.001f);
    }

    // 6. Un minuto pegada al muro con órdenes al azar: la silueta del casco no entra en la barrera
    [Theory]
    [InlineData("vector", "circuit_01")]
    [InlineData("blade", "circuit_01")]
    [InlineData("hammer", "circuit_01")]
    [InlineData("vector", "test_hills")]
    [InlineData("hammer", "test_hills")]
    public void The_hull_never_goes_into_the_wall(string name, string circuit)
    {
        TrackFile file = TrackFile.Load(circuit);
        TrackFrame frame = file.Frame();
        float barrier = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap);
        ShipDefinition ship = Ship(name);
        Vector2[] hull = Silhouette(name);
        ShipPhysics physics = OnTrack(frame, barrier, barrier - 3f, 0f, 60f, 100f, out Vector3 position);
        var random = new Random(9);
        float target = 0f, gas = 1f, drift = 0f;
        float deepest = 0f;
        int contacts = 0;
        for (int i = 0; i < 60 * 60; i++)
        {
            if (i % 20 == 0)
            {
                // Un rumbo al azar, casi siempre hacia el muro derecho, para no soltarse de él
                target = -12f + 40f * (float)random.NextDouble();
                gas = (float)random.NextDouble();
                drift = (float)random.NextDouble();
            }
            float now = Heading(physics);
            var input = new ShipInput { Accelerate = gas < 0.8f, SteerRight = now < target, SteerLeft = now > target, Drift = drift < 0.3f };
            physics.Move(ref position, input, false, true, ship.Technical, ship.Visual.CollisionHalfWidth, Settings, Dt, ship.Visual.CollisionShape);
            Assert.True(float.IsFinite(position.X) && float.IsFinite(position.Z) && float.IsFinite(physics.Dynamics.Speed));
            if (physics.LastBarrierTouch.Contact)
                contacts++;
            float heading = Heading(physics);
            float over = MathF.Max(physics.Surface.Lateral + Reach(hull, heading), -physics.Surface.Lateral + Reach(hull, heading, -1f)) - barrier;
            deepest = MathF.Max(deepest, over);
        }
        Assert.True(contacts > 100, $"{contacts} contacts");
        Assert.InRange(deepest, 0f, 0.03f);
    }

    // 7. La cola se apoya: girar hacia fuera no quita velocidad; ir empujando contra el muro, sí
    [Theory]
    [MemberData(nameof(Ships))]
    public void The_tail_leans_on_the_wall_without_losing_speed(string name)
    {
        ShipDefinition ship = Ship(name);
        var collision = new BarrierCollision();
        BarrierContactResult tail = collision.Resolve(Contact(ship, 20f, -5f, 4f), BarrierCollisionSettings.Default, Dt);
        Assert.True(tail.Contact);
        Assert.True(tail.IsTail);
        Assert.Equal(1f, tail.SpeedScale);
        Assert.Equal(0f, tail.SpeedLoss);
        Assert.Equal(0f, tail.VelocityLateral);
        Assert.Equal(-5f, MathF.Asin(tail.HeadingLateral) / DegToRad, 2);
        Assert.True(tail.HullPoint.Y < 2f);

        BarrierContactResult next = collision.Resolve(Contact(ship, 20f, -5f, 4f), BarrierCollisionSettings.Default, Dt);
        Assert.Equal(0f, next.SpeedLoss);

        BarrierContactResult pushing = new BarrierCollision().Resolve(Contact(ship, 20f, 0f, 4f), BarrierCollisionSettings.Default, Dt);
        Assert.False(pushing.IsTail);
        Assert.Equal(0.96f, pushing.SpeedScale, 4);
    }

    // 7, con la física entera: pegada al muro y girando a fondo hacia dentro, igual de rápida que sin muro
    [Fact]
    public void Turning_away_from_the_wall_costs_no_speed()
    {
        TrackFrame frame = Straight();
        ShipDefinition ship = VectorShip.Definition;
        float Run(float barrier)
        {
            ShipPhysics physics = OnTrack(frame, barrier, 11.3f, 0f, 70f, 100f, out Vector3 position);
            bool touched = false;
            for (int i = 0; i < 30; i++)
            {
                physics.Move(ref position, new ShipInput { Accelerate = true, SteerLeft = true }, false, true, ship.Technical,
                    ship.Visual.CollisionHalfWidth, Settings, Dt, ship.Visual.CollisionShape);
                touched |= physics.LastBarrierTouch.Contact;
            }
            Assert.Equal(barrier < 20f, touched);
            return physics.Dynamics.Speed;
        }
        Assert.Equal(Run(200f), Run(14.05f), 0.01f);
    }

    // El contacto parpadea al girar (cambia lo que sobresale el casco), pero es un solo roce: un solo 4 % de entrada
    [Theory]
    [MemberData(nameof(Ships))]
    public void Pushing_into_the_wall_pays_the_entry_loss_once(string name)
    {
        ShipDefinition ship = Ship(name);
        ShipPhysics physics = OnTrack(Straight(), 14f, 13.9f - ship.Visual.CollisionHalfWidth, 1f, 70f, 100f, out Vector3 position);
        int entries = 0, contacts = 0;
        for (int i = 0; i < 60; i++)
        {
            physics.BeginStep(new ShipInput { Accelerate = true, SteerRight = true }, false, true, ship.Technical, Settings, Dt);
            Vector2 velocity = physics.Dynamics.Velocity;
            position += new Vector3(velocity.X, 0f, velocity.Y) * Dt;
            float before = physics.Dynamics.Speed;
            physics.AfterMove(ref position, velocity, false, ship.Visual.CollisionHalfWidth, Settings, Dt, ship.Visual.CollisionShape);
            if (physics.LastBarrierTouch.Contact)
                contacts++;
            // Desde 35° contra el muro, el motor no pasa de la velocidad real y también baja: eso no es la entrada
            if (Heading(physics) < 35f && physics.Dynamics.Speed < before * 0.97f)
                entries++;
        }
        Assert.True(contacts > 10, $"{contacts} contacts");
        Assert.Equal(1, entries);
    }

    // 8. Un golpe medio de cola (en derrape) es un golpe medio
    [Fact]
    public void A_medium_tail_hit_counts_as_medium()
    {
        BarrierContactResult r = new BarrierCollision().Resolve(Contact(VectorShip.Definition, 40f, -20f, 50f / 3.6f),
            BarrierCollisionSettings.Default, Dt);
        Assert.Equal(ImpactLevel.Medium, r.Level);
        Assert.True(r.IsNewImpact);
        Assert.False(r.IsTail);
        Assert.Equal(0.8f, r.SpeedScale, 4);
        Assert.True(r.VelocityLateral < 0f);
    }

    // 3.1: si el golpe cambia el rumbo, la nave queda justo en el límite con el rumbo nuevo
    [Theory]
    [InlineData(10f, 60f)]
    [InlineData(40f, 120f)]
    [InlineData(5f, 5f)]
    public void After_a_hit_the_ship_sits_at_the_limit_of_its_new_heading(float angle, float perpendicularKmh)
    {
        foreach (string name in new[] { "vector", "blade", "hammer" })
        {
            ShipDefinition ship = Ship(name);
            BarrierContactResult r = new BarrierCollision().Resolve(Contact(ship, 40f, angle, perpendicularKmh / 3.6f),
                BarrierCollisionSettings.Default, Dt);
            float reach = HullReach.Reach(ship.Visual.CollisionShape, r.HeadingAlong, r.HeadingLateral, 1f, out _);
            Assert.Equal(20f - reach, r.Lateral, 3);
        }
    }

    // 3.3: el contacto está donde toca el casco, no en el centro de la nave
    [Fact]
    public void The_contact_is_at_the_point_of_the_hull_that_touches()
    {
        ShipDefinition ship = HammerShip.Definition;
        ShipPhysics physics = OnTrack(Straight(), 14f, 11.6f, 10f, 0f, 100f, out Vector3 position);
        physics.AfterMove(ref position, Vector2.Zero, false, ship.Visual.CollisionHalfWidth, Settings, Dt, ship.Visual.CollisionShape);
        BarrierTouch touch = physics.LastBarrierTouch;
        Assert.True(touch.Contact && touch.OnHull);
        Assert.Equal(new Vector2(2.5f, 2.65f), touch.HullPoint);
        // La punta del canard va 2,65·cos − 2,5·sen de 10° por delante
        Assert.Equal(100f + 2.65f * MathF.Cos(10f * DegToRad) - 2.5f * MathF.Sin(10f * DegToRad), touch.AxisDistance, 0.02f);
    }

    // 7: hueco 0 es el contacto también para el soplido y el movimiento, y sin contorno es el de siempre
    [Fact]
    public void The_wall_distance_uses_the_same_reach()
    {
        ShipDefinition ship = HammerShip.Definition;
        float half = ship.Visual.CollisionHalfWidth;
        ShipPhysics physics = OnTrack(Straight(), 14f, 5f, 10f, 0f, 100f, out Vector3 position);
        physics.AfterMove(ref position, Vector2.Zero, false, half, Settings, Dt, ship.Visual.CollisionShape);
        Assert.Equal(14f - 5f - Reach(ship.Visual.CollisionShape, 10f), physics.WallDistance(half, out int side), 0.01f);
        Assert.Equal(1, side);
        physics.UseHull = false;
        Assert.Equal(14f - 5f - half, physics.WallDistance(half, out _), 0.01f);
    }

    // 23. Con HULL apagado, el resultado es el de la nave sin contorno
    [Fact]
    public void With_the_hull_off_it_collides_as_before()
    {
        TrackFrame frame = Straight();
        ShipDefinition ship = BladeShip.Definition;
        ShipPhysics off = OnTrack(frame, 14f, 11f, 15f, 60f, 100f, out Vector3 a);
        ShipPhysics old = OnTrack(frame, 14f, 11f, 15f, 60f, 100f, out Vector3 b);
        off.UseHull = false;
        for (int i = 0; i < 240; i++)
        {
            var input = new ShipInput { Accelerate = true, SteerRight = i % 60 < 30 };
            off.Move(ref a, input, false, true, ship.Technical, ship.Visual.CollisionHalfWidth, Settings, Dt, ship.Visual.CollisionShape);
            old.Move(ref b, input, false, true, ship.Technical, ship.Visual.CollisionHalfWidth, Settings, Dt);
            Assert.Equal(b, a);
            Assert.Equal(old.LastBarrierTouch, off.LastBarrierTouch);
        }
    }

    // 3.1 y 6.4: la segunda pasada por la barrera tras un choque con otra nave (AfterContactMove, sin que pase tiempo) no
    // cobra otra vez el 4 % de entrada, y deja el casco fuera del muro en los dos lados
    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void The_second_barrier_pass_does_not_pay_the_entry_loss_again(float side)
    {
        ShipDefinition ship = HammerShip.Definition;
        ShipPhysics physics = OnTrack(Straight(), 14f, side * 10.9f, side * 8f, 50f, 100f, out Vector3 position);
        physics.AfterMove(ref position, physics.Dynamics.Velocity, false, ship.Visual.CollisionHalfWidth, Settings, Dt, ship.Visual.CollisionShape);
        Assert.False(physics.LastBarrierTouch.Contact);
        position.X += side * 0.3f;   // otra nave la empuja contra el muro
        physics.AfterContactMove(ref position);
        Assert.True(physics.LastBarrierTouch.Contact);
        float speed = physics.Dynamics.Speed;
        Assert.Equal(48f, speed, 3);
        for (int i = 0; i < 4; i++)
        {
            position.X += side * 0.05f;
            physics.AfterContactMove(ref position);
            Assert.True(physics.LastBarrierTouch.Contact);
            Assert.Equal(speed, physics.Dynamics.Speed, 3);
            float over = side * physics.Surface.Lateral + Reach(ship.Visual.CollisionShape, Heading(physics), side) - 14f;
            Assert.InRange(over, -0.001f, 0.001f);
        }
    }

    // 6 en los dos muros y con cualquier rumbo, también en sentido contrario y de frente
    [Theory]
    [MemberData(nameof(Ships))]
    public void The_hull_stays_inside_both_walls_with_any_heading(string name)
    {
        ShipDefinition ship = Ship(name);
        Vector2[] hull = Silhouette(name);
        var random = new Random(3);
        for (int n = 0; n < 2000; n++)
        {
            float side = n % 2 == 0 ? 1f : -1f;
            float angle = -180f + 360f * (float)random.NextDouble();
            ShipPhysics physics = OnTrack(Straight(), 14f, side * 13f, angle, 100f * (float)random.NextDouble(), 100f, out Vector3 position);
            var input = new ShipInput { Accelerate = true, SteerLeft = n % 3 == 0, SteerRight = n % 3 == 1 };
            for (int i = 0; i < 10; i++)
            {
                physics.Move(ref position, input, false, true, ship.Technical, ship.Visual.CollisionHalfWidth, Settings, Dt, ship.Visual.CollisionShape);
                float heading = Heading(physics);
                float over = MathF.Max(physics.Surface.Lateral + Reach(hull, heading), -physics.Surface.Lateral + Reach(hull, heading, -1f)) - 14f;
                Assert.True(over <= 0.03f, $"{name}: {angle} deg, side {side}, step {i}, over {over}");
            }
        }
    }

    // ---- Ayudas

    // Con CRASH apagado: los golpes cambian el rumbo en el paso (encendido, CrashTests). Nave tocando la barrera derecha (a 20 m), con el morro a angle grados contra ella y esa velocidad perpendicular
    private static BarrierContactInput Contact(ShipDefinition ship, float speed, float angle, float perpendicular)
    {
        HullShape shape = ship.Visual.CollisionShape;
        return new BarrierContactInput
        {
            Lateral = 20f - Reach(shape, angle) + 0.02f,
            HalfWidth = ship.Visual.CollisionHalfWidth,
            Shape = shape,
            BarrierOffset = 20f,
            VelocityAlong = speed,
            VelocityLateral = perpendicular,
            HeadingAlong = MathF.Cos(angle * DegToRad),
            HeadingLateral = MathF.Sin(angle * DegToRad)
        };
    }

    // Una recta larga hacia -Z: el eje, en x = 0
    private static TrackFrame Straight() => new(Enumerable.Range(0, 400).Select(i => new Vector3(0f, 0f, -5f * i))
        .Concat(Enumerable.Range(0, 400).Select(i => new Vector3(1000f, 0f, -2000f + 5f * i))).ToArray());

    // Nave a lateral m del eje en distance, con el morro angle grados hacia la derecha
    private static ShipPhysics OnTrack(TrackFrame frame, float barrier, float lateral, float angle, float speed, float distance, out Vector3 position)
    {
        var physics = new ShipPhysics();
        physics.SetTrack(frame, barrier);
        FramePoint f = frame.At(distance);
        position = f.PointAt(lateral, 0f) + Vector3.UnitY * Settings.Vertical.Hover;
        physics.Place(position, MathF.Atan2(-f.PlanTangent.X, -f.PlanTangent.Z) - angle * DegToRad, speed, Settings.Boost);
        return physics;
    }

    // Rumbo respecto al eje, en grados (positivo: morro a la derecha)
    private static float Heading(ShipPhysics physics)
    {
        FramePoint f = physics.Surface.Frame;
        Vector2 forward = physics.Dynamics.Forward;
        return MathF.Atan2(Vector2.Dot(forward, new Vector2(f.PlanRight.X, f.PlanRight.Z)),
            Vector2.Dot(forward, new Vector2(f.PlanTangent.X, f.PlanTangent.Z))) / DegToRad;
    }

    private static float Reach(Vector2[] points, float degrees, float sign = 1f)
    {
        float c = MathF.Cos(degrees * DegToRad) * sign, s = MathF.Sin(degrees * DegToRad) * sign;
        return points.Max(p => p.X * c + p.Y * s);
    }

    // Los vértices del casco en planta, sin la sonda de BLADE
    private static Vector2[] Silhouette(string ship) => Hulls.GetOrAdd(ship, name =>
        GlbVertices.Read(Path.Combine(Root(), "assets", "ships", $"hull_{name}.glb"), "Nose_Pitot")
            .Select(p => new Vector2(p.X, -p.Z)).Distinct().ToArray());

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Vector2[]> Hulls = new();

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}
