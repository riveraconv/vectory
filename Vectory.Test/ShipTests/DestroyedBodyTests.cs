using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.ShipTests;

// La caída de la nave destruida (spec docs/naves-13-destruccion.md, 5; pruebas 6 a 10 de 12), con los puntos extremos de los
// cascos rotos de verdad y los circuitos del juego. circuit_01 es llano y sin túnel: el peralte, la pendiente y la cresta son
// los de test_hills, y el túnel, el del circuito de prueba de túneles
public class DestroyedBodyTests
{
    public enum Crash { Wall, Front, Rear, Wreck }

    private const float Deg = MathF.PI / 180f;
    private const float Dt = 1f / 60f;

    private static readonly Lazy<TrackFrame> Circuit01 = new(() => TrackFile.Load("circuit_01").Frame());
    private static readonly Lazy<TrackFrame> Hills = new(() => TrackFile.Load("test_hills").Frame());
    private static readonly Lazy<TrackFrame> Tunnel = new(() => TrackFile.Load("circuit_tunnel_test").Frame());

    private static float Barrier => BarrierGeometry.Offset(40f, 0f);

    private static string[] Ships => ShipDefinitions.All.Select(d => d.Id).ToArray();

    // Recta, curva cerrada, curva peraltada, subida, cresta, bajada y túnel
    public static readonly (string Name, Lazy<TrackFrame> Frame, float Distance)[] Places =
    {
        ("circuit_01 straight", Circuit01, 200f),
        ("circuit_01 curve", Circuit01, 1040f),
        ("circuit_01 fast curve", Circuit01, 2560f),
        ("banked curve", Hills, 420f),
        ("bank ends", Hills, 700f),
        ("climb", Hills, 860f),
        ("crest", Hills, 985f),
        ("descent", Hills, 1080f),
        ("tunnel mouth", Tunnel, 815f),
        ("tunnel", Tunnel, 950f)
    };

    public static IEnumerable<object[]> Falls =>
        from ship in Ships
        from crash in Enum.GetValues<Crash>()
        from place in Places
        select new object[] { ship, crash, place.Name };

    public static IReadOnlyList<Vector3> PointsOf(string ship)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        string path = ShipDefinitions.Find(ship).Visual.Hull3D!.DestroyedManifestPath.Replace("res://", "");
        return DestroyedHullManifest.Parse(File.ReadAllText(Path.Combine(dir!.FullName, path)))!.Extremes;
    }

    // Los cuatro choques de la maqueta. side: +1 contra el muro de la derecha, −1 el de la izquierda
    public static DestroyedStart Hit(Crash crash, TrackFrame frame, float distance, float side)
    {
        FramePoint f = frame.At(distance);
        // Morro respecto a la pista (positivo, hacia el muro), lateral, velocidad que queda (a lo largo y hacia el muro) y golpe
        (float nose, float lateral, float along, float toWall, float turn, float push, float closing, float front, bool wreck) = crash switch
        {
            Crash.Wall => (22f, 17f, 62f, -5f, 6.5f, -1f, 130f, 0.1f, false),
            Crash.Front => (80f, 16.4f, 4f, -3f, 0f, -1f, 190f, 0.95f, false),
            Crash.Rear => (3f, 4f, 58f, 1.5f, -5.5f, 1f, 120f, 0f, false),
            _ => (28f, 17f, 75f, -8f, 9.2f, -1f, 235f, 0.15f, true)
        };
        Vector3 forward = f.Tangent * MathF.Cos(nose * Deg) + f.Right * (side * MathF.Sin(nose * Deg));
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, f.Normal));
        var rotation = Quaternion.CreateFromRotationMatrix(new Matrix4x4(right.X, right.Y, right.Z, 0f, f.Normal.X, f.Normal.Y, f.Normal.Z, 0f,
            -forward.X, -forward.Y, -forward.Z, 0f, 0f, 0f, 0f, 1f));
        return new DestroyedStart(f.PointAt(side * lateral, Track.ShipHover), rotation, f.Tangent * along + f.Right * (side * toWall),
            side * turn, side * push, closing / 3.6f, front, wreck);
    }

    public static DestroyedBody Falling(string ship, Crash crash, TrackFrame frame, float distance, float side = 1f, IReadOnlyList<Vector3>? points = null,
        DestructionSettings? settings = null)
    {
        var body = new DestroyedBody(new DestroyedTrack(frame, Barrier), points ?? PointsOf(ship));
        body.Start(Hit(crash, frame, distance, side), settings ?? DestructionSettings.Default);
        return body;
    }

    public static (TrackFrame Frame, float Distance) Place(string name)
    {
        var place = Places.Single(p => p.Name == name);
        return (place.Frame.Value, place.Distance);
    }

    // Lo que un punto está por debajo de la pista y por fuera de la barrera, medido con la pista de verdad en ese punto
    private static (float Below, float Outside) Worst(DestroyedBody body, IReadOnlyList<Vector3> points, TrackFrame frame)
    {
        float below = 0f, outside = 0f;
        foreach (Vector3 p in points)
        {
            SurfacePoint at = frame.Closest(body.Position + Vector3.Transform(p, body.Rotation));
            below = MathF.Max(below, -at.Height);
            outside = MathF.Max(outside, MathF.Abs(at.Lateral) - Barrier);
        }
        return (below, outside);
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    // 6, 7 y 9. Por los dos lados: siempre finita, nunca fuera de la pista, y acaba parada, de panza y sin hundirse
    [Theory]
    [MemberData(nameof(Falls))]
    public void It_ends_on_its_belly_inside_the_track(string ship, Crash crash, string place)
    {
        (TrackFrame frame, float distance) = Place(place);
        IReadOnlyList<Vector3> points = PointsOf(ship);
        foreach (float side in new[] { 1f, -1f })
        {
            DestroyedBody body = Falling(ship, crash, frame, distance, side);
            float time = 0f, height = 0f;
            while (!body.Stopped && time < 12f)
            {
                body.Step(Dt);
                time += Dt;
                Assert.True(Finite(body.Position) && Finite(body.Velocity) && Finite(body.Spin), $"{side}: {time:0.00} s");
                height = MathF.Max(height, Vector3.Dot(body.Position - body.Ground.Origin, body.Ground.Normal));
                Assert.InRange(MathF.Abs(body.Ground.Lateral), 0f, Barrier);
            }
            (float below, float outside) = Worst(body, points, frame);
            string what = $"{side}: {body.Time:0.00} s, {Vector3.Distance(body.Position, frame.At(distance).Position):0} m, up to {height:0.0} m, "
                + $"tilt {body.Tilt / Deg:0.0}, below {below:0.000}, outside {outside:0.000}";
            Assert.True(body.Stopped && body.Time < 10f, what);
            Assert.True(body.Tilt < 35f * Deg, what);
            Assert.True(below < 0.05f && outside < 0.05f, what);
            Assert.True(height < 10f, what);   // en la cresta, la pista se le va de debajo
        }
    }

    // Los tres circuitos enteros, golpe a golpe: no hay ningún sitio donde se quede de lado, sin parar o fuera
    [Fact]
    public void It_ends_well_anywhere_on_the_tracks()
    {
        TrackFrame[] frames = { Circuit01.Value, Hills.Value, Tunnel.Value };
        string[] ships = Ships;
        Crash[] crashes = Enum.GetValues<Crash>();
        int n = 0;
        foreach (TrackFrame frame in frames)
            for (float s = 0f; s < frame.LapLength; s += 47f, n++)
            {
                string ship = ships[n % ships.Length];
                Crash crash = crashes[n / ships.Length % crashes.Length];
                DestroyedBody body = Falling(ship, crash, frame, s, n % 2 == 0 ? 1f : -1f);
                for (int i = 0; i < 600 && !body.Stopped; i++)
                    body.Step(Dt);
                (float below, float outside) = Worst(body, PointsOf(ship), frame);
                Assert.True(body.Stopped && body.Tilt < 35f * Deg && below < 0.05f && outside < 0.05f,
                    $"{ship} {crash} at {s} m: {body.Time:0.0} s, tilt {body.Tilt / Deg:0}, below {below:0.000}, outside {outside:0.000}");
            }
    }

    // 8. A 60, 144 y 240 fps, lo mismo en cada momento
    [Theory]
    [InlineData(Crash.Wall)]
    [InlineData(Crash.Front)]
    [InlineData(Crash.Rear)]
    [InlineData(Crash.Wreck)]
    public void It_falls_the_same_at_any_frame_rate(Crash crash)
    {
        int[] fps = { 60, 144, 240 };
        foreach (string ship in Ships)
        {
            DestroyedBody[] bodies = fps.Select(_ => Falling(ship, crash, Circuit01.Value, 200f)).ToArray();
            for (int twelfth = 1; twelfth <= 120; twelfth++)
            {
                for (int k = 0; k < 3; k++)
                    for (int i = 0; i < fps[k] / 12; i++)
                        bodies[k].Step(1f / fps[k]);
                for (int k = 1; k < 3; k++)
                {
                    Assert.InRange(Vector3.Distance(bodies[0].Position, bodies[k].Position), 0f, 0.01f);
                    Assert.InRange(MathF.Abs(Quaternion.Dot(bodies[0].Rotation, bodies[k].Rotation)), 0.9999f, 1.0001f);
                }
            }
            Assert.True(bodies.All(b => b.Stopped));
        }
    }

    // 8. El mismo golpe por el otro lado, con el casco en espejo, es el espejo de la caída
    [Fact]
    public void The_other_side_is_the_mirror()
    {
        Vector3 origin = Vector3.Zero, along = new(0f, 0f, -1f);
        // Un circuito largo y recto donde cae
        var plan = new List<Vector3>();
        for (int i = 0; i < 200; i++)
            plan.Add(origin + along * (i * 10f));
        for (int i = 0; i < 200; i++)
            plan.Add(origin + along * ((200 - i) * 10f) + new Vector3(500f, 0f, 0f));
        var frame = new TrackFrame(plan);
        foreach (string ship in Ships)
            foreach (Crash crash in Enum.GetValues<Crash>())
            {
                IReadOnlyList<Vector3> points = PointsOf(ship);
                DestroyedBody right = Falling(ship, crash, frame, 300f, 1f, points);
                DestroyedBody left = Falling(ship, crash, frame, 300f, -1f, points.Select(p => new Vector3(-p.X, p.Y, p.Z)).ToArray());
                for (int i = 0; i < 60; i++)
                {
                    right.Step(Dt);
                    left.Step(Dt);
                }
                Vector3 mirrored = left.Position with { X = -left.Position.X };
                Assert.True(Vector3.Distance(right.Position, mirrored) < 0.05f, $"{ship} {crash}: {right.Position} {mirrored}");
            }
    }

    // Nace donde estaba la nave, y con delta 0 no cambia nada (10)
    [Fact]
    public void It_starts_where_the_ship_was_and_time_zero_changes_nothing()
    {
        DestroyedStart hit = Hit(Crash.Wall, Circuit01.Value, 200f, 1f);
        DestroyedBody body = Falling(Ships[0], Crash.Wall, Circuit01.Value, 200f);
        for (int i = 0; i < 5; i++)
            body.Step(0f);
        Assert.Equal(hit.Position, body.Position);
        Assert.InRange(MathF.Abs(Quaternion.Dot(hit.Rotation, body.Rotation)), 0.99999f, 1.00001f);
        Assert.Equal(0f, body.Time);
        Vector3 before = body.Position;
        body.Step(Dt);
        Assert.InRange(Vector3.Distance(before, body.Position), 0.1f, 100f * Dt);

        for (int i = 0; i < 600; i++)
            body.Step(Dt);
        (Vector3 position, Quaternion rotation, float stopped) = (body.Position, body.Rotation, body.StoppedTime);
        body.Step(0f);
        Assert.Equal((position, rotation, stopped), (body.Position, body.Rotation, body.StoppedTime));
        body.Step(1f);
        Assert.Equal(position, body.Position);
        Assert.Equal(stopped + 1f, body.StoppedTime, 0.01f);
    }

    // El arranque (5.1): el salto según la fuerza, hacia atrás y de morro si es de frente, y la vuelta hacia el lado contrario
    [Fact]
    public void The_hit_throws_it_as_the_spec_says()
    {
        FramePoint f = Circuit01.Value.At(200f);
        DestroyedBody wall = Falling(Ships[0], Crash.Wall, Circuit01.Value, 200f), front = Falling(Ships[0], Crash.Front, Circuit01.Value, 200f),
            wreck = Falling(Ships[0], Crash.Wreck, Circuit01.Value, 200f);
        float hard = (130f - 90f) / 90f;
        Assert.Equal(4.2f + 2.2f * hard, Vector3.Dot(wall.Velocity, f.Normal), 0.01f);
        Assert.Equal(6.4f, Vector3.Dot(front.Velocity, f.Normal), 0.01f);
        Assert.Equal(8.6f, Vector3.Dot(wreck.Velocity, f.Normal), 0.01f);
        Assert.InRange(Vector3.Dot(front.Velocity, f.Right), -10.1f, -9.5f);   // rebota y sale hacia atrás, lejos del muro
        Vector3 nose = Vector3.Transform(-Vector3.UnitZ, front.Rotation), right = Vector3.Cross(nose, f.Normal);
        Assert.Equal(-4.2f, Vector3.Dot(front.Spin, right), 0.01f);   // de morro
        // Muro a la derecha: el techo se va a la izquierda
        Vector3 forward = Vector3.Transform(-Vector3.UnitZ, wall.Rotation);
        Assert.Equal(-(3.4f + hard) * 0.9f, Vector3.Dot(wall.Spin, forward), 0.01f);
        Assert.Equal(6.5f * 0.75f * 0.9f, Vector3.Dot(wall.Spin, f.Normal), 0.01f);
    }

    // Los golpes de la caída llegan a la cámara: hacia abajo, de 4 a 17 m/s
    [Fact]
    public void Every_fall_hits_the_camera_downwards()
    {
        DestroyedBody body = Falling(Ships[^1], Crash.Wall, Circuit01.Value, 200f);
        int hits = 0;
        while (!body.Stopped)
        {
            body.Step(Dt);
            CameraKick kick = body.TakeKick();
            if (kick == default)
                continue;
            hits++;
            Assert.InRange(kick.Velocity.Y, -17f, -4f);
            Assert.Equal(default, body.TakeKick());
        }
        Assert.InRange(hits, 1, 30);
    }

    // Con más tumbos o sin ellos también acaba bien
    [Theory]
    [InlineData(0f)]
    [InlineData(2f)]
    public void Any_amount_of_tumbling_ends_well(float tumble)
    {
        DestructionSettings settings = DestructionSettings.Default;
        settings.Tumble = tumble;
        foreach (string ship in Ships)
            foreach (Crash crash in Enum.GetValues<Crash>())
            {
                DestroyedBody body = Falling(ship, crash, Circuit01.Value, 200f, settings: settings);
                for (int i = 0; i < 600; i++)
                    body.Step(Dt);
                Assert.True(body.Stopped && body.Tilt < 35f * Deg, $"{ship} {crash}: {body.Time:0.0} s, {body.Tilt / Deg:0}");
            }
    }
}
