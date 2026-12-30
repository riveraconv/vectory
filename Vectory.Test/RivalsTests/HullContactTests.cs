using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.RivalsTests;

// Choque entre naves con las piezas de sus cascos (spec docs/naves-9-colision.md, 6 y 8, pruebas 15 a 23)
public class HullContactTests
{
    private const float Dt = 1f / 60f;
    private const float Kmh = 1f / 3.6f;
    private static readonly Vector2 Ahead = new(0f, -1f);
    private static readonly ShipDefinition[] Ships = { VectorShip.Definition, BladeShip.Definition, HammerShip.Definition };

    private static readonly Lazy<(TrackFrame Frame, float Barrier)> Oval = new(() =>
    {
        TrackFile file = TrackFile.Load("test_oval");
        return (file.Frame(), BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap));
    });

    private sealed class Ship : IContactShip
    {
        private readonly ShipDefinition _definition;
        private Vector3 _position;

        public Ship(int id, ShipDefinition definition, Vector3 position, float yaw = 0f, float speed = 0f, bool onTrack = false)
        {
            Id = id;
            _definition = definition;
            if (onTrack)
                Physics.SetTrack(Oval.Value.Frame, Oval.Value.Barrier);
            Physics.Place(position, yaw, speed, ShipPhysicsSettings.Default.Boost);
            _position = PreviousPosition = position;
            if (onTrack)
                Drive(default, _definition.Technical);
        }

        public int Id { get; }
        public bool UseHull { get; set; } = true;
        public ShipShape Shape => ShipShape.From(_definition.Visual);
        public HullShape? ContactHull => UseHull ? _definition.Visual.CollisionShape : null;
        public ShipPhysics Physics { get; } = new();
        public Vector3 Position => _position;
        public Vector3 PreviousPosition { get; private set; }
        public PassableState Passable { get; } = new();
        public bool CanCollide => true;
        public Slipstream Slipstream { get; } = new();
        public Vector2 Plan => new(_position.X, _position.Z);
        public float Speed => Physics.Dynamics.RealSpeed;

        public void MoveBy(Vector2 delta)
        {
            _position += new Vector3(delta.X, 0f, delta.Y);
            Physics.AfterContactMove(ref _position);
        }

        public void Drive(in ShipInput input, in ShipTuning tuning)
        {
            PreviousPosition = _position;
            Physics.Move(ref _position, input, false, true, tuning, _definition.Visual.CollisionHalfWidth, ShipPhysicsSettings.Default, Dt,
                _definition.Visual.CollisionShape);
        }

        public void Lift(float height) => _position.Y += height;

        public void Jump(Vector2 to)
        {
            PreviousPosition = _position;
            _position = new Vector3(to.X, _position.Y, to.Y);
        }
    }

    private static Vector3 At(float x, float forward) => new(x, 2f, -forward);

    private static bool Overlap(Ship a, Ship b, out HullHit hit) =>
        HullContact.Overlap(a.Plan, a.Physics.Dynamics.Yaw, a.ContactHull, b.Plan, b.Physics.Dynamics.Yaw, b.ContactHull, out hit);

    // Distancia real entre las dos naves: entre las piezas (0 si se tocan)
    private static float Gap(HullShape a, Vector2 at, HullShape b)
    {
        float best = float.MaxValue;
        foreach (Vector2[] p in a.Parts)
            foreach (Vector2[] q in b.Parts)
                for (int i = 0; i < p.Length; i++)
                    for (int j = 0; j < q.Length; j++)
                    {
                        best = MathF.Min(best, ToSegment(p[i], q[j] + at, q[(j + 1) % q.Length] + at));
                        best = MathF.Min(best, ToSegment(q[j] + at, p[i], p[(i + 1) % p.Length]));
                    }
        return best;
    }

    private static float ToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        float t = Math.Clamp(Vector2.Dot(p - a, b - a) / (b - a).LengthSquared(), 0f, 1f);
        return Vector2.Distance(p, a + (b - a) * t);
    }

    // 2. Convexas, con las normales hacia fuera, y dentro del rectángulo (1 cm)
    [Fact]
    public void Parts_are_convex_with_normals_pointing_out()
    {
        foreach (ShipDefinition ship in Ships)
        {
            HullShape s = ship.Visual.CollisionShape;
            for (int k = 0; k < s.Parts.Length; k++)
                for (int i = 0; i < s.Parts[k].Length; i++)
                {
                    Assert.Equal(1f, s.PartNormals[k][i].Length(), 4);
                    foreach (Vector2 p in s.Parts[k])
                        Assert.True(Vector2.Dot(p - s.Parts[k][i], s.PartNormals[k][i]) < 1e-3f, $"{ship.Id} part {k} edge {i}");
                }
        }
    }

    // 15 y 16. En paralelo, acercándose de lado: se tocan cuando se ve que se tocan, y nunca antes que los rectángulos
    [Fact]
    public void Side_by_side_they_touch_where_the_hulls_touch()
    {
        foreach (ShipDefinition a in Ships)
            foreach (ShipDefinition b in Ships)
            {
                HullShape sa = a.Visual.CollisionShape, sb = b.Visual.CollisionShape;
                float total = 0f;
                int count = 0;
                for (float along = -6f; along <= 6f; along += 0.25f)
                {
                    float x = 8f;
                    while (x > 0f && !HullContact.Overlap(Vector2.Zero, 0f, sa, new Vector2(x, -along), 0f, sb, out _))
                        x -= 0.005f;
                    if (x <= 0f)
                        continue;
                    Assert.True(ShipContactDetector.Overlap(Vector2.Zero, 0f, ShipShape.From(a.Visual), new Vector2(x, -along), 0f,
                        ShipShape.From(b.Visual), out _));
                    total += Gap(sa, new Vector2(x + 0.005f, along), sb);
                    count++;
                }
                Assert.True(count > 40);
                Assert.True(total / count < 0.15f, $"{a.Id}-{b.Id}: {total / count:0.000} m");
            }
    }

    [Fact]
    public void There_is_never_contact_where_the_rectangles_do_not_touch()
    {
        var random = new Random(7);
        int hulls = 0, rectangles = 0;
        for (int i = 0; i < 20000; i++)
        {
            ShipDefinition a = Ships[random.Next(3)], b = Ships[random.Next(3)];
            var at = new Vector2(random.NextSingle() * 16f - 8f, random.NextSingle() * 20f - 10f);
            float ya = random.NextSingle() * MathF.Tau, yb = random.NextSingle() * MathF.Tau;
            bool rectangle = ShipContactDetector.Overlap(Vector2.Zero, ya, ShipShape.From(a.Visual), at, yb, ShipShape.From(b.Visual), out _);
            bool hull = HullContact.Overlap(Vector2.Zero, ya, a.Visual.CollisionShape, at, yb, b.Visual.CollisionShape, out HullHit hit);
            Assert.False(hull && !rectangle);
            hulls += hull ? 1 : 0;
            rectangles += rectangle ? 1 : 0;
            if (!hull)
                continue;
            // La profundidad es lo justo para que esas dos piezas dejen de tocarse
            Assert.Equal(1f, hit.Hit.Normal.Length(), 3);
            HullContact.Overlap(Vector2.Zero, ya, a.Visual.CollisionShape, at + hit.Hit.Normal * (hit.Hit.Depth + 0.001f), yb,
                b.Visual.CollisionShape, out HullHit after);
            Assert.False(after.PartA == hit.PartA && after.PartB == hit.PartB && after.Hit.Depth > 0.002f);
        }
        Assert.True(hulls > 1000 && hulls < rectangles);
    }

    // 17. Tras resolver, ninguna pieza solapada ni nave dentro del muro, también pegadas al muro
    [Fact]
    public void After_solving_nothing_overlaps_and_nobody_is_inside_the_wall()
    {
        (TrackFrame frame, float barrier) = Oval.Value;
        FramePoint p = frame.At(200f);
        float yaw = MathF.Atan2(-p.PlanTangent.X, -p.PlanTangent.Z);
        var random = new Random(3);
        int touched = 0;
        for (int i = 0; i < 3000; i++)
        {
            float lateral = (random.Next(3) - 1) * (barrier - 2.5f) + random.NextSingle() * 2f - 1f;
            Vector3 Place(float along, float side) => p.PointAt(side, 0f) + p.PlanTangent * along + Vector3.UnitY * 2f;
            var a = new Ship(0, Ships[random.Next(3)], Place(0f, lateral), yaw + random.NextSingle() - 0.5f, 60f, true);
            var b = new Ship(1, Ships[random.Next(3)], Place(random.NextSingle() * 12f - 6f, lateral + random.NextSingle() * 6f - 3f),
                yaw + random.NextSingle() - 0.5f, 55f, true);
            var solver = new ShipContactSolver();
            solver.Solve(new IContactShip[] { a, b }, Dt);
            if (solver.Events.Count == 0)
                continue;
            touched++;
            Assert.False(Overlap(a, b, out HullHit left) && left.Hit.Depth > 0.01f, $"case {i}: {left.Hit.Depth:0.000} m");
            foreach (Ship s in new[] { a, b })
            {
                Vector2 f = s.Physics.Dynamics.Forward;
                FramePoint at = s.Physics.Surface.Frame;
                float along = Vector2.Dot(f, new Vector2(at.PlanTangent.X, at.PlanTangent.Z));
                float across = Vector2.Dot(f, new Vector2(at.PlanRight.X, at.PlanRight.Z));
                foreach (float side in new[] { 1f, -1f })
                    Assert.True(s.Physics.Surface.Lateral * side + HullReach.Reach(s.ContactHull, along, across, side, out _) < barrier + 0.01f, $"case {i}");
            }
        }
        Assert.True(touched > 1000);
    }

    // 18. A la velocidad de cierre máxima contra una parada, siempre hay contacto
    [Fact]
    public void At_top_speed_with_boost_it_never_jumps_past_a_stopped_ship()
    {
        foreach (ShipDefinition a in Ships)
            foreach (ShipDefinition b in Ships)
            {
                float step = (a.Technical.MaxSpeed + ShipPhysicsSettings.Default.Boost.SpeedGain) * 1.1f * Dt;
                for (float x = -2f; x <= 2f; x += 0.25f)
                    for (float phase = 0f; phase < 1f; phase += 0.1f)
                    {
                        var fast = new Ship(0, a, At(x, -15f - phase * step), 0f, step / Dt);
                        var still = new Ship(1, b, At(0f, 0f));
                        var solver = new ShipContactSolver();
                        bool hit = false;
                        for (int i = 0; i < 20 && !hit; i++)
                        {
                            fast.Jump(fast.Plan + Ahead * step);
                            solver.Solve(new IContactShip[] { fast, still }, Dt);
                            hit = solver.Events.Count > 0;
                        }
                        Assert.True(hit, $"{a.Id} → {b.Id} x {x} phase {phase}");
                        Assert.True(fast.Plan.Y > still.Plan.Y, $"{a.Id} jumped past {b.Id}, x {x} phase {phase}");
                    }
            }
    }

    // VECTOR con el morro metido tras el canard de HAMMER y a fondo; HAMMER, a 200 km/h. Los s desde que se tocan hasta soltarse
    private static float Hooked(float unhookSpeed, float seconds)
    {
        ShipTuning slow = HammerShip.Definition.Technical;
        slow.MaxSpeed = 200f * Kmh;
        var hammer = new Ship(1, HammerShip.Definition, At(0f, 0f), 0f, slow.MaxSpeed);
        var vector = new Ship(0, VectorShip.Definition, At(2.7f, -4f), 0f, slow.MaxSpeed);
        Assert.False(Overlap(vector, hammer, out _));
        ShipContactSettings settings = ShipContactSettings.Default;
        settings.Unhook.Speed = unhookSpeed;
        var solver = new ShipContactSolver { Settings = settings };
        int since = -1;
        for (int i = 0; since < 0 || i - since < (int)(seconds / Dt); i++)
        {
            Assert.True(i < 600, "they never touched");
            // Apretando hacia HAMMER, unos 5°
            float yaw = vector.Physics.Dynamics.Yaw;
            vector.Drive(new ShipInput { Accelerate = true, SteerLeft = yaw < 0.075f, SteerRight = yaw > 0.095f }, VectorShip.Definition.Technical);
            hammer.Drive(new ShipInput { Accelerate = true }, slow);
            solver.Solve(new IContactShip[] { vector, hammer }, Dt);
            if (since < 0 && solver.Events.Count > 0)
                since = i;
            // Suelta: ya ha pasado del canard
            if (-vector.Position.Z + 4f > -hammer.Position.Z + 2.7f)
                return (i - since) * Dt;
        }
        return float.PositiveInfinity;
    }

    // 19
    [Fact]
    public void A_ship_hooked_behind_the_canard_of_hammer_gets_free()
    {
        Assert.True(float.IsPositiveInfinity(Hooked(0f, 3f)));
        float free = Hooked(ContactUnhookSettings.DefaultSpeed, 3f);
        Assert.True(free < 1.5f, $"{free:0.00} s");
    }

    // 20. Pegado justo detrás 10 s: no actúa. Con puerta con puerta 5 s, tampoco (la siguiente)
    [Fact]
    public void Right_behind_the_unhook_does_nothing()
    {
        foreach (ShipDefinition a in Ships)
            foreach (ShipDefinition b in Ships)
            {
                float length = a.Visual.CollisionFront + b.Visual.CollisionBack;
                Assert.Equal(0f, Drift(a, b, At(0f, -length - 0.05f), 10f), 2);

            }
    }

    // Dos iguales a la par, apretándose de lado
    [Fact]
    public void Door_to_door_the_unhook_does_nothing()
    {
        foreach (ShipDefinition ship in Ships)
        {
            var a = new Ship(0, ship, At(0f, 0f), 0f, 55f);
            var b = new Ship(1, ship, At(2f * ship.Visual.CollisionHalfWidth + 0.01f, 0f), 0f, 55f);
            var solver = new ShipContactSolver();
            int touching = 0;
            for (int i = 0; i < 300; i++)
            {
                a.Jump(a.Plan + new Vector2(0.02f, -55f * Dt));
                b.Jump(b.Plan + new Vector2(-0.02f, -55f * Dt));
                a.Physics.Dynamics.SetVelocity(new Vector2(1.2f, -55f));
                b.Physics.Dynamics.SetVelocity(new Vector2(-1.2f, -55f));
                solver.Solve(new IContactShip[] { a, b }, Dt);
                touching += solver.Events.Count;
            }
            Assert.True(touching > 280);
            Assert.InRange(b.Plan.X - a.Plan.X, 2f * ship.Visual.CollisionHalfWidth - 0.05f, 2f * ship.Visual.CollisionHalfWidth + 0.01f);
        }
    }

    // Lo que se separan de lado en ese tiempo, la primera a fondo detrás de la otra
    private static float Drift(ShipDefinition a, ShipDefinition b, Vector3 from, float seconds)
    {
        ShipTuning slow = b.Technical;
        slow.MaxSpeed = 200f * Kmh;
        var front = new Ship(1, b, At(0f, 0f), 0f, slow.MaxSpeed);
        var rear = new Ship(0, a, from, 0f, slow.MaxSpeed);
        var solver = new ShipContactSolver();
        float start = front.Position.X - rear.Position.X;
        int touching = 0;
        for (int i = 0; i < (int)(seconds / Dt); i++)
        {
            rear.Drive(new ShipInput { Accelerate = true }, a.Technical);
            front.Drive(new ShipInput { Accelerate = true }, slow);
            solver.Solve(new IContactShip[] { rear, front }, Dt);
            touching += solver.Events.Count;
        }
        Assert.True(touching > 30, $"{a.Id}-{b.Id}: {touching} steps touching");
        return front.Position.X - rear.Position.X - start;
    }

    // 6.3. El desenganche: con una contra el muro, resbala entera la otra; y si esa salta por encima, deja de moverla
    [Fact]
    public void Unhooking_next_to_the_wall_only_moves_the_other_ship()
    {
        (TrackFrame frame, float barrier) = Oval.Value;
        FramePoint p = frame.At(200f);
        float yaw = MathF.Atan2(-p.PlanTangent.X, -p.PlanTangent.Z);
        ShipDefinition d = VectorShip.Definition;
        float wall = barrier - d.Visual.CollisionShape.HalfWidth + 0.05f;
        var a = new Ship(0, d, p.PointAt(wall, 0f) + Vector3.UnitY * 2f, yaw, 55f, true);
        var b = new Ship(1, d, p.PointAt(wall - 2f, 0f) + p.PlanTangent * 6.5f + Vector3.UnitY * 2f, yaw, 55f, true);
        var solver = new ShipContactSolver();
        Vector2 right = new(p.PlanRight.X, p.PlanRight.Z);
        Vector2 startA = a.Plan, startB = b.Plan;
        int events = 0;
        for (int i = 0; i < 30; i++)
        {
            // La de delante, siempre pegada a la otra: de lado solo la mueve el choque
            a.Jump(a.Plan);
            b.Jump(b.Plan - new Vector2(p.PlanTangent.X, p.PlanTangent.Z) * 0.1f);
            solver.Solve(new IContactShip[] { a, b }, Dt);
            events += solver.Events.Count;
        }
        Assert.True(events > 5, $"{events} contacts");
        Assert.InRange(MathF.Abs(Vector2.Dot(a.Plan - startA, right)), 0f, 0.1f);
        float moved = -Vector2.Dot(b.Plan - startB, right);
        Assert.True(moved > 0.3f, $"{moved:0.00} m");

        b.Lift(ShipContactSettings.Default.MaxHeightDifference + 0.5f);
        a.Jump(a.Plan);
        b.Jump(b.Plan);
        Vector2 before = b.Plan;
        solver.Solve(new IContactShip[] { a, b }, Dt);
        Assert.Empty(solver.Events);
        Assert.Equal(before, b.Plan);
    }

    // 21. Rozando de lado 1 s con separaciones de milímetros, un solo 4 % de entrada
    [Fact]
    public void Tiny_separations_do_not_start_a_new_graze()
    {
        var a = new Ship(0, VectorShip.Definition, At(0f, 0f), 0f, 60f);
        var b = new Ship(1, VectorShip.Definition, At(5.25f, 0f), 0f, 60f);
        var solver = new ShipContactSolver();
        int entries = 0, touching = 0;
        for (int i = 0; i < 60; i++)
        {
            // Un paso se tocan y los tres siguientes no, por 3 mm
            b.Jump(new Vector2(a.Plan.X + (i % 4 == 0 ? 5.25f : 5.263f), a.Plan.Y));
            a.Physics.Dynamics.SetVelocity(Ahead * 60f + new Vector2(1f, 0f));
            b.Physics.Dynamics.SetVelocity(Ahead * 60f);
            solver.Solve(new IContactShip[] { a, b }, Dt);
            foreach (ShipContactEvent e in solver.Events)
            {
                touching++;
                Assert.Equal(GrazeKind.Side, e.Graze);
                entries += e.GrazeLossA > 1f ? 1 : 0;
            }
        }
        Assert.True(touching >= 15);
        Assert.Equal(1, entries);

        // Más de 0,1 s sin tocarse: empieza otro
        for (int i = 0; i < 7; i++)
        {
            b.Jump(new Vector2(a.Plan.X + 5.263f, a.Plan.Y));
            solver.Solve(new IContactShip[] { a, b }, Dt);
        }
        b.Jump(new Vector2(a.Plan.X + 5.25f, a.Plan.Y));
        a.Physics.Dynamics.SetVelocity(Ahead * 60f + new Vector2(1f, 0f));
        solver.Solve(new IContactShip[] { a, b }, Dt);
        Assert.True(Assert.Single(solver.Events).GrazeLossA > 1f);
    }

    // 22. Lo mismo dos veces, y siempre finito
    [Fact]
    public void The_same_inputs_give_the_same_result()
    {
        Assert.Equal(Pack(11), Pack(11));
        Assert.All(Pack(12), v => Assert.True(float.IsFinite(v)));
    }

    // Ocho naves amontonadas con órdenes al azar, 5 s
    private static List<float> Pack(int seed)
    {
        (TrackFrame frame, _) = Oval.Value;
        FramePoint p = frame.At(150f);
        float yaw = MathF.Atan2(-p.PlanTangent.X, -p.PlanTangent.Z);
        var random = new Random(seed);
        var ships = new List<IContactShip>();
        for (int i = 0; i < 8; i++)
            ships.Add(new Ship(i, Ships[i % 3], p.PointAt(i % 2 * 5f - 2.5f, 0f) + p.PlanTangent * (i * 5f) + Vector3.UnitY * 2f, yaw, 40f, true));
        var solver = new ShipContactSolver();
        var result = new List<float>();
        for (int step = 0; step < 300; step++)
        {
            foreach (IContactShip ship in ships)
                ((Ship)ship).Drive(new ShipInput { Accelerate = true, SteerLeft = random.Next(3) == 0, SteerRight = random.Next(3) == 0 },
                    VectorShip.Definition.Technical);
            solver.Solve(ships, Dt);
        }
        foreach (IContactShip ship in ships)
        {
            result.Add(ship.Position.X);
            result.Add(ship.Position.Z);
            result.Add(ship.Physics.Dynamics.Yaw);
            result.Add(ship.Physics.Dynamics.RealSpeed);
        }
        return result;
    }

    // 3 y 23. Sin casco (o con HULL apagado) en una de las dos, los rectángulos: chocan donde los cascos aún no se tocan
    [Fact]
    public void Without_a_hull_they_hit_with_their_rectangles()
    {
        foreach (bool useHull in new[] { true, false })
        {
            // El morro de VECTOR junto al ala de la otra: los rectángulos se pisan y los cascos no
            var a = new Ship(0, VectorShip.Definition, At(0f, 0f), 0f, 60f);
            var b = new Ship(1, VectorShip.Definition, At(4f, 5f), 0f, 60f) { UseHull = useHull };
            var solver = new ShipContactSolver();
            solver.Solve(new IContactShip[] { a, b }, Dt);
            Assert.Equal(useHull ? 0 : 1, solver.Events.Count);
        }
    }

    // 15, contra la silueta del .glb y no contra las piezas: en paralelo, el aire que se ve cuando ya chocan
    [Fact]
    public void Side_by_side_the_visible_air_at_contact_is_small()
    {
        var profiles = new Dictionary<string, float[]>
        {
            [VectorShip.Definition.Id] = Profile("vector"),
            [BladeShip.Definition.Id] = Profile("blade"),
            [HammerShip.Definition.Id] = Profile("hammer")
        };
        foreach (ShipDefinition a in Ships)
            foreach (ShipDefinition b in Ships)
            {
                float total = 0f;
                int count = 0;
                for (float along = -6f; along <= 6f; along += 0.25f)
                {
                    float x = 8f;
                    while (x > 0f && !HullContact.Overlap(Vector2.Zero, 0f, a.Visual.CollisionShape, new Vector2(x, -along), 0f,
                        b.Visual.CollisionShape, out _))
                        x -= 0.005f;
                    if (x <= 0f)
                        continue;
                    total += Air(profiles[a.Id], profiles[b.Id], x + 0.005f, along);
                    count++;
                }
                Assert.True(count > 40);
                Assert.True(total / count < 0.15f, $"{a.Id}-{b.Id}: {total / count:0.000} m");
            }
    }

    private const float Slice = 0.02f;
    private const float Lowest = -8f;

    // Hasta dónde llega de lado la silueta del casco en cada franja de f (NaN: no hay casco), sin la sonda de BLADE
    private static float[] Profile(string name, [CallerFilePath] string here = "")
    {
        byte[] data = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "assets", "ships", $"hull_{name}.glb"));
        int length = BitConverter.ToInt32(data, 12);
        int binary = 28 + length;
        using JsonDocument json = JsonDocument.Parse(data.AsMemory(20, length));
        JsonElement gltf = json.RootElement;
        var profile = new float[(int)(16f / Slice)];
        Array.Fill(profile, float.NaN);

        (int Start, int Stride, int Count, int Type) Accessor(int index)
        {
            JsonElement accessor = gltf.GetProperty("accessors")[index];
            JsonElement view = gltf.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
            int Int(JsonElement e, string key) => e.TryGetProperty(key, out JsonElement v) ? v.GetInt32() : 0;
            return (binary + Int(view, "byteOffset") + Int(accessor, "byteOffset"), Int(view, "byteStride"),
                accessor.GetProperty("count").GetInt32(), accessor.GetProperty("componentType").GetInt32());
        }

        void Edge(Vector2 p, Vector2 q)
        {
            if (p.Y > q.Y)
                (p, q) = (q, p);
            for (int i = (int)MathF.Ceiling((p.Y - Lowest) / Slice); i <= (int)MathF.Floor((q.Y - Lowest) / Slice); i++)
            {
                float t = q.Y > p.Y ? Math.Clamp((Lowest + i * Slice - p.Y) / (q.Y - p.Y), 0f, 1f) : 0f;
                float x = MathF.Abs(p.X + (q.X - p.X) * t);
                if (float.IsNaN(profile[i]) || x > profile[i])
                    profile[i] = x;
            }
        }

        void Visit(int index, Matrix4x4 parent)
        {
            JsonElement node = gltf.GetProperty("nodes")[index];
            if (node.TryGetProperty("name", out JsonElement title) && title.GetString() == "Nose_Pitot")
                return;
            float[] Floats(string key, params float[] missing) =>
                node.TryGetProperty(key, out JsonElement v) ? v.EnumerateArray().Select(e => e.GetSingle()).ToArray() : missing;
            float[] s = Floats("scale", 1f, 1f, 1f), r = Floats("rotation", 0f, 0f, 0f, 1f), o = Floats("translation", 0f, 0f, 0f);
            Matrix4x4 world = Matrix4x4.CreateScale(s[0], s[1], s[2]) * Matrix4x4.CreateFromQuaternion(new Quaternion(r[0], r[1], r[2], r[3]))
                * Matrix4x4.CreateTranslation(o[0], o[1], o[2]) * parent;
            if (node.TryGetProperty("mesh", out JsonElement mesh))
            {
                foreach (JsonElement primitive in gltf.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    var at = Accessor(primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32());
                    var points = new Vector2[at.Count];
                    for (int i = 0; i < at.Count; i++)
                    {
                        int k = at.Start + i * (at.Stride > 0 ? at.Stride : 12);
                        Vector3 v = Vector3.Transform(new Vector3(BitConverter.ToSingle(data, k), BitConverter.ToSingle(data, k + 4),
                            BitConverter.ToSingle(data, k + 8)), world);
                        points[i] = new Vector2(v.X, -v.Z);
                    }
                    var indices = Accessor(primitive.GetProperty("indices").GetInt32());
                    int Vertex(int i) => indices.Type == 5125 ? BitConverter.ToInt32(data, indices.Start + 4 * i)
                        : indices.Type == 5123 ? BitConverter.ToUInt16(data, indices.Start + 2 * i) : data[indices.Start + i];
                    for (int i = 0; i + 2 < indices.Count; i += 3)
                    {
                        Vector2 a = points[Vertex(i)], b = points[Vertex(i + 1)], c = points[Vertex(i + 2)];
                        Edge(a, b);
                        Edge(b, c);
                        Edge(c, a);
                    }
                }
            }
            if (node.TryGetProperty("children", out JsonElement children))
                foreach (JsonElement child in children.EnumerateArray())
                    Visit(child.GetInt32(), world);
        }

        foreach (JsonElement root in gltf.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray())
            Visit(root.GetInt32(), Matrix4x4.Identity);
        return profile;
    }

    // Distancia en planta entre el costado derecho de a y el izquierdo de b, con b a x de lado y along por delante
    private static float Air(float[] a, float[] b, float x, float along)
    {
        float best = float.MaxValue;
        for (int i = 0; i < a.Length; i++)
        {
            if (float.IsNaN(a[i]))
                continue;
            float fa = Lowest + i * Slice;
            for (int j = 0; j < b.Length; j++)
            {
                if (float.IsNaN(b[j]))
                    continue;
                float dx = x - b[j] - a[i];
                float df = Lowest + j * Slice + along - fa;
                if (dx <= 0f && MathF.Abs(df) < Slice)
                    return 0f;
                best = MathF.Min(best, dx * dx + df * df);
            }
        }
        return MathF.Sqrt(best);
    }

    // 18, además: las dos de frente a la velocidad máxima con boost
    [Fact]
    public void At_top_speed_head_on_there_is_always_contact()
    {
        foreach (ShipDefinition a in Ships)
            foreach (ShipDefinition b in Ships)
            {
                float stepA = (a.Technical.MaxSpeed + ShipPhysicsSettings.Default.Boost.SpeedGain) * Dt;
                float stepB = (b.Technical.MaxSpeed + ShipPhysicsSettings.Default.Boost.SpeedGain) * Dt;
                for (float x = -2f; x <= 2f; x += 0.25f)
                    for (float phase = 0f; phase < 1f; phase += 0.1f)
                    {
                        var one = new Ship(0, a, At(0f, -20f - phase * (stepA + stepB)), 0f, stepA / Dt);
                        var other = new Ship(1, b, At(x, 20f), MathF.PI, stepB / Dt);
                        var solver = new ShipContactSolver();
                        bool hit = false;
                        for (int i = 0; i < 20 && !hit; i++)
                        {
                            one.Jump(one.Plan + Ahead * stepA);
                            other.Jump(other.Plan - Ahead * stepB);
                            solver.Solve(new IContactShip[] { one, other }, Dt);
                            hit = solver.Events.Count > 0;
                        }
                        Assert.True(hit, $"{a.Id} → {b.Id} x {x} phase {phase}");
                        // De lado desplazadas se tocan con el costado, ya cruzados los centros: solo morro contra morro se exige que no
                        if (MathF.Abs(x) <= 0.5f)
                            Assert.True(one.Plan.Y > other.Plan.Y, $"{a.Id} jumped past {b.Id}, x {x} phase {phase}");
                    }
            }
    }

    // 6.3, los números de la regla: empieza a los 0,3 s, entra en 0,25 s hasta 4 m/s, proporcional de 0,6 a 1,2 m de lado, y
    // no cuenta con la normal de costado, poco desplazadas o a distinta velocidad
    [Fact]
    public void The_unhook_follows_its_numbers()
    {
        ContactUnhookSettings s = ContactUnhookSettings.Default;
        Vector2 slanted = Vector2.Normalize(new Vector2(1f, -0.5f));

        float Step(ref float held, float offset, Vector2 normal, float speedDifference = 0f, bool touching = true) =>
            ContactUnhook.Step(ref held, touching, normal, Vector2.Zero, new Vector2(offset, -3f), Ahead, Ahead,
                Ahead * (50f + speedDifference), Ahead * 50f, s, Dt).X / Dt;

        float held = 0f;
        for (int i = 1; i <= 60; i++)
        {
            float speed = Step(ref held, 2f, slanted);
            float expected = 4f * Math.Clamp((i * Dt - 0.3f) / 0.25f, 0f, 1f);
            Assert.Equal(expected, speed, 2);
        }
        Assert.Equal(0.55f, held, 3);
        Assert.Equal(2f, Step(ref held, 0.9f, slanted), 2);   // a medio camino de 0,6 a 1,2 m

        // Baja a 0,15 s por segundo si ya no está trabada, y a 2 s por segundo sin contacto
        Step(ref held, 2f, Vector2.UnitX);
        Assert.Equal(0.55f - 0.15f * Dt, held, 4);
        float before = held;
        Assert.Equal(0f, Step(ref held, 2f, slanted, touching: false));
        Assert.Equal(before - 2f * Dt, held, 4);

        foreach ((float offset, Vector2 normal, float difference) in new[]
            { (2f, Vector2.UnitX, 0f), (2f, new Vector2(0.99f, -0.14f), 0f), (0.55f, slanted, 0f), (2f, slanted, 3.1f) })
        {
            float none = 0f;
            for (int i = 0; i < 120; i++)
                Assert.Equal(0f, Step(ref none, offset, normal, difference));
            Assert.Equal(0f, none);
        }
    }

    // 20, además: detrás con medio metro de lado (bajo el umbral), lo mismo con desenganche que sin él
    [Fact]
    public void Behind_and_slightly_to_one_side_nothing_changes_with_the_unhook()
    {
        foreach (ShipDefinition ship in Ships)
        {
            var results = new List<Vector2>();
            foreach (float speed in new[] { 0f, ContactUnhookSettings.DefaultSpeed })
            {
                ShipTuning slow = ship.Technical;
                slow.MaxSpeed = 200f * Kmh;
                float length = ship.Visual.CollisionFront + ship.Visual.CollisionBack;
                var front = new Ship(1, ship, At(0f, 0f), 0f, slow.MaxSpeed);
                var rear = new Ship(0, ship, At(0.3f, -length - 0.05f), 0f, slow.MaxSpeed);
                ShipContactSettings settings = ShipContactSettings.Default;
                settings.Unhook.Speed = speed;
                var solver = new ShipContactSolver { Settings = settings };
                for (int i = 0; i < 600; i++)
                {
                    rear.Drive(new ShipInput { Accelerate = true }, ship.Technical);
                    front.Drive(new ShipInput { Accelerate = true }, slow);
                    solver.Solve(new IContactShip[] { rear, front }, Dt);
                }
                results.Add(rear.Plan);
                results.Add(front.Plan);
            }
            Assert.Equal(results[0], results[2]);
            Assert.Equal(results[1], results[3]);
        }
    }

    // Una terminada se atraviesa; dos en el mismo sitio se separan sin valores raros
    [Fact]
    public void Finished_ships_pass_through_and_the_same_spot_stays_finite()
    {
        foreach (ShipDefinition ship in Ships)
        {
            var a = new Ship(0, ship, At(0f, 0f));
            var b = new Ship(1, ship, At(0f, 0f));
            b.Passable.Finished = true;
            var solver = new ShipContactSolver();
            solver.Solve(new IContactShip[] { a, b }, Dt);
            Assert.Empty(solver.Events);
            Assert.Equal(a.Plan, b.Plan);

            b.Passable.Finished = false;
            for (int i = 0; i < 60; i++)
                solver.Solve(new IContactShip[] { a, b }, Dt);
            Assert.True(float.IsFinite(a.Plan.X + a.Plan.Y + b.Plan.X + b.Plan.Y));
            Assert.False(Overlap(a, b, out _));
        }
    }

    // 23. Con HULL apagado, se detecta exactamente lo que detectan los rectángulos, con la misma separación
    [Fact]
    public void With_hull_off_detection_is_the_rectangle_one()
    {
        var random = new Random(23);
        int hits = 0;
        for (int i = 0; i < 3000; i++)
        {
            ShipDefinition da = Ships[random.Next(3)], db = Ships[random.Next(3)];
            var a = new Ship(0, da, At(0f, 0f), random.NextSingle() * MathF.Tau) { UseHull = false };
            var b = new Ship(1, db, At(random.NextSingle() * 16f - 8f, random.NextSingle() * 20f - 10f),
                random.NextSingle() * MathF.Tau) { UseHull = false };
            bool expected = ShipContactDetector.Overlap(a.Plan, a.Physics.Dynamics.Yaw, a.Shape, b.Plan, b.Physics.Dynamics.Yaw, b.Shape,
                out ContactHit hit);
            Vector2 between = b.Plan - a.Plan;
            var solver = new ShipContactSolver();
            solver.Solve(new IContactShip[] { a, b }, Dt);
            Assert.Equal(expected ? 1 : 0, solver.Events.Count);
            if (!expected)
                continue;
            hits++;
            Assert.Equal(hit.Normal, solver.Events[0].Normal);
            Assert.Equal(0f, Vector2.Distance(between + hit.Normal * hit.Depth, b.Plan - a.Plan), 3);
        }
        Assert.True(hits > 500);
    }
}
