using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Vectory.Ship;
using Xunit;
using Xunit.Abstractions;

namespace Vectory.Test.ShipTests;

// Movimiento del casco en marcha (spec docs/naves-8-movimiento.md, 3.1 a 3.4, 3.6, 3.9 y 8)
public class RideMotionTests
{
    private const float Dt60 = 1f / 60f;
    private const float RadToDeg = 180f / MathF.PI;
    private const float Far = 1000f;

    private readonly ITestOutputHelper _output;

    public RideMotionTests(ITestOutputHelper output) => _output = output;

    private static ShipVisualProfile Visual(string ship) => ship switch
    {
        "vector" => VectorShip.Definition.Visual,
        "blade" => BladeShip.Definition.Visual,
        "hammer" => HammerShip.Definition.Visual,
        // Una nave nueva: sin ficha ni puntos
        _ => VectorShip.Definition.Visual with { Ride = new RideProfile(), Extremes = null }
    };

    private static RideMotion Motion(string ship, int participant = 0) =>
        new(Visual(ship).Ride, Visual(ship).RideExtremes, participant);

    private static RideInput Input(float steer, float ratio = 1f, bool drifting = false, float gap = Far) => new()
    {
        Steer = steer,
        Order = steer,
        Speed = 110f * ratio,
        TopSpeed = 110f,
        Drifting = drifting,
        WallGap = gap,
        Height = 2f
    };

    private static void Run(RideMotion motion, RideInput input, float seconds, float dt = Dt60, Action? each = null)
    {
        int frames = (int)MathF.Round(seconds / dt);
        for (int i = 0; i < frames; i++)
        {
            motion.Update(input, RideSettings.Default, dt);
            each?.Invoke();
        }
    }

    private static float Roll(RideMotion motion) => motion.Pose.Roll * RadToDeg;

    // Prueba 1. Los picos valen también para el otro lado
    [Theory]
    [InlineData("vector", 25f, 28.5f)]
    [InlineData("hammer", 25f, 28.5f)]
    [InlineData("blade", 23f, 26.3f)]
    public void FullTurnAtTopSpeed_SettlesAtTheMaximum_AndDoesNotOvershootTooMuch(string ship, float settled, float peak)
    {
        foreach (float side in new[] { 1f, -1f })
        {
            RideMotion motion = Motion(ship);
            float highest = 0f;
            Run(motion, Input(side), 4f, each: () => highest = MathF.Max(highest, side * Roll(motion)));
            _output.WriteLine($"{ship}: peak {highest:0.0}, settled {side * Roll(motion):0.0}");
            Assert.InRange(side * Roll(motion), settled - 2f, settled + 2f);
            Assert.InRange(highest, settled, peak + 0.01f);
        }
    }

    // Prueba 2
    [Theory]
    [InlineData("vector", 37.7f)]
    [InlineData("hammer", 37.7f)]
    [InlineData("blade", 34.7f)]
    public void Drift_LeansMore_WithinItsPeak(string ship, float peak)
    {
        RideMotion motion = Motion(ship);
        float highest = 0f;
        Run(motion, Input(1f, 0.8f, drifting: true), 20f, each: () => highest = MathF.Max(highest, Roll(motion)));
        _output.WriteLine($"{ship}: peak {highest:0.0}");
        Assert.InRange(highest, Visual(ship).Ride.BankScale * 33f, peak + 0.01f);
    }

    // Prueba 3 y respuesta al giro (3.2)
    [Fact]
    public void HalfSpeed_GivesAlmostTheWholeLean_AndSmallTurnsToo()
    {
        Assert.InRange(RideMotion.SpeedFactor(0.5f), 0.84f, 0.86f);
        Assert.Equal(0f, RideMotion.SpeedFactor(0f));
        Assert.Equal(1f, RideMotion.SpeedFactor(1f), 5);
        Assert.Equal(1f, RideMotion.SpeedFactor(3f));

        Assert.Equal(0f, RideMotion.SteerResponse(0f));
        Assert.Equal(1f, RideMotion.SteerResponse(1f), 5);
        Assert.Equal(-1f, RideMotion.SteerResponse(-1f), 5);
        Assert.InRange(RideMotion.SteerResponse(0.3f), 0.42f, 0.5f);
        Assert.Equal(-RideMotion.SteerResponse(0.3f), RideMotion.SteerResponse(-0.3f));
    }

    // Prueba 4: tiempo hasta el 90 % y lo que se pasa del ángulo en que se asienta
    [Fact]
    public void EachShip_HasItsCharacter()
    {
        (float time, float over) Measure(string ship)
        {
            RideMotion motion = Motion(ship);
            float max = 25f * Visual(ship).Ride.BankScale;
            float t = 0f, arrival = -1f, highest = 0f;
            Run(motion, Input(1f), 4f, 1f / 240f, () =>
            {
                t += 1f / 240f;
                if (arrival < 0f && Roll(motion) >= 0.9f * max)
                    arrival = t;
                highest = MathF.Max(highest, Roll(motion));
            });
            return (arrival, highest / max);
        }

        (float time, float over) vector = Measure("vector"), blade = Measure("blade"), hammer = Measure("hammer");
        Assert.True(blade.over < vector.over);
        Assert.True(hammer.time > vector.time);
        Assert.True(hammer.time > blade.time);
    }

    // Prueba 5
    [Theory]
    [InlineData(1f, 1f, 1)]
    [InlineData(-1f, 1f, 1)]
    [InlineData(1f, 0.22f, 0)]    // 87 km/h
    [InlineData(0.12f, 1f, 0)]    // tumbada menos de 11,5°
    public void Whip_NeedsLeanAndSpeed(float from, float ratio, int expected)
    {
        RideMotion motion = Motion("vector");
        RideInput input = Input(from, ratio);
        input.Order = MathF.Sign(from);
        Run(motion, input, 2f);
        input.Order = -input.Order;
        Run(motion, input, 0.4f);
        Assert.Equal(expected, motion.Whips);
    }

    // El giro tarda en llegar al otro lado, pero el latigazo sale con la orden: a la vez que el saltito
    [Fact]
    public void Whip_PushesToTheNewSide_AndHops()
    {
        RideMotion whip = Motion("vector"), plain = Motion("vector");
        Run(whip, Input(1f), 2f);
        Run(plain, Input(1f), 2f);
        RideInput input = Input(1f);
        input.Order = -1f;
        Run(whip, input, 0.1f);
        Run(plain, Input(1f), 0.1f);
        Assert.True(whip.Pose.Roll < plain.Pose.Roll - 0.05f);
        Assert.True(whip.Pose.Rise > plain.Pose.Rise + 0.02f);
    }

    [Fact]
    public void Whip_AtMostOneEveryHalfSecond_AndOnlyWhenTheOrderChanges()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f), 2f);
        // Tumbada a la izquierda (el giro no cambia) y la orden de lado a lado en cada paso
        RideInput input = Input(1f);
        for (int i = 0; i < 29; i++)
        {
            input.Order = -input.Order;
            motion.Update(input, RideSettings.Default, Dt60);
        }
        Assert.Equal(1, motion.Whips);

        // Mantenida, no se repite
        RideMotion held = Motion("vector");
        Run(held, Input(1f), 2f);
        input.Order = -1f;
        Run(held, input, 3f);
        Assert.Equal(1, held.Whips);
    }

    // Pulsar, soltar y pulsar el otro lado también cuenta
    [Fact]
    public void Whip_AfterReleasing()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f), 2f);
        RideInput input = Input(1f);
        input.Order = 0f;
        Run(motion, input, 0.05f);
        input.Order = -1f;
        Run(motion, input, 0.05f);
        Assert.Equal(1, motion.Whips);
    }

    // Convenio de signos (2.1): en una curva a la izquierda, morro a la izquierda y casco hacia la derecha, que es fuera
    [Theory]
    [InlineData("vector", 4f, 0.32f)]
    [InlineData("blade", 5f, 0.16f)]
    [InlineData("hammer", 3f, 0.55f)]
    public void Nose_PointsIn_AndHullSlidesOut(string ship, float yaw, float slide)
    {
        RideMotion motion = Motion(ship);
        Run(motion, Input(1f), 5f);
        Assert.Equal(yaw, motion.Pose.Yaw * RadToDeg, 1);
        Assert.Equal(slide, motion.Pose.Lateral, 2);
        Run(motion, Input(-1f), 5f);
        Assert.Equal(-yaw, motion.Pose.Yaw * RadToDeg, 1);
        Assert.Equal(-slide, motion.Pose.Lateral, 2);
    }

    // Prueba 18
    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void NextToTheWall_NoYawAndNoSlide(string ship)
    {
        foreach (bool drifting in new[] { false, true })
        {
            foreach (float gap in new[] { 0f, 0.2f })
            {
                RideMotion motion = Motion(ship);
                Run(motion, Input(1f, 1f, drifting, gap), 5f, each: () =>
                {
                    Assert.Equal(0f, motion.Pose.Yaw);
                    Assert.Equal(0f, motion.Pose.Lateral);
                });
                Assert.InRange(Roll(motion), 5f, 24f);   // el 55 % del máximo
            }

            RideMotion near = Motion(ship), away = Motion(ship);
            Run(near, Input(1f, 1f, drifting, 3f), 5f);
            Run(away, Input(1f, 1f, drifting), 5f);
            Assert.Equal(away.Pose, near.Pose);
        }
    }

    // Pegarse al muro de golpe, ya girando: no llega tarde
    [Fact]
    public void ReachingTheWall_CutsYawAndSlideAtOnce()
    {
        RideMotion motion = Motion("hammer");
        Run(motion, Input(1f, 1f, drifting: true), 3f);
        motion.Update(Input(1f, 1f, drifting: true, gap: 0.1f), RideSettings.Default, Dt60);
        Assert.Equal(0f, motion.Pose.Yaw);
        Assert.Equal(0f, motion.Pose.Lateral);
    }

    // Órdenes al azar, como las da el teclado: el giro va hacia la orden a 8 por segundo
    private static IEnumerable<RideInput> RandomDrive(int seed, float seconds, float dt)
    {
        var random = new Random(seed);
        float steer = 0f, order = 0f, ratio = 1f, left = 0f, gap = 5f;
        bool drifting = false;
        for (float t = 0f; t < seconds; t += dt)
        {
            left -= dt;
            if (left <= 0f)
            {
                left = 0.05f + 1.2f * (float)random.NextDouble();
                order = random.Next(3) - 1;
                ratio = 0.1f + 1.15f * (float)random.NextDouble();
                drifting = random.Next(3) == 0;
                gap = 6f * (float)random.NextDouble();
            }
            steer += Math.Clamp(order - steer, -8f * dt, 8f * dt);
            RideInput input = Input(steer, ratio, drifting, gap);
            input.Order = order;
            yield return input;
        }
    }

    // Pruebas 8 y 9
    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    [InlineData("new")]
    public void RandomDrive_NeverTouchesTheTrack_AndStaysFinite(string ship)
    {
        ShipVisualProfile visual = Visual(ship);
        RideMotion motion = Motion(ship);
        float lowest = float.MaxValue;
        foreach (RideInput input in RandomDrive(8, 60f, Dt60))
        {
            motion.Update(input, RideSettings.Default, Dt60);
            RidePose p = motion.Pose;
            Assert.True(float.IsFinite(p.Lateral + p.Rise + p.Back + p.Roll + p.Pitch + p.Yaw));
            Assert.InRange(p.Pitch * RadToDeg, -12f, 12f);
            Assert.InRange(MathF.Abs(p.Roll) * RadToDeg, 0f, 33f * 1.14f + 0.01f);
            lowest = MathF.Min(lowest, input.Height + p.Rise + HullClearance.LowestPoint(visual.RideExtremes, p.Roll, p.Pitch));
        }
        _output.WriteLine($"{ship}: lowest {lowest:0.00} m");
        Assert.True(lowest >= 0.35f, $"{lowest}");
    }

    // Prueba 10: el giro del juego va siempre a 60 Hz; lo que cambia es cada cuánto se calcula el casco
    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void SameResult_At60_144_And240Fps(string ship)
    {
        RidePose[] At(int fps)
        {
            RideMotion motion = Motion(ship);
            var poses = new List<RidePose>();
            // Tramos de 0,75 s: izquierda, derecha, recta y derrape
            for (int k = 0; k < 8; k++)
            {
                float side = (k % 4) switch { 0 => 1f, 1 => -1f, 2 => 0f, _ => 1f };
                for (int i = 0; i < fps * 3 / 4; i++)
                {
                    motion.Update(Input(side, 0.9f, k % 4 == 3), RideSettings.Default, 1f / fps);
                    if ((i + 1) % (fps / 12) == 0)
                        poses.Add(motion.Pose);
                }
            }
            return poses.ToArray();
        }

        RidePose[] a = At(60), b = At(144), c = At(240);
        Assert.Equal(a.Length, b.Length);
        Assert.Equal(a.Length, c.Length);
        for (int i = 0; i < a.Length; i++)
        {
            foreach (RidePose other in new[] { b[i], c[i] })
            {
                Assert.InRange((a[i].Roll - other.Roll) * RadToDeg, -0.5f, 0.5f);
                Assert.InRange((a[i].Yaw - other.Yaw) * RadToDeg, -0.5f, 0.5f);
                Assert.InRange(a[i].Lateral - other.Lateral, -0.02f, 0.02f);
                Assert.InRange(a[i].Rise - other.Rise, -0.02f, 0.02f);
            }
        }
    }

    // Prueba 11
    [Fact]
    public void ZeroDelta_ChangesNothing_AndResetStartsFromZero()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f, 1f, true), 1f);
        RidePose before = motion.Pose;
        motion.Update(Input(-1f), RideSettings.Default, 0f);
        Assert.Equal(before, motion.Pose);

        motion.Reset();
        Assert.Equal(default, motion.Pose);
        motion.Update(Input(0f, 0f), RideSettings.Default, Dt60);
        Assert.Equal(0f, motion.Pose.Roll);
        Assert.Equal(0f, motion.Pose.Rise);
    }

    // Cambiar de nave (F10) girando: sigue desde donde estaba
    [Fact]
    public void ChangingShip_DoesNotJump()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f), 2f);
        RidePose before = motion.Pose;
        motion.SetShip(Visual("hammer").Ride, Visual("hammer").RideExtremes);
        Assert.Equal(before, motion.Pose);
        motion.Update(Input(1f), RideSettings.Default, Dt60);
        Assert.InRange((motion.Pose.Roll - before.Roll) * RadToDeg, -5f, 5f);
        Run(motion, Input(1f), 4f);
        Assert.InRange(Roll(motion), 23f, 27f);
    }

    // Prueba 15: con la cantidad a 0 sale la pose de antes, sin un bit de diferencia
    [Fact]
    public void AmountZero_IsTheOldPose()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f, 1f, true), 1f);
        var old = new RidePose(0f, 0f, 0f, 0.3217f, 0f, 0f);
        Assert.Equal(old, RidePose.Lerp(old, motion.Pose, 0f));
        Assert.Equal(motion.Pose.Roll, RidePose.Lerp(old, motion.Pose, 1f).Roll, 5);
    }

    // Prueba 16
    [Fact]
    public void AShipWithoutProfile_UsesTheDefaults()
    {
        ShipVisualProfile visual = Visual("new");
        Assert.Equal(RideProfile.Default, visual.Ride);
        Assert.Equal(4, visual.RideExtremes.Length);
        RideMotion motion = Motion("new");
        Run(motion, Input(1f), 4f);
        Assert.InRange(Roll(motion), 23f, 27f);
    }

    // Dos naves no se mueven a la vez en el derrape
    [Fact]
    public void Participants_AreOutOfStep()
    {
        RideMotion a = Motion("vector", 0), b = Motion("vector", 1);
        float difference = 0f;
        for (int i = 0; i < 600; i++)
        {
            a.Update(Input(0f, 1f, true), RideSettings.Default, Dt60);
            b.Update(Input(0f, 1f, true), RideSettings.Default, Dt60);
            difference = MathF.Max(difference, MathF.Abs(Roll(a) - Roll(b)));
        }
        Assert.True(difference > 1f);
    }

    [Fact]
    public void Update_DoesNotAllocate()
    {
        RideMotion motion = Motion("vector");
        RideInput input = Input(1f, 1f, true);
        motion.Update(input, RideSettings.Default, Dt60);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            motion.Update(input, RideSettings.Default, Dt60);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}

// Los puntos guardados son los de los cascos de ahora (3.9). Si falla: python tools/make_hull_extremes.py
public class HullExtremesTests
{
    private const float DegToRad = MathF.PI / 180f;

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void MatchTheHull(string ship)
    {
        Vector3[] points = ship switch
        {
            "vector" => VectorShip.Definition.Visual.Extremes,
            "blade" => BladeShip.Definition.Visual.Extremes,
            _ => HammerShip.Definition.Visual.Extremes
        };
        Assert.InRange(points.Length, 15, 30);
        Vector3[] hull = ReadVertices(Path.Combine(Root(), "assets", "ships", $"hull_{ship}.glb"));
        for (int roll = -60; roll <= 60; roll += 6)
        {
            foreach (int pitch in new[] { -10, -4, 0, 4, 10 })
            {
                Assert.Equal(HullClearance.LowestPoint(hull, roll * DegToRad, pitch * DegToRad),
                    HullClearance.LowestPoint(points, roll * DegToRad, pitch * DegToRad), 0.001f);
            }
        }
    }

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static Vector3[] ReadVertices(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        int length = BitConverter.ToInt32(data, 12);
        int binary = 28 + length;
        using JsonDocument json = JsonDocument.Parse(data.AsMemory(20, length));
        JsonElement gltf = json.RootElement;
        JsonElement nodes = gltf.GetProperty("nodes");
        var vertices = new List<Vector3>();

        void Visit(int index, Matrix4x4 parent)
        {
            JsonElement node = nodes[index];
            Assert.False(node.TryGetProperty("matrix", out _));
            float[] s = Floats(node, "scale", 1f, 1f, 1f), r = Floats(node, "rotation", 0f, 0f, 0f, 1f), t = Floats(node, "translation", 0f, 0f, 0f);
            Matrix4x4 world = Matrix4x4.CreateScale(s[0], s[1], s[2]) * Matrix4x4.CreateFromQuaternion(new Quaternion(r[0], r[1], r[2], r[3]))
                * Matrix4x4.CreateTranslation(t[0], t[1], t[2]) * parent;
            if (node.TryGetProperty("mesh", out JsonElement mesh))
            {
                foreach (JsonElement primitive in gltf.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    JsonElement accessor = gltf.GetProperty("accessors")[primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
                    JsonElement view = gltf.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
                    int start = binary + Int(view, "byteOffset", 0) + Int(accessor, "byteOffset", 0);
                    int stride = Int(view, "byteStride", 12);
                    for (int i = 0; i < accessor.GetProperty("count").GetInt32(); i++)
                    {
                        int at = start + i * stride;
                        vertices.Add(Vector3.Transform(new Vector3(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4),
                            BitConverter.ToSingle(data, at + 8)), world));
                    }
                }
            }
            if (node.TryGetProperty("children", out JsonElement children))
            {
                foreach (JsonElement child in children.EnumerateArray())
                    Visit(child.GetInt32(), world);
            }
        }

        foreach (JsonElement root in gltf.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray())
            Visit(root.GetInt32(), Matrix4x4.Identity);
        return vertices.Distinct().ToArray();
    }

    private static int Int(JsonElement e, string name, int missing) => e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : missing;

    private static float[] Floats(JsonElement e, string name, params float[] missing) =>
        e.TryGetProperty(name, out JsonElement v) ? v.EnumerateArray().Select(x => x.GetSingle()).ToArray() : missing;
}
